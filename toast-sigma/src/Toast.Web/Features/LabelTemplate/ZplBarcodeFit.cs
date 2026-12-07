using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Toast.Web.Features.LabelTemplate;

// Căn barcode theo giá trị thật (chạy sau khi điền biến, dùng chung cho xem trước và in).
// Chỉ áp dụng cho field có comment ^FXFIT (máy in bỏ qua ^FX); field khác giữ nguyên ZPL gốc.
// Loại barcode: Code 128 (^BC), Interleaved 2 of 5 / ITF (^B2), UPC-A (^BU). Với field đánh dấu:
//   1. Code 128: mã hoá ngắn nhất (tự chèn >: / >; / >5 / >6 như ZebraDesigner làm), không cần mode A. ITF / UPC-A giữ nguyên dữ liệu.
//   2. Căn giữa trong ô khung: tường trái / phải = các đường dọc ^GB (hoặc cạnh hộp ^GB) bao quanh barcode, không có thì 0 / ^PW;
//      ^FXFIT<trái>,<phải> (VD ^FXFIT827,1181) = ô ghi thẳng trong mẫu, không xét đường kẻ (tâm cố định, giá trị dài ra thì nở đều 2 bên).
//      Độ rộng tính từ vạch đầu tới vạch cuối (đo bằng bộ xem trước: vạch bắt đầu đúng x của ^FO / ^FT; số dưới UPC-A thò ra 2 bên đều nhau):
//      Code 128 = 11 × (ký tự + 2) + 13 module; ITF = 6n + N + số chữ số × (3n + 2N) (n = ^BY rộng, N = n × tỉ lệ, số chữ số lẻ thì
//      máy in thêm 0 ở đầu, có check digit thì +1); UPC-A = 95 module (luôn 12 số).
//   3. Không vừa ô (kể cả lề trắng: Code 128 / ITF 10 module, UPC-A 9 module mỗi bên) thì giảm ^BY (độ rộng vạch nhỏ nhất) đến khi vừa.
// Bỏ qua (giữ nguyên) khi: barcode khác 3 loại trên, không xoay N, Code 128 mode khác N, dữ liệu còn biến {KEY}, có ký tự thoát ^FH,
// Code 128: ký tự ngoài ASCII in được / đã có mã chuyển kiểu riêng (> ở giữa dữ liệu); ITF / UPC-A: dữ liệu không phải toàn số
// (UPC-A quá 12 số), hoặc không xác định được ô.
public static class ZplBarcodeFit
{
    const int QuietModules = 10;

    public static bool HasMarker(string? zpl) => zpl != null && Regex.IsMatch(zpl, @"\^FX\s*FIT(?![A-Za-z_])", RegexOptions.IgnoreCase);

    public static string Apply(string zpl)
    {
        if (!HasMarker(zpl)) return zpl;
        return ZplLayout.LabelRegex.Replace(zpl, m => ApplyLabel(m.Value));
    }

    static string ApplyLabel(string label)
    {
        var layout = ZplLayout.Parse(label);

        // ^BY là giá trị mặc định kéo dài cho các field sau
        int byW = 2; string byRatio = "3"; int byH = 10;
        var edits = new List<(int Start, int Length, string Text)>();
        bool pending = false; // field có ^FXFIT mà không có dữ liệu (VD ^CI27^FXFIT^FS): đánh dấu cho field barcode ngay sau
        (int, int)? pendingCell = null;
        foreach (var f in layout.Fields)
        {
            var marker = f.FirstOrDefault(ZplLayout.IsFitMarker);
            bool marked = pending || marker != null;
            var cell = ZplLayout.FitCell(marker) ?? pendingCell;
            pending = marked && !f.Any(c => c.Code is "FD" or "FV");
            pendingCell = pending ? cell : null;
            var by = f.LastOrDefault(c => c.Code == "BY");
            if (by != null)
            {
                if (TryInt(Arg(by.Params, 0), out int w0) && w0 > 0) byW = w0;
                if (Arg(by.Params, 1) is { Length: > 0 } r) byRatio = r;
                if (TryInt(Arg(by.Params, 2), out int h0) && h0 > 0) byH = h0;
            }
            if (!marked || pending) continue;
            var fit = FitField(f, byW, byRatio, byH, layout, cell);
            if (fit != null) edits.AddRange(fit);
        }

        if (edits.Count == 0) return label;
        var sb = new StringBuilder(label);
        foreach (var e in edits.OrderByDescending(e => e.Start))
            sb.Remove(e.Start, e.Length).Insert(e.Start, e.Text);
        return sb.ToString();
    }

