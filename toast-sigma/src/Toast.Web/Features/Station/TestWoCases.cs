using Toast.Web.Features.Viindoo;

namespace Toast.Web.Features.Station;

/// <summary>
/// Các WO thử giả lập PO / Lot của đơn bán (để xem modal mở phiên hiển thị thế nào), tên = Toast:TestWo:Name + mã trường hợp,
/// VD NM/MO/991144 + 03 = NM/MO/99114403. Giống WO thử gốc (không gọi Viindoo, sản phẩm thử), riêng PO / Lot lấy từ đơn bán giả
/// qua đúng logic ViindooRpc.PickPoLot. Lines: true = dòng của sản phẩm WO; WoLine = dòng của WO khi sản phẩm ở nhiều dòng
/// (null = không xác định được). Po / Lot null = WO không có đơn bán.
/// </summary>
public static class TestWoCases
{
    public sealed record Case(string Code, string Title, string? Po, string? Lot, bool[] Lines, int? WoLine = null);

    public static readonly Case[] All =
    [
        new("01", "Đủ, đơn 1 dòng", "PO-0101", "0001-0-1126", [true]),
        new("02", "Đủ, đơn 3 dòng, WO ở dòng 2", "PO-0201,PO-0202,PO-0203", "0001-0-1026,0001-0-1126,0001-0-1226", [false, true, false]),
        new("03", "Đơn 5 dòng, chỉ có 4 PO / 4 Lot", "PO-1,PO-2,PO-3,PO-4", "L-1,L-2,L-3,L-4", [false, false, true, false, false]),
        new("04", "Đơn 2 dòng, chỉ có 1 PO / 1 Lot", "PO-0401", "0001-0-1126", [true, false]),
        new("05", "Đơn 3 dòng, có ô trống (\"A,,C\") = 2 PO / 2 Lot", "PO-0501,,PO-0503", "0001-0-1126,,0001-0-1126", [false, true, false]),
        new("06", "Đơn chưa điền PO / Lot", "", "", [true]),
        new("07", "Đơn 2 dòng, 2 PO nhưng 1 Lot", "PO-0701,PO-0702", "0001-0-1126", [true, true], 1),
        new("08", "WO không có đơn bán", null, null, [true]),
        new("09", "Sản phẩm ở 2 dòng khác PO, không xác định được dòng của WO", "PO-0901,PO-0902", "L-0901,L-0902", [true, true]),
        new("10", "Đơn 5 dòng, 5 PO nhưng 4 Lot", "PO-1,PO-2,PO-3,PO-4,PO-5", "L-1,L-2,L-3,L-4", [false, false, true, false, false]),
    ];

    // Trường hợp theo tên WO (null = WO thử gốc / không phải WO thử)
    public static Case? Find(TestWoOptions test, string? wo)
    {
        string name = (wo ?? "").Trim(), baseName = test.Name.Trim();
        if (baseName.Length == 0 || !name.StartsWith(baseName, StringComparison.OrdinalIgnoreCase)) return null;
        string code = name[baseName.Length..];
        return All.FirstOrDefault(c => c.Code == code);
    }

    // Điền po / lot_id (+ _line, _problem) vào info như ViindooRpc.GetLabelDataAsync, trả về cảnh báo
    public static async Task<List<string>> FillAsync(Case c, Dictionary<string, string> info, int productId)
    {
        var warnings = new List<string>();
        string so = "S-THU-" + c.Code;
        if (c.Po == null || c.Lot == null)
        {
            string message = "WO không có đơn bán (origin) nên không lấy được PO / Lot.";
            info["po_problem"] = info["lot_problem"] = message;
            warnings.Add(message);
            return warnings;
        }
        info["origin"] = info["sale_order"] = so;
        var lines = c.Lines.Select(own => new ViindooRpc.SaleLine(own ? productId : -1, 100)).ToList();
        var guess = new ViindooRpc.LineGuess(c.WoLine, "WO thử: không đoán được dòng.");
        Task<ViindooRpc.LineGuess> GuessLine() => Task.FromResult(guess);
        await ViindooRpc.PickPoLot(info, warnings, c.Po, c.Lot, lines, productId, so, GuessLine);
        return warnings;
    }
}
