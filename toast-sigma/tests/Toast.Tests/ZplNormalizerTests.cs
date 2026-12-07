using System.Text.Json;
using Toast.Web.Features.LabelTemplate;

namespace Toast.Tests;

/// <summary>Công cụ Chuẩn hoá ZPL (màn Mẫu tem): đọc chữ / barcode, thay biến, căn giữa.</summary>
public class ZplNormalizerTests(ToastFactory factory) : IClassFixture<ToastFactory>
{
    // Rút gọn từ tem carton Sling (ZebraDesigner xuất, có ^FH\ và ^CI27 sau mỗi dòng chữ)
    const string Zpl = "^XA^PW2362^LL3543\r\n" +
        "^FO96,114^GB0,3283,12^FS\r\n" +
        "^FO1183,2605^GB0,789,12^FS\r\n" +
        "^FO2253,114^GB0,3283,12^FS\r\n" +
        "^FT186,1846^A0N,92,96^FH\\^CI28^FDToast PO Number:^FS^CI27\r\n" +
        "^FT1010,2022^A0N,92,96^FH\\^CI28^FDPO12345^FS^CI27\r\n" +
        "^BY14,3,339^FT474,2443^BCN,,N,N\r\n^FH\\^FD>:PO1>52345^FS\r\n" +
        "^FT0,2878^A0N,92,96^FB1292,1,24,C^FH\\^CI28^FD{QTY}\\5C&^FS^CI27\r\n" +
        "^FT186,1106^A0N,92,96^FH\\^CI28^FDModel: {MODEL}^FS^CI27\r\n" +
        "^BY9,3,339^FT389,3282^BCN,,N,N\r\n^FH\\^FD>:30^FS\r\n" +
        "^XZ";

    static ZplNormalizer.Field Find(List<ZplNormalizer.Field> fields, string kind, string sample) =>
        fields.Single(f => f.Kind == kind && f.Sample == sample);

    [Fact]
    public void Analyze_lists_text_and_barcodes_with_decoded_samples()
    {
        var fields = ZplNormalizer.Analyze(Zpl);
        Assert.Equal(6, fields.Count); // 3 đường ^GB không tính
        Assert.Equal("Code 128", Find(fields, "barcode", "PO12345").Symbology); // >:PO1>52345 -> PO12345
        Assert.False(Find(fields, "text", "PO12345").Centered);
        var qty = Find(fields, "text", "{QTY}"); // bỏ đuôi \5C& của ^FB
        Assert.Equal("QTY", qty.Variable);
        Assert.True(qty.Centered);
        Assert.True(Find(fields, "text", "Model: {MODEL}").MixedVariable);
    }

    [Fact]
    public void Apply_replaces_variable_and_centers_like_zebradesigner_block()
    {
        var fields = ZplNormalizer.Analyze(Zpl);
        var (zpl, warnings) = ZplNormalizer.Apply(Zpl, [
            new() { Id = Find(fields, "text", "PO12345").Id, Variable = "{PO}", Center = true },
            new() { Id = Find(fields, "barcode", "PO12345").Id, Variable = "PO", Center = true },
            new() { Id = Find(fields, "barcode", "30").Id, Center = true }
        ]);
        Assert.Empty(warnings);
        // chữ: x = mép trái ô (đường 96..108), rộng ô 108..2253, căn giữa, đuôi xuống dòng như ZebraDesigner; x cũ ghi ở ^FXX
        Assert.Contains("^FXX1010^FT108,2022^A0N,92,96^FB2145,1,0,C^FH\\^CI28^FD{PO}\\5C&^FS", zpl);
        // barcode: ^FXFIT trước ^BY, dữ liệu không còn mã kiểu
        Assert.Contains("^FXFIT^BY14,3,339^FT474,2443^BCN,,N,N\r\n^FH\\^FD{PO}^FS", zpl);
        // căn giữa giá trị cố định: ghi lại dạng chưa mã hoá
        Assert.Contains("^FXFIT^BY9,3,339^FT389,3282^BCN,,N,N\r\n^FH\\^FD30^FS", zpl);
        // phần không chọn giữ nguyên
        Assert.Contains("^FT186,1846^A0N,92,96^FH\\^CI28^FDToast PO Number:^FS^CI27", zpl);
        Assert.Contains("^FD{QTY}\\5C&", zpl);
    }

