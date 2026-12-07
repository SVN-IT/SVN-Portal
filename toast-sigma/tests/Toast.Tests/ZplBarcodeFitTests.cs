using Toast.Web.Features.LabelTemplate;

namespace Toast.Tests;

public class ZplBarcodeFitTests
{
    // Khung 2 ô (giống tem carton Sling): viền trái 96..108, vách giữa 1175..1187, viền phải 2253..2265
    const string Label = """
        ^XA^PW2362^LL3543
        ^FO96,114^GB0,3283,12^FS
        ^FO1175,2605^GB0,789,12^FS
        ^FO2253,114^GB0,3283,12^FS
        ^FT0,2789^A0N,92,96^FDQuantity^FS^CI27
        ^FXFIT^FS^BY9,3,339^FT385,3282^BCN,,N,N
        ^FH\^FD>:{QTY}^FS
        ^FXFIT^BY6,3,339^FT1318,3282^BCN,,N,N
        ^FH\^FD>:{LOT_ID}^FS
        ^XZ
        """;

    [Theory]
    [InlineData("HW0169", ">:HW>50169", 5)]          // giống ZebraDesigner tự mã hoá
    [InlineData("4500012345", ">;4500012345", 5)]    // toàn số: kiểu C, 2 chữ số / ký tự
    [InlineData("30", ">;30", 1)]
    [InlineData("125", ">:125", 3)]                  // số lẻ ngắn: B ngắn bằng hoặc hơn
    [InlineData("PVT", ">:PVT", 3)]
    [InlineData("0001-0-0626", ">;0001>6-0->50626", 9)]
    [InlineData("A>B", ">:A><B", 3)]                 // dấu > viết là >< trong ZPL
    public void Encode_uses_fewest_symbols(string data, string expected, int symbols)
    {
        var r = ZplBarcodeFit.Encode(data);
        Assert.NotNull(r);
        Assert.Equal(expected, r.Value.Data);
        Assert.Equal(symbols, r.Value.Symbols);
    }

    [Fact]
    public void Unmarked_zpl_is_unchanged()
    {
        string zpl = Label.Replace("^FXFIT^FS", "").Replace("^FXFIT", "");
        string filled = ZplVariables.Apply(zpl, [new() { Key = "QTY", Value = "240" }, new() { Key = "LOT_ID", Value = "0001-0-0626" }]);
        Assert.Contains("^FT385,3282", filled);
        Assert.Contains("^FD>:240^FS", filled);
        Assert.Contains("^FD>:0001-0-0626^FS", filled);
    }

    [Fact]
    public void Marked_barcodes_are_centered_in_their_cell()
    {
        string filled = ZplVariables.Apply(Label, [new() { Key = "QTY", Value = "240" }, new() { Key = "LOT_ID", Value = "0001-0-0626" }]);
        // QTY ">:240" = 3 ký tự B -> 11 * 5 + 13 = 68 module * 9 = 612; ô 108..1175 -> x = 108 + (1067 - 612) / 2 = 335
        Assert.Contains("^BY9,3,339^FT335,3282", filled);
        Assert.Contains("^FD>:240^FS", filled);
        // Lot 9 ký tự -> 11 * 11 + 13 = 134 module * 6 = 804; ô 1187..2253 -> x = 1187 + (1066 - 804) / 2 = 1318
        Assert.Contains("^BY6,3,339^FT1318,3282", filled);
        Assert.Contains("^FD>;0001>6-0->50626^FS", filled);
    }

    [Fact]
    public void Too_wide_barcode_gets_narrower_bars()
    {
        string filled = ZplVariables.Apply(Label, [new() { Key = "QTY", Value = "1" }, new() { Key = "LOT_ID", Value = "0001-0-0626-REWORK-ABCDEFGH" }]);
        // ^BY6 không vừa ô 1066 dots (kể cả lề 10 module mỗi bên) -> giảm
        Assert.DoesNotContain("^BY6,3,339^FT", filled.Split("^FH")[2]);
        Assert.Matches(@"\^FXFIT\^BY[1-3],3,339\^FT\d+,3282", filled);
    }

