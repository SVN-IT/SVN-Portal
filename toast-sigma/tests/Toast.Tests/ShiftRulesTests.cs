using Toast.Web.Features.Station;

namespace Toast.Tests;

// Quy tắc ca (Toast:Shifts): kiểm tra cấu hình, gán ca + giờ chốt cho phiên
public class ShiftRulesTests
{
    static ShiftOptions S(string name, string start, string end, string? close) => new() { Name = name, Start = start, End = end, CloseAt = close };

    // Công ty người dùng: ca ngày 08–18 chốt 00:00 hôm sau, ca đêm 20–08 chốt 12:00 hôm sau
    static readonly List<ShiftOptions> Company = [S("Ngày", "08:00", "18:00", "00:00"), S("Đêm", "20:00", "08:00", "12:00")];

    static DateTime At(int day, int hour, int minute = 0) => new(2026, 11, day, hour, minute, 0);

    [Theory]
    [InlineData("08:00", 480)]
    [InlineData("8:00", 480)]
    [InlineData("8h", 480)]
    [InlineData("8h30", 510)]
    [InlineData("08.30", 510)]
    [InlineData("24:00", 0)]
    [InlineData(" 23:59 ", 1439)]
    [InlineData("25:00", null)]
    [InlineData("8:60", null)]
    [InlineData("abc", null)]
    [InlineData("", null)]
    public void ParseMinutes_accepts_common_forms(string text, int? expected) =>
        Assert.Equal(expected, ShiftRules.ParseMinutes(text));

    [Fact]
    public void Normalize_formats_times()
    {
        var n = Assert.Single(ShiftRules.Normalize([S(" Ngày ", "8h", "18.00", "24:00")]));
        Assert.Equal(("Ngày", "08:00", "18:00", "00:00"), (n.Name, n.Start, n.End, n.CloseAt));
    }

    [Fact]
    public void Company_config_is_valid_with_explanations()
    {
        var c = ShiftRules.Check(Company);
        Assert.Empty(c.Errors);
        Assert.Empty(c.Warnings);
        Assert.Contains("Tự chốt 00:00 hôm sau", c.Explain[0]);
        Assert.Contains("cách giờ bắt đầu 16 giờ", c.Explain[0]);
        Assert.Contains("Tự chốt 12:00 hôm sau", c.Explain[1]);
    }

    [Theory]
    [InlineData("", "08:00", "18:00", "00:00", "chưa có tên")]
    [InlineData("Ca rất rất rất rất dài quá", "08:00", "18:00", "00:00", "tối đa 20")]
    [InlineData("Ngày", "", "18:00", "00:00", "giờ bắt đầu trống")]
    [InlineData("Ngày", "8x", "18:00", "00:00", "sai dạng")]
    [InlineData("Ngày", "08:00", "08:00", "00:00", "trùng nhau")]
    [InlineData("Ngày", "08:00", "18:00", "08:00", "trùng giờ bắt đầu")]
    [InlineData("Ngày", "08:00", "18:00", "12:00", "nằm trong giờ làm")]
    [InlineData("Ngày", "08:00", "18:00", "19:00", "trước khi ca Đêm bắt đầu")]
    public void Day_shift_errors(string name, string start, string end, string close, string error)
    {
        var c = ShiftRules.Check([S(name, start, end, close), S("Đêm", "20:00", "08:00", "12:00")]);
        Assert.Contains(c.Errors, e => e.Contains(error));
    }

    [Fact]
    public void Duplicate_names_and_starts_and_too_many_are_errors()
    {
        Assert.Contains(ShiftRules.Check([S("A", "08:00", "18:00", null), S("a", "20:00", "08:00", null)]).Errors, e => e.Contains("trùng"));
        Assert.Contains(ShiftRules.Check([S("A", "08:00", "18:00", null), S("B", "08:00", "12:00", null)]).Errors, e => e.Contains("cùng giờ bắt đầu"));
        var many = Enumerable.Range(0, ShiftRules.MaxShifts + 1).Select(i => S("C" + i, $"{i:00}:00", $"{i:00}:30", null));
        Assert.Contains(ShiftRules.Check(many).Errors, e => e.Contains("Tối đa"));
    }