    [Fact]
    public void Apply_turns_centering_off()
    {
        var fields = ZplNormalizer.Analyze(Zpl);
        var (centered, _) = ZplNormalizer.Apply(Zpl, [
            new() { Id = Find(fields, "text", "PO12345").Id, Variable = "PO", Center = true },
            new() { Id = Find(fields, "barcode", "PO12345").Id, Variable = "PO", Center = true }
        ]);
        // Đọc lại ZPL đã căn giữa (như mở modal Sửa sau khi lưu) rồi bỏ tick
        var again = ZplNormalizer.Analyze(centered);
        var text = again.Single(f => f.Kind == "text" && f.Variable == "PO");
        var barcode = again.Single(f => f.Kind == "barcode" && f.Variable == "PO");
        Assert.True(text.Centered);
        Assert.True(barcode.Centered);
        var (zpl, warnings) = ZplNormalizer.Apply(centered, [new() { Id = text.Id, Center = false }, new() { Id = barcode.Id, Center = false }]);
        Assert.Empty(warnings);
        // chữ: trả về x cũ, bỏ ^FB + đuôi + comment (như trước khi căn); barcode: bỏ ^FXFIT, in đúng ^FT / ^BY gốc
        Assert.Contains("^CI27\r\n^FT1010,2022^A0N,92,96^FH\\^CI28^FD{PO}^FS^CI27", zpl);
        Assert.DoesNotContain("FXX", zpl);
        Assert.Contains("^CI27\r\n^BY14,3,339^FT474,2443^BCN,,N,N\r\n^FH\\^FD{PO}^FS", zpl);
        Assert.DoesNotContain("FXFIT", zpl);
        // chữ ZebraDesigner căn sẵn (^FB...,C, không có x cũ): căn trái trong ô
        var qty = Find(ZplNormalizer.Analyze(Zpl), "text", "{QTY}");
        Assert.Contains("^FB1292,1,24,L", ZplNormalizer.Apply(Zpl, [new() { Id = qty.Id, Center = false }]).Zpl);
    }

    [Fact]
    public void Apply_edits_fixed_text()
    {
        var fields = ZplNormalizer.Analyze(Zpl);
        var label = Find(fields, "text", "Toast PO Number:");
        var model = Find(fields, "text", "Model: {MODEL}");
        var (zpl, warnings) = ZplNormalizer.Apply(Zpl, [
            new() { Id = label.Id, Text = "PO ^Số~" },
            new() { Id = model.Id, Text = "Mẫu: {MODEL}" }
        ]);
        Assert.Empty(warnings);
        // ^CI28 + ^FH\: chữ có dấu ghi thẳng, ^ ~ ghi dạng mã thoát
        Assert.Contains(@"^FH\^CI28^FDPO \5ESố\7E^FS^CI27", zpl);
        Assert.Contains("^FDMẫu: {MODEL}^FS", zpl);
        // đọc lại ra đúng chữ đã sửa
        Assert.Contains(ZplNormalizer.Analyze(zpl), f => f.Sample == "PO ^Số~");

        // ô có biến: Text bỏ qua (Nội dung là giá trị thử); chữ không đổi: không sửa; chữ trống: báo
        var qty = Find(fields, "text", "{QTY}");
        Assert.Equal(Zpl, ZplNormalizer.Apply(Zpl, [new() { Id = qty.Id, Text = "10", Center = true }]).Zpl);
        Assert.Equal(Zpl, ZplNormalizer.Apply(Zpl, [new() { Id = label.Id, Text = "Toast PO Number:" }]).Zpl);
        var blank = ZplNormalizer.Apply(Zpl, [new() { Id = label.Id, Text = " " }]);
        Assert.Equal(Zpl, blank.Zpl);
        Assert.Single(blank.Warnings);
    }

