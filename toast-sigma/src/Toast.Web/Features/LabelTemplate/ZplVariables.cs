using System.Text.RegularExpressions;

namespace Toast.Web.Features.LabelTemplate;

// Biến {KEY} trong ZPL: tìm, chuẩn hoá danh sách giá trị, thay vào ZPL. Chuyển từ Twist LabelVariableService.
public static class ZplVariables
{
    // {KEY}: chữ cái hoặc _ ở đầu, sau đó chữ/số/_. Không phân biệt hoa thường.
    // {KEY[a]} / {KEY[a-b]}: chỉ lấy ký tự thứ a (tới b) của giá trị, đánh số từ 1 (30/11/2026, mẫu POP: số dưới UPC-A in Arial
    // thành 4 cụm 7 · 45883 · 78617 · 6 từ 1 biến). Biến vẫn là KEY (1 ô nhập); vượt độ dài thì phần thiếu bỏ trống.
    // {KEY:UPC} / {KEY:UPC[a-b]}: giá trị UPC-A 11 hoặc 12 số → 11 số đầu + số kiểm tra tự tính (giống máy in ^BU / CodeSoft: nhập 11 số
    // vẫn in đủ 12, số thứ 12 gõ sai thì chữ vẫn khớp vạch); không phải 11 / 12 chữ số thì giữ nguyên giá trị.
    static readonly Regex VariableRegex = new(@"\{([A-Za-z_][A-Za-z0-9_]*)(:UPC)?(?:\[(\d+)(?:-(\d+))?\])?\}", RegexOptions.IgnoreCase);
    // Ký tự mở lệnh ZPL: có trong giá trị sẽ phá vỡ mẫu tem
    static readonly char[] ZplControlChars = ['^', '~'];

    // Danh sách tên biến xuất hiện trong ZPL, theo thứ tự, không trùng (không phân biệt hoa thường)
    public static List<string> ExtractKeys(string? zpl)
    {
        var keys = new List<string>();
        foreach (Match m in VariableRegex.Matches(zpl ?? ""))
        {
            string key = m.Groups[1].Value;
            if (!keys.Any(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase)))
                keys.Add(key);
        }
        return keys;
    }

    // Chỉ giữ biến có trong ZPL, theo thứ tự xuất hiện, giá trị đã trim. Trả về lỗi nếu giá trị chứa ^ hoặc ~.
    public static string? Normalize(string zpl, IEnumerable<LabelVariable>? input, out List<LabelVariable> result)
    {
        var lookup = (input ?? [])
            .Where(v => !string.IsNullOrEmpty(v.Key))
            .GroupBy(v => v.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => (g.Last().Value ?? "").Trim(), StringComparer.OrdinalIgnoreCase);

        result = [];
        foreach (string key in ExtractKeys(zpl))
        {
            string value = lookup.GetValueOrDefault(key) ?? "";
            if (value.IndexOfAny(ZplControlChars) >= 0)
                return $"Giá trị của {{{key}}} không được chứa ký tự ^ hoặc ~.";
            result.Add(new LabelVariable { Key = key, Value = value });
        }
        return null;
    }

    // Thay các biến có giá trị vào ZPL; biến trống giữ nguyên chữ {KEY} (xem trước),
    // blankEmpty = true thì biến có trong danh sách mà trống được thay bằng chuỗi rỗng (in biến Optional)
    public static string Apply(string zpl, IEnumerable<LabelVariable>? values, bool blankEmpty = false)
    {
        var lookup = (values ?? [])
            .Where(v => !string.IsNullOrEmpty(v.Key) && (blankEmpty || !string.IsNullOrEmpty(v.Value)))
            .GroupBy(v => v.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => (g.Last().Value ?? "").Trim(), StringComparer.OrdinalIgnoreCase);
        string filled = VariableRegex.Replace(zpl, m => lookup.TryGetValue(m.Groups[1].Value, out string? v) ? Slice(v, m) : m.Value);
        // Barcode đánh dấu ^FXFIT: mã hoá ngắn nhất + căn giữa ô theo giá trị thật (không đánh dấu thì giữ nguyên)
        return ZplBarcodeFit.Apply(filled);
    }

    // :UPC rồi phần [a] / [a-b] của {KEY...}; không có thì cả giá trị
    static string Slice(string value, Match m)
    {
        if (m.Groups[2].Success) value = UpcA(value);
        if (!m.Groups[3].Success) return value;
        int from = int.Parse(m.Groups[3].Value);
        int to = m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : from;
        if (from < 1 || to < from || from > value.Length) return "";
        return value.Substring(from - 1, Math.Min(to, value.Length) - from + 1);
    }

    // UPC-A: 11 số đầu + số kiểm tra (vị trí lẻ × 3 + vị trí chẵn, bù lên bội 10)
    public static string UpcA(string value)
    {
        if (value.Length is not (11 or 12) || !value.All(char.IsAsciiDigit)) return value;
        int sum = 0;
        for (int i = 0; i < 11; i++) sum += (value[i] - '0') * (i % 2 == 0 ? 3 : 1);
        return value[..11] + (char)('0' + (10 - sum % 10) % 10);
    }
}