    [Fact]
    public void Barcode_with_unfilled_variable_is_left_as_is()
    {
        // xem trước mẫu chưa điền / in khi mất mạng (trình duyệt điền biến sau)
        string filled = ZplVariables.Apply(Label, [new() { Key = "QTY", Value = "30" }]);
        Assert.Contains("^BY6,3,339^FT1318,3282", filled);
        Assert.Contains("^FD>:{LOT_ID}^FS", filled);
    }

    [Fact]
    public void Fitted_label_renders()
    {
        string filled = ZplVariables.Apply(Label, [new() { Key = "QTY", Value = "240" }, new() { Key = "LOT_ID", Value = "0001-0-0626" }]);
        var result = ZplPreviewService.Render(filled, "4x6", 24);
        Assert.Single(result.Images);
        Assert.Empty(result.SkippedElements);
    }

    // Tem case (ZebraDesigner, không có đường kẻ dọc -> ô = cả tem 0..1181): ITF (^B2) và UPC-A (^BU) có ^FXFIT
    const string CaseLabel = """
        ^XA^PW1181^LL1181
        ^FXFIT^BY6,2,300^FT241,569^B2N,,N,N
        ^FH\^FD{CASE_UPC}^FS
        ^FXFIT^BY8,2,118^FT921,815^B2N,,N,N
        ^FH\^FD{CP_QTY}^FS
        ^FXFIT^BY5,2,144^FT193,997^BUN,,Y,N,Y
        ^FH\^FD{UNIT_UPC}^FS
        ^XZ
        """;

    [Fact]
    public void Itf_and_upc_are_centered()
    {
        string filled = ZplVariables.Apply(CaseLabel, [
            new() { Key = "CASE_UPC", Value = "10012345678902" }, new() { Key = "CP_QTY", Value = "24" }, new() { Key = "UNIT_UPC", Value = "01234567890" }]);
        // ITF 14 số, ^BY6 tỉ lệ 2: 6*6 + 12 + 14 * (18 + 24) = 636 -> x = (1181 - 636) / 2 = 272
        Assert.Contains("^BY6,2,300^FT272,569", filled);
        // ITF 2 số, ^BY8: 6*8 + 16 + 2 * (24 + 32) = 176 -> x = 502
        Assert.Contains("^BY8,2,118^FT502,815", filled);
        // UPC-A 95 module * 5 = 475 -> x = 353; dữ liệu giữ nguyên
        Assert.Contains("^BY5,2,144^FT353,997", filled);
        Assert.Contains("^FD01234567890^FS", filled);
        Assert.Empty(ZplPreviewService.Render(filled, null, 12).SkippedElements);
    }

    [Fact]
    public void Itf_odd_digits_and_check_digit_count_as_even()
    {
        // 3 số -> máy in thêm 0 ở đầu = 4 số: 48 + 16 + 4 * 56 = 288 -> x = 446
        Assert.Contains("^FT446,815", ZplVariables.Apply(CaseLabel, [new() { Key = "CP_QTY", Value = "123" }]));
        // 3 số + check digit (e = Y) = 4 số: cùng độ rộng
        string withCheck = CaseLabel.Replace("^FT921,815^B2N,,N,N", "^FT921,815^B2N,,N,N,Y");
        Assert.Contains("^FT446,815", ZplVariables.Apply(withCheck, [new() { Key = "CP_QTY", Value = "123" }]));
    }

    [Fact]
    public void Upc_too_wide_gets_narrower_bars_and_non_digits_are_left_as_is()
    {
        // Tem 400 điểm: ^BY5 = 475 + lề 9 module * 2 không vừa -> ^BY3 (285 + 54 = 339) -> x = (400 - 285) / 2 = 57
        string narrow = CaseLabel.Replace("^PW1181", "^PW400");
        Assert.Contains("^BY3,2,144^FT57,997", ZplVariables.Apply(narrow, [new() { Key = "UNIT_UPC", Value = "01234567890" }]));
        // Không phải toàn số: máy in không in được, Toast không căn
        Assert.Contains("^FT193,997", ZplVariables.Apply(CaseLabel, [new() { Key = "UNIT_UPC", Value = "ABC" }]));
    }