    [Fact]
    public void Overlap_and_empty_are_warnings()
    {
        var c = ShiftRules.Check([S("Ngày", "08:00", "21:00", "00:00"), S("Đêm", "20:00", "08:00", "12:00")]);
        Assert.Empty(c.Errors);
        Assert.Contains(c.Warnings, w => w.Contains("chồng 1 giờ"));
        Assert.Contains(ShiftRules.Check([]).Warnings, w => w.Contains("Chưa có ca"));
    }

    // 1 ca: chỉ cần chốt ngoài giờ làm (trước đây lỗi vì không có ca kế)
    [Fact]
    public void Single_shift_only_needs_close_outside_work()
    {
        Assert.Empty(ShiftRules.Check([S("Hành chính", "08:00", "17:00", "06:00")]).Errors);
        Assert.Contains(ShiftRules.Check([S("Hành chính", "08:00", "17:00", "12:00")]).Errors, e => e.Contains("nằm trong giờ làm"));
        // Đến sớm (07:00, trước Start sau giờ chốt): chốt lượt sau
        Assert.Equal(At(21, 6), ShiftRules.Assign([S("Hành chính", "08:00", "17:00", "06:00")], At(20, 7))!.CloseAt);
    }

    [Theory]
    [InlineData(20, 8, 0, "Ngày", 21, 0)]    // vào ca ngày
    [InlineData(20, 7, 30, "Đêm", 20, 12)]   // trước 08:00 vẫn thuộc ca đêm (bắt đầu 20:00 hôm trước)
    [InlineData(20, 19, 0, "Ngày", 21, 0)]   // tăng ca sau 18:00, trước khi ca đêm bắt đầu
    [InlineData(20, 20, 0, "Đêm", 21, 12)]   // vào ca đêm
    [InlineData(20, 23, 59, "Đêm", 21, 12)]
    [InlineData(21, 2, 0, "Đêm", 21, 12)]    // qua 0 giờ: lượt ca đêm bắt đầu 20:00 hôm trước
    public void Assign_by_latest_start(int day, int hour, int minute, string shift, int closeDay, int closeHour)
    {
        var a = ShiftRules.Assign(Company, At(day, hour, minute))!;
        Assert.Equal(shift, a.Shift);
        Assert.Equal(At(closeDay, closeHour), a.CloseAt);
    }

    // Người dùng đặt Start sớm hơn giờ làm thật để công nhân đến sớm vẫn đúng ca
    [Fact]
    public void Early_start_catches_early_workers()
    {
        List<ShiftOptions> shifts = [S("Ngày", "07:30", "18:00", "00:00"), S("Đêm", "19:30", "08:00", "12:00")];
        Assert.Equal("Ngày", ShiftRules.Assign(shifts, At(20, 7, 40))!.Shift);
    }

    // Lệnh có phiên trước trong nhóm: theo ca của phiên đó (2 ca không làm chung WO)
    [Fact]
    public void Assign_inherits_previous_shift_of_group()
    {
        // Ca đêm mở lại lệnh lúc 10:00 (khung ca ngày): vẫn ca đêm, chốt 12:00 cùng ngày (lượt đêm bắt đầu 20:00 hôm trước)
        var a = ShiftRules.Assign(Company, At(21, 10), inheritShift: "đêm")!;
        Assert.Equal(("Đêm", (DateTime?)At(21, 12)), (a.Shift, a.CloseAt));
        // Mở lúc 13:00 (đã qua giờ chốt lượt trước): sang lượt sau
        Assert.Equal(At(22, 12), ShiftRules.Assign(Company, At(21, 13), inheritShift: "Đêm")!.CloseAt);
        // Ca cũ không còn trong cấu hình: gán theo giờ
        Assert.Equal("Ngày", ShiftRules.Assign(Company, At(21, 10), inheritShift: "Chiều")!.Shift);
    }

    [Fact]
    public void Assign_without_close_or_with_bad_config()
    {
        var a = ShiftRules.Assign([S("Ngày", "08:00", "18:00", null), S("Đêm", "20:00", "08:00", "12:00")], At(20, 9))!;
        Assert.Equal(("Ngày", (DateTime?)null), (a.Shift, a.CloseAt));
        Assert.Null(ShiftRules.Assign([], At(20, 9)));
        Assert.Null(ShiftRules.Assign([S("Ngày", "08:00", "18:00", "12:00")], At(20, 9)));
    }
}