    // Mã barcode căn được
    public static bool CanFit(string code) => code is "BC" or "B2" or "BU";

    static List<(int, int, string)>? FitField(List<ZplLayout.Cmd> f, int byW, string byRatio, int byH, ZplLayout layout, (int, int)? fixedCell)
    {
        var bc = f.FirstOrDefault(c => CanFit(c.Code));
        var pos = ZplLayout.Position(f);
        var fd = f.FirstOrDefault(c => c.Code == "FD");
        if (bc == null || pos == null || fd == null) return null;

        string orientation = Arg(bc.Params, 0).ToUpperInvariant();
        if (orientation is not ("" or "N")) return null;
        if (!TryInt(Arg(pos.Params, 0), out int x) || !TryInt(Arg(pos.Params, 1), out int y)) return null;

        string raw = fd.Params;
        if (raw.Contains('{')) return null; // còn biến chưa điền (in khi mất mạng: trình duyệt điền sau)
        var fh = f.FirstOrDefault(c => c.Code == "FH");
        if (fh != null)
        {
            char esc = fh.Params.Length > 0 ? fh.Params[0] : '_';
            if (raw.Contains(esc)) return null;
        }

        // Độ rộng vạch -> độ rộng barcode, lề trắng (module) mỗi bên
        Func<int, int> widthOf;
        int quiet;
        string? newData = null;
        if (bc.Code == "BC")
        {
            if (Arg(bc.Params, 5).ToUpperInvariant() is not ("" or "N")) return null;
            string? data = StripStartCode(raw);
            if (data == null || data.Length == 0) return null;
            var encoded = Encode(data);
            if (encoded == null) return null;
            int modules = 11 * (encoded.Value.Symbols + 2) + 13;
            widthOf = w => modules * w;
            quiet = QuietModules;
            newData = encoded.Value.Data;
        }
        else
        {
            string digits = raw.Trim();
            if (digits.Length == 0 || !digits.All(char.IsAsciiDigit)) return null;
            if (bc.Code == "B2")
            {
                // ^B2 o,h,f,g,e: e = Y thì máy in thêm check digit
                int n = digits.Length + (Arg(bc.Params, 4).ToUpperInvariant() == "Y" ? 1 : 0);
                if (n % 2 == 1) n++;
                double ratio = double.TryParse(byRatio, NumberStyles.Float, CultureInfo.InvariantCulture, out double r) && r >= 2 && r <= 3 ? r : 3;
                widthOf = w => { int wide = (int)Math.Round(w * ratio); return 6 * w + wide + n * (3 * w + 2 * wide); };
                quiet = QuietModules;
            }
            else
            {
                if (digits.Length > 12) return null;
                widthOf = w => 95 * w;
                quiet = 9;
            }
        }

        int height = TryInt(Arg(bc.Params, 1), out int bh) && bh > 0 ? bh : byH;
        int top = pos.Code == "FT" ? y - height : y;
        if ((fixedCell ?? layout.FindCell(x, top, top + height)) is not { } cellRange) return null;
        var (left, right) = cellRange;
        int cell = right - left;

        int w = byW;
        while (w > 1 && widthOf(w) + 2 * quiet * w > cell) w--;
        int width = widthOf(w);
        int newX = left + Math.Max(0, (cell - width) / 2);

        var edits = new List<(int, int, string)>
        {
            (pos.Start, pos.Length, "^" + pos.Code + ReplaceArg(pos.Params, 0, newX.ToString(CultureInfo.InvariantCulture)))
        };
        if (newData != null) edits.Add((fd.Start, fd.Length, "^FD" + newData));
        var byInField = f.LastOrDefault(c => c.Code == "BY" && c.Start < bc.Start);
        if (w != byW)
        {
            if (byInField != null)
                edits.Add((byInField.Start, byInField.Length, "^BY" + ReplaceArg(byInField.Params, 0, w.ToString(CultureInfo.InvariantCulture))));
            else
                edits.Add((bc.Start, 0, $"^BY{w},{byRatio},{byH}"));
        }
        return edits;
    }