    [Fact]
    public void Apply_without_changes_keeps_zpl_and_rejects_bad_names()
    {
        var fields = ZplNormalizer.Analyze(Zpl);
        Assert.Equal(Zpl, ZplNormalizer.Apply(Zpl, []).Zpl);
        var (zpl, warnings) = ZplNormalizer.Apply(Zpl, [new() { Id = Find(fields, "text", "PO12345").Id, Variable = "1PO" }]);
        Assert.Equal(Zpl, zpl);
        Assert.Single(warnings);
    }

    [Fact]
    public void Normalized_label_prints_centered_values()
    {
        var fields = ZplNormalizer.Analyze(Zpl);
        var (zpl, _) = ZplNormalizer.Apply(Zpl, [new() { Id = Find(fields, "barcode", "PO12345").Id, Variable = "PO", Center = true }]);
        string filled = ZplVariables.Apply(zpl, [new() { Key = "PO", Value = "125" }]);
        // ">:125" = 3 ký tự B -> 68 module * 14 = 952; ô 108..2253 -> x = 108 + (2145 - 952) / 2 = 704
        Assert.Contains("^FT704,2443", filled);
    }

    // ITF / UPC-A (tem case ZebraDesigner): tick căn giữa được, thêm ^FXFIT, dữ liệu giữ nguyên; giá trị cố định cũng căn
    [Fact]
    public void Itf_and_upc_can_be_centered()
    {
        const string caseZpl = "^XA^PW1181^LL1181\r\n" +
            "^BY6,2,300^FT241,569^B2N,,N,N\r\n^FH\\^FD10012345678902^FS\r\n" +
            "^BY5,2,144^FT193,997^BUN,,Y,N,Y\r\n^FH\\^FD{UNIT_UPC}^FS\r\n" +
            "^BY5,2,144^FT193,997^BER,,Y,N\r\n^FH\\^FD012345678901^FS\r\n" +
            "^XZ";
        var fields = ZplNormalizer.Analyze(caseZpl);
        var itf = Find(fields, "barcode", "10012345678902");
        var upc = Find(fields, "barcode", "{UNIT_UPC}");
        var ean = Find(fields, "barcode", "012345678901");
        Assert.Equal(("ITF", true), (itf.Symbology, itf.CanCenter));
        Assert.Equal(("UPC-A", true), (upc.Symbology, upc.CanCenter));
        Assert.False(ean.CanCenter);

        var (zpl, warnings) = ZplNormalizer.Apply(caseZpl, [new() { Id = itf.Id, Center = true }, new() { Id = upc.Id, Variable = "UNIT_UPC", Center = true }]);
        Assert.Empty(warnings);
        Assert.Contains("^FXFIT^BY6,2,300^FT241,569^B2N,,N,N\r\n^FH\\^FD10012345678902^FS", zpl);
        string filled = ZplVariables.Apply(zpl, [new() { Key = "UNIT_UPC", Value = "01234567890" }]);
        Assert.Contains("^FT272,569", filled); // ITF 636 điểm giữa tem 1181
        Assert.Contains("^BY5,2,144^FT353,997^BUN", filled); // UPC-A 475 điểm
    }

    [Fact]
    public async Task Api_analyze_and_apply()
    {
        var (client, token) = await factory.LoginAsync();
        var analyzed = await ToastFactory.PostAsync(client, token, "/admin/label-template/api/normalize/analyze", new { zplData = Zpl });
        Assert.True(analyzed.GetProperty("success").GetBoolean(), analyzed.ToString());
        var po = analyzed.GetProperty("fields").EnumerateArray()
            .First(f => f.GetProperty("kind").GetString() == "barcode" && f.GetProperty("sample").GetString() == "PO12345");
        Assert.NotEmpty(analyzed.GetProperty("variables").EnumerateArray());

        var applied = await ToastFactory.PostAsync(client, token, "/admin/label-template/api/normalize/apply",
            new { zplData = Zpl, changes = new[] { new { id = po.GetProperty("id").GetInt32(), variable = "PO", center = true } } });
        Assert.True(applied.GetProperty("success").GetBoolean(), applied.ToString());
        Assert.Contains("^FXFIT^BY14", applied.GetProperty("zplData").GetString());

        var empty = await ToastFactory.PostAsync(client, token, "/admin/label-template/api/normalize/analyze", new { zplData = "^XA^XZ" });
        Assert.False(empty.GetProperty("success").GetBoolean());
    }
}
