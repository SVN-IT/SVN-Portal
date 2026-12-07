using System.Globalization;
using System.Text.RegularExpressions;

namespace Toast.Web.Features.Station;

/// <summary>
/// 1 ca làm việc (Toast:Shifts, sửa ở màn Cài đặt). Giờ dạng "HH:mm". CloseAt trống = phiên của ca không tự chốt.
/// </summary>
public class ShiftOptions
{
    public string Name { get; set; } = "";
    public string Start { get; set; } = "";
    public string End { get; set; } = "";
    public string? CloseAt { get; set; }
}

// Ca + giờ chốt gán cho 1 phiên lúc mở (lưu lên Toast_Session.Shift / CloseAt). CloseAt null = ca không tự chốt
public sealed record ShiftAssignment(string Shift, DateTime? CloseAt);

// Kết quả kiểm tra cấu hình ca: Errors chặn lưu; Warnings chỉ nhắc; Explain = giải thích từng ca (cùng thứ tự danh sách)
public sealed record ShiftCheck(List<string> Errors, List<string> Warnings, List<string> Explain);

/// <summary>
/// Quy tắc ca (người dùng chốt 19/11/2026):
/// - Phiên thuộc ca **bắt đầu gần nhất trước giờ mở phiên** (đặt Start sớm hơn giờ làm thật để công nhân đến sớm vẫn đúng ca). Lệnh có phiên
///   trước trong cùng nhóm thì theo ca của phiên đó (2 ca không làm chung WO).
/// - Giờ chốt = lượt ca (ngày mở ca + Start) + khoảng từ Start tới CloseAt, tức lần đầu tới CloseAt sau giờ End.
/// - CloseAt phải nằm ngoài giờ làm của ca (từ End tới trước Start) và từ lúc ca kế bắt đầu trở đi (phiên mở muộn / tăng ca vẫn thuộc ca này
///   cho tới khi ca kế bắt đầu), để giờ chốt luôn sau giờ mở phiên và trước lượt ca hôm sau.
///   Chỉ 1 ca: chỉ cần ngoài giờ làm; phiên mở từ giờ chốt đến trước Start (đến sớm) chốt vào lượt sau.
/// </summary>
public static partial class ShiftRules
{
    const int Day = 24 * 60;
    public const int MaxShifts = 10;
    // Tên ca ghi vào EndedBy (tối đa 50 ký tự) và cột Shift
    public const int MaxNameLength = 20;

    [GeneratedRegex(@"^(\d{1,2})(?:\s*[:hH.]\s*(\d{1,2})?)?$")]
    private static partial Regex TimeRegex();

    // "08:00", "8:00", "8h", "8h30", "08.30", "24:00" (= 00:00) → phút trong ngày; sai dạng = null
    public static int? ParseMinutes(string? text)
    {
        var m = TimeRegex().Match((text ?? "").Trim());
        if (!m.Success) return null;
        int h = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        int min = m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0;
        if (h == 24 && min == 0) return 0;
        if (h > 23 || min > 59) return null;
        return h * 60 + min;
    }

    public static string Format(int minutes) => $"{minutes / 60:00}:{minutes % 60:00}";

    // Ca đã chuẩn hoá (tên cắt khoảng trắng, giờ dạng HH:mm); giờ sai dạng giữ nguyên để báo lỗi
    public static List<ShiftOptions> Normalize(IEnumerable<ShiftOptions>? shifts) => (shifts ?? []).Select(s => new ShiftOptions
    {
        Name = (s.Name ?? "").Trim(),
        Start = Norm(s.Start) ?? "",
        End = Norm(s.End) ?? "",
        CloseAt = Norm(s.CloseAt)
    }).ToList();

    static string? Norm(string? text) => string.IsNullOrWhiteSpace(text) ? null
        : ParseMinutes(text) is int m ? Format(m) : text.Trim();

    sealed record Parsed(ShiftOptions Source, int Start, int End, int? Close);