    // Bỏ mã bắt đầu >: (B) / >; (C) / >9 (A) ở đầu. Còn dấu > khác (chuyển kiểu riêng, ký tự đặc biệt) thì không xử lý.
    static string? StripStartCode(string raw)
    {
        string d = raw;
        if (d.Length >= 2 && d[0] == '>' && d[1] is ':' or ';' or '9') d = d[2..];
        return d.Contains('>') ? null : d;
    }

    // Mã hoá Code 128 ít ký tự nhất bằng kiểu B (ASCII 32..126) và C (2 chữ số). Trả về chuỗi ^FD kiểu Zebra + số ký tự dữ liệu
    // (không tính start, check, stop). Quy hoạch động theo vị trí + kiểu đang dùng; đổi kiểu tốn 1 ký tự.
    public static (string Data, int Symbols)? Encode(string data)
    {
        if (data.Any(ch => ch < 32 || ch > 126)) return null;
        int n = data.Length;
        const int B = 0, C = 1, Inf = int.MaxValue / 2;
        // cost[i, s] = số ký tự tối thiểu để mã hoá data[i..] khi đang ở kiểu s
        var cost = new int[n + 1, 2];
        var next = new (int pos, int set, bool sw)[n + 1, 2];
        cost[n, B] = cost[n, C] = 0;
        for (int i = n - 1; i >= 0; i--)
        {
            bool pair = i + 1 < n && char.IsAsciiDigit(data[i]) && char.IsAsciiDigit(data[i + 1]);
            // đang ở B: mã 1 ký tự ở B, hoặc đổi sang C (nếu có cặp số)
            int stayB = 1 + cost[i + 1, B];
            int toC = pair ? 2 + cost[i + 2, C] : Inf;
            (cost[i, B], next[i, B]) = stayB <= toC ? (stayB, (i + 1, B, false)) : (toC, (i + 2, C, true));
            // đang ở C: mã cặp số ở C, hoặc đổi sang B
            int stayC = pair ? 1 + cost[i + 2, C] : Inf;
            int toB = 2 + cost[i + 1, B];
            (cost[i, C], next[i, C]) = stayC <= toB ? (stayC, (i + 2, C, false)) : (toB, (i + 1, B, true));
        }
        bool canStartC = n >= 2 && char.IsAsciiDigit(data[0]) && char.IsAsciiDigit(data[1]);
        int startB = 1 + cost[1, B];
        int startC = canStartC ? 1 + cost[2, C] : Inf;

        var sb = new StringBuilder();
        int pos, set;
        if (startC < startB) { sb.Append(">;").Append(data, 0, 2); pos = 2; set = C; }
        else { sb.Append(">:"); AppendB(sb, data[0]); pos = 1; set = B; }
        while (pos < n)
        {
            var (np, ns, sw) = next[pos, set];
            if (sw) sb.Append(ns == C ? ">5" : ">6");
            if (ns == C) sb.Append(data, pos, 2); else AppendB(sb, data[pos]);
            pos = np; set = ns;
        }
        return (sb.ToString(), Math.Min(startB, startC));
    }

    static void AppendB(StringBuilder sb, char ch) => sb.Append(ch == '>' ? "><" : ch.ToString());

    static string Arg(string p, int i) => ZplLayout.Arg(p, i);
    static string ReplaceArg(string p, int i, string v) => ZplLayout.ReplaceArg(p, i, v);
    static bool TryInt(string s, out int v) => ZplLayout.TryInt(s, out v);
}