    // ^FXFIT<trái>,<phải>: ô ghi trong mẫu (tem POP không có đường kẻ): tâm cố định 1004, dài ra thì nở 2 bên, không vừa thì giảm ^BY
    [Fact]
    public void Fixed_cell_keeps_center()
    {
        string pop = CaseLabel.Replace("^FXFIT^BY8,2,118^FT921,815", "^FXFIT827,1181^BY8,2,118^FT921,815");
        // 2 số: 176 -> x = 827 + (354 - 176) / 2 = 916 (không có ô thì ra giữa tem 502)
        Assert.Contains("^BY8,2,118^FT916,815", ZplVariables.Apply(pop, [new() { Key = "CP_QTY", Value = "06" }]));
        // 1 số = 2 số (máy in thêm 0)
        Assert.Contains("^BY8,2,118^FT916,815", ZplVariables.Apply(pop, [new() { Key = "CP_QTY", Value = "6" }]));
        // 3 số: ^BY8 = 288 + lề 160 không vừa 354 -> ^BY6 = 216 -> x = 827 + 69 = 896
        Assert.Contains("^BY6,2,118^FT896,815", ZplVariables.Apply(pop, [new() { Key = "CP_QTY", Value = "123" }]));
        // Ô không vừa barcode: vẫn căn theo ô (giảm ^BY tới 1)
        Assert.Contains("^FT", ZplVariables.Apply(pop.Replace("^FXFIT827,1181", "^FXFIT1181,827"), [new() { Key = "CP_QTY", Value = "06" }]));
    }

    // In ra máy 600 dpi: ô ^FXFIT827,1181 nhân đôi cùng toạ độ khác -> barcode vẫn ở cột phải (trước đây giữ 827,1181 -> ra giữa tem, cạnh chữ UNIT-UPC)
    [Fact]
    public void Fixed_cell_follows_printer_dpi()
    {
        string pop = CaseLabel.Replace("^FXFIT^BY8,2,118^FT921,815", "^FXFIT827,1181^BY8,2,118^FT921,815");
        var (up, error) = ZplDpi.Convert(pop, 300, 600);
        Assert.Null(error);
        Assert.Contains("^FXFIT1654,2362^BY16,2,236", up);
        // ^BY16 ITF 2 số = 352 -> x = 1654 + (708 - 352) / 2 = 1832 = 2 × 916 (bản 300 dpi)
        Assert.Contains("^BY16,2,236^FT1832,1630", ZplVariables.Apply(up!, [new() { Key = "CP_QTY", Value = "06" }]));
        // Ngược lại 600 -> 300 trả về đúng ô cũ; comment khác giữ nguyên
        Assert.Contains("^FXFIT827,1181", ZplDpi.Convert(up!, 600, 300).zpl);
        Assert.Contains("^FX UPC-A 2 ban 10,20^FS", ZplDpi.Convert("^XA^FX UPC-A 2 ban 10,20^FS^XZ", 300, 600).zpl);
    }

    // Xem trước: ITF số chữ số lẻ thì thêm 0 như máy in (thư viện vẽ bỏ cả barcode); ZPL gửi máy in không đổi
    [Fact]
    public void Preview_pads_odd_itf()
    {
        Assert.Equal("^XA^BY8,2,118^FT921,815^B2N,,N,N^FD06^FS^XZ", ZplPreviewService.PadOddItf("^XA^BY8,2,118^FT921,815^B2N,,N,N^FD6^FS^XZ"));
        Assert.Equal("^XA^B2N,,N,N,Y^FD123^FS^XZ", ZplPreviewService.PadOddItf("^XA^B2N,,N,N,Y^FD123^FS^XZ"));
        string filled = ZplVariables.Apply(CaseLabel, [new() { Key = "CASE_UPC", Value = "10745883786173" }, new() { Key = "CP_QTY", Value = "6" }, new() { Key = "UNIT_UPC", Value = "01234567890" }]);
        Assert.Empty(ZplPreviewService.Render(filled, null, 12).SkippedElements);
    }
}