    public static ShiftCheck Check(IEnumerable<ShiftOptions>? input)
    {
        var shifts = Normalize(input);
        var errors = new List<string>();
        var warnings = new List<string>();
        var explain = shifts.Select(_ => "").ToList();
        if (shifts.Count == 0)
        {
            warnings.Add("Chưa có ca nào: phiên không tự chốt, admin phải bấm Kết thúc ở màn Phiên làm việc.");
            return new(errors, warnings, explain);
        }
        if (shifts.Count > MaxShifts) errors.Add($"Tối đa {MaxShifts} ca.");

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var parsed = new List<Parsed?>();
        for (int i = 0; i < shifts.Count; i++)
        {
            var s = shifts[i];
            string label = s.Name.Length > 0 ? $"Ca {s.Name}" : $"Ca dòng {i + 1}";
            int before = errors.Count;
            if (s.Name.Length == 0) errors.Add($"{label}: chưa có tên ca.");
            else if (s.Name.Length > MaxNameLength) errors.Add($"{label}: tên ca tối đa {MaxNameLength} ký tự.");
            else if (!names.Add(s.Name)) errors.Add($"{label}: tên ca bị trùng.");
            int? start = ParseMinutes(s.Start), end = ParseMinutes(s.End);
            int? close = s.CloseAt == null ? null : ParseMinutes(s.CloseAt);
            if (start == null) errors.Add($"{label}: giờ bắt đầu {(s.Start.Length == 0 ? "trống" : $"\"{s.Start}\" sai dạng (VD 08:00)")}.");
            if (end == null) errors.Add($"{label}: giờ kết thúc {(s.End.Length == 0 ? "trống" : $"\"{s.End}\" sai dạng (VD 18:00)")}.");
            if (s.CloseAt != null && close == null) errors.Add($"{label}: giờ chốt \"{s.CloseAt}\" sai dạng (VD 00:00).");
            if (start != null && start == end) errors.Add($"{label}: giờ bắt đầu và kết thúc trùng nhau ({Format(start.Value)}).");
            parsed.Add(errors.Count == before ? new Parsed(s, start!.Value, end!.Value, close) : null);
        }

        var valid = parsed.Where(p => p != null).Select(p => p!).ToList();
        foreach (var g in valid.GroupBy(p => p.Start).Where(g => g.Count() > 1))
            errors.Add($"Ca {string.Join(", ", g.Select(p => p.Source.Name))} cùng giờ bắt đầu {Format(g.Key)}: không biết phiên thuộc ca nào.");

        for (int i = 0; i < shifts.Count; i++)
        {
            if (parsed[i] is not { } p) continue;
            var next = Next(valid, p);
            int work = Mod(p.End - p.Start);                          // độ dài giờ làm
            int window = next == null ? Day : Mod(next.Start - p.Start); // phiên mở trong khoảng này thuộc ca p
            string name = p.Source.Name;
            string range = $"{Format(p.Start)}–{Format(p.End)}";
            string own = next == null ? "Mọi phiên thuộc ca này (chỉ có 1 ca)."
                : $"Phiên mở từ {Format(p.Start)} đến trước {Format(next.Start)} (ca {next.Source.Name} bắt đầu) thuộc ca này.";
            if (next != null && work > window)
                warnings.Add($"Ca {name} làm đến {Format(p.End)} nhưng từ {Format(next.Start)} phiên mở mới đã thuộc ca {next.Source.Name} " +
                             $"(chồng {Duration(work - window)}). Đúng nếu cố ý cho ca {next.Source.Name} đến sớm.");
            if (p.Close is not int close)
            {
                explain[i] = $"{own} Không tự chốt: admin phải kết thúc tay.";
                continue;
            }
            int c = Mod(close - p.Start);
            if (c == 0)
                errors.Add($"Ca {name}: giờ chốt {Format(close)} trùng giờ bắt đầu ca. Chốt phải sau khi ca làm xong ({Format(p.End)}).");
            else if (c < work)
                errors.Add($"Ca {name}: giờ chốt {Format(close)} nằm trong giờ làm {range}. Chốt phải từ {Format(p.End)} trở đi và trước {Format(p.Start)} hôm sau.");
            else if (next != null && c < window)
                errors.Add($"Ca {name}: giờ chốt {Format(close)} trước khi ca {next!.Source.Name} bắt đầu ({Format(next.Start)}). Phiên mở từ " +
                           $"{Format(close)} đến {Format(next.Start)} (tăng ca) vẫn thuộc ca {name} sẽ bị chốt vào hôm sau giữa giờ làm. Chốt phải từ {Format(next.Start)} trở đi.");
            else
                explain[i] = $"{own} Tự chốt {Format(close)} {DayWord(p.Start + c)} (tính từ ngày bắt đầu ca), cách giờ bắt đầu {Duration(c)}.";
        }
        return new(errors, warnings, explain);
    }

    // Ca cho phiên mở lúc now. inheritShift = ca của phiên trước trong nhóm lệnh (còn trong cấu hình thì dùng). Cấu hình lỗi / không có ca = null
    public static ShiftAssignment? Assign(IEnumerable<ShiftOptions>? input, DateTime now, string? inheritShift = null)
    {
        var shifts = Normalize(input);
        if (shifts.Count == 0 || Check(shifts).Errors.Count > 0) return null;
        var list = shifts.Select(s => new Parsed(s, ParseMinutes(s.Start)!.Value, ParseMinutes(s.End)!.Value, ParseMinutes(s.CloseAt))).ToList();
        int nowMin = now.Hour * 60 + now.Minute;
        var shift = list.FirstOrDefault(p => inheritShift != null && string.Equals(p.Source.Name, inheritShift, StringComparison.OrdinalIgnoreCase))
                    ?? list.OrderBy(p => Mod(nowMin - p.Start)).First();
        if (shift.Close is not int close) return new(shift.Source.Name, null);
        // Lượt ca: lần gần nhất tới giờ Start (≤ now)
        var start = now.Date.AddMinutes(shift.Start);
        if (start > now) start = start.AddDays(-1);
        var closeAt = start.AddMinutes(Mod(close - shift.Start));
        // Theo ca của phiên trước nhưng mở ngoài khung của ca (VD đến sớm trước Start): giờ chốt lượt trước đã qua thì sang lượt sau
        while (closeAt <= now) closeAt = closeAt.AddDays(1);
        return new(shift.Source.Name, closeAt);
    }

    public sealed record Window(string Name, DateTime From, DateTime To);

    // Ngày sản xuất D (trang chủ admin): từ Start của ca bắt đầu sớm nhất trong ngày (VD 08:00) tới cùng giờ hôm sau; ca = [Start, Start ca kế)
    // → ca đêm 20:00–08:00 hôm sau thuộc ngày D, giống luật "phiên thuộc ca bắt đầu gần nhất trước giờ mở". Cấu hình lỗi / không có ca: 00:00–24:00, không chia ca
    public static (DateTime From, DateTime To, List<Window> Shifts) ProductionDay(IEnumerable<ShiftOptions>? input, DateTime day)
    {
        var shifts = Normalize(input);
        day = day.Date;
        if (shifts.Count == 0 || Check(shifts).Errors.Count > 0) return (day, day.AddDays(1), []);
        var starts = shifts.Select(s => (s.Name, Start: ParseMinutes(s.Start)!.Value)).OrderBy(s => s.Start).ToList();
        var from = day.AddMinutes(starts[0].Start);
        var to = from.AddDays(1);
        var windows = starts.Select((s, i) => new Window(s.Name, day.AddMinutes(s.Start), i + 1 < starts.Count ? day.AddMinutes(starts[i + 1].Start) : to)).ToList();
        return (from, to, windows);
    }

    static Parsed? Next(List<Parsed> all, Parsed p) =>
        all.Where(x => x != p && x.Start != p.Start).OrderBy(x => Mod(x.Start - p.Start)).FirstOrDefault();

    static int Mod(int minutes) => ((minutes % Day) + Day) % Day;

    static string DayWord(int minutesFromMidnight) => minutesFromMidnight >= Day ? "hôm sau" : "cùng ngày";

    static string Duration(int minutes)
    {
        int h = minutes / 60, m = minutes % 60;
        return h == 0 ? $"{m} phút" : m == 0 ? $"{h} giờ" : $"{h} giờ {m} phút";
    }
}
