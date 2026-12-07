using System.Numerics;
using Toast.Web.Features.LabelTemplate;

namespace Toast.Tests;

public class ZplDpiTests
{
    // Ảnh nhỏ nhất trong mẫu tem có ảnh người dùng gửi (600 dpi, xuất từ ZebraDesigner): 89 dòng × 12 byte
    const string Z64Sample = ":Z64:eJxllE2K4zAQhUtooU2It1oE6wqzzCK0rhLoC3iZgTB2E+hsmp4rBXIRQV9ASy1MNFWvrMQwSpA/nPpT1VOIeI30XLE+Gtpa623hwFwWHh/yxTJsYOsEdvIuJnCX28auEsPO9Er0WO0RYcrKEl7eSSCH9Ce86pClwDQsTsJvC5/5cUbZBe8Q0hXY5qUmjmEau4ksig1Z8likillA08ZCJomZ1A3uaGEOqFzBvbaC+fQ/28oZD/wBpyc76e2O9sqcpWcPKa1S49Q9GpsUpINbGtg6h9K4y1G4kyOGHHPjWDAJJzyW8da4zi+OMybnKGG+1LhbsVM5gG2dqfmaFZMqQ3nML47aa3BIyoPsa0avtzivW7FF33v0p/FBFGLNVLhvB5mbNZcZ/fQD83XD1JPfM38Sewp31nzJLDrmeDHfxFmFf9/NVWbnJj8cf+o1kcw6pON7vRSetb0Jf0xn1oNNbPNupg2zSf6X8FaEkf0eLNos3h9/hEWHfjfczddOBHDwm3g3f2cZeu+3gevMJxxfV3keXLWpolQ9qlib9MGQPv1Z7RG/6v1CZ/UGifaXKyXjktFMmnFMelcRrt5rXnh93/l/YKbnOuvjH6aT2T4=:849E";

    [Fact]
    public void ZebraDesigner_control_character_header_is_kept()
    {
        // Dòng đầu file ZebraDesigner: ~CD, ~CC, ~CT trả ký tự điều khiển về mặc định, không có kích thước
        const string zpl = "﻿CT~~CD,~CC^~CT~\n^XA~TA000~JSN^LT0^XZ\n^XA^FO10,20^A0N,30,30^FDx^FS^XZ";
        var (up, error) = ZplDpi.Convert(zpl, 300, 600);
        Assert.Null(error);
        Assert.StartsWith("﻿CT~~CD,~CC^~CT~\n", up);
        Assert.Contains("^FO20,40^A0N,60,60", up);
        Assert.Null(ZplDpi.Convert(zpl, 600, 300).error);
    }

    [Fact]
    public void Same_dpi_keeps_zpl()
    {
        const string zpl = "^XA^FO93,151^A0N,45,46^FDx^FS^XZ";
        Assert.Equal((zpl, null), ZplDpi.Convert(zpl, 300, 300));
        Assert.Equal((zpl, null), ZplDpi.Convert(zpl, 600, 600));
    }

    [Fact]
    public void Scales_300_to_600_exactly()
    {
        const string zpl = "~TA000~JSN^LT0^XA^MMT^PW1181^LL1772^LS0\n" +
            "^FPH,1^FT93,151^A0N,45,46^FH\\^CI28^FDToast Part Number:^FS^CI27\n" +
            "^FO54,57^GB1073,0,6^FS\n" +
            "^FT0,1381^A0N,46,48^FB646,1,12,C^FH\\^CI28^FD{QTY}\\5C&^FS^CI27\n" +
            "^BY7,3,170^FT314,1222^BCN,,N,N\n^FH\\^FD>:{PO}^FS\n" +
            "^PQ1,0,1,Y^XZ";
        var (result, error) = ZplDpi.Convert(zpl, 300, 600);
        Assert.Null(error);
        Assert.Equal("~TA0~JSN^LT0^XA^BY4,3,20^CFA,18,10^MMT^PW2362^LL3544^LS0\n" +
            "^FPH,2^FT186,302^A0N,90,92^FH\\^CI28^FDToast Part Number:^FS^CI27\n" +
            "^FO108,114^GB2146,0,12^FS\n" +
            "^FT0,2762^A0N,92,96^FB1292,1,24,C^FH\\^CI28^FD{QTY}\\5C&^FS^CI27\n" +
            "^BY14,3,340^FT628,2444^BCN,,N,N\n^FH\\^FD>:{PO}^FS\n" +
            "^PQ1,0,1,Y^XZ", result);
    }

    [Fact]
    public void Barcode_heights_and_qr_magnification_scale()
    {
        var (result, _) = ZplDpi.Convert("^XA^FO10,10^BQN,2,4^FDQA,1^FS^FO1,1^B3N,N,50,Y,N^FD1^FS^XZ", 300, 600);
        Assert.Contains("^BQN,2,8", result);
        Assert.Contains("^B3N,N,100,Y,N", result);
    }

    [Fact]
    public void Only_300_and_600()
    {
        Assert.Contains("300 hoặc 600", ZplDpi.Convert("^XA^XZ", 203, 600).error);
        Assert.Contains("300 hoặc 600", ZplDpi.Convert("^XA^XZ", 300, 203).error);
    }

    [Fact]
    public void Scales_600_to_300_rounding_up()
    {
        // Số lẻ làm tròn lên: ^BY3 -> 2 (vạch không mảnh hơn), nét 1 điểm giữ 1, ^LS âm làm tròn ra xa 0
        const string zpl = "^XA^PW2362^LL3543^LS-3\n^FT187,301^A0N,91,92^FDx^FS\n^FO107,113^GB2147,1,1^FS\n" +
            "^BY3,3,341^FT629,2445^BCN,,N,N^FD>:{PO}^FS\n^FO1,1^BQN,2,5^FDQA,1^FS^XZ";
        var (result, error) = ZplDpi.Convert(zpl, 600, 300);
        Assert.Null(error);
        Assert.Equal("^XA^BY1,3,5^PW1181^LL1772^LS-2\n^FT94,151^A0N,46,46^FDx^FS\n^FO54,57^GB1074,1,1^FS\n" +
            "^BY2,3,171^FT315,1223^BCN,,N,N^FD>:{PO}^FS\n^FO1,1^BQN,2,3^FDQA,1^FS^XZ", result);
    }

    [Fact]
    public void Up_then_down_returns_original()
    {
        const string zpl = "^XA^FO93,151^A0N,45,46^FDx^FS^FO54,57^GB1073,3,3^FS^BY3,3,170^FT314,1222^BCN,,N,N^FD1^FS^XZ";
        var up = ZplDpi.Convert(zpl, 300, 600).zpl!;
        // Chỉ thêm mặc định ^BY / ^CF sau ^XA của 2 lần đổi
        Assert.Equal("^XA^BY1,3,5^BY2,3,10^CFA,9,5" + zpl[3..], ZplDpi.Convert(up, 600, 300).zpl);
    }

    [Fact]
    public void Unknown_commands_block_conversion()
    {
        var (result, error) = ZplDpi.Convert("^XA^FO10,10^XGR:LOGO.GRF,1,1^FS^FO1,1^IMR:A.PNG^FS^XZ", 300, 600);
        Assert.Null(result);
        Assert.Equal("Mẫu tem có lệnh ZPL chưa đổi DPI được: ^XG, ^IM.", error);
    }

    [Fact]
    public void Z64_crc_matches_zebra_designer()
    {
        // CRC sau dấu : cuối là CRC-16 của chuỗi base64 (ZebraDesigner ghi 849E)
        string b64 = Z64Sample[5..Z64Sample.LastIndexOf(':')];
        Assert.Equal(0x849E, ZplDpi.Crc16(System.Text.Encoding.ASCII.GetBytes(b64)));
        Assert.Equal(1068, ZplDpi.DecodeGraphic(Z64Sample, 1068, 12)!.Length);
    }

    [Fact]
    public void Graphic_pixels_double()
    {
        // Hex 2 dòng × 1 byte: 1000 0000, 1100 0000 -> 4 dòng × 2 byte
        var (result, error) = ZplDpi.Convert("^XA^FO0,0^GFA,2,2,1,80C0^FS^XZ", 300, 600);
        Assert.Null(error);
        var gf = GraphicOf(result!);
        Assert.Equal((8, 2), (gf.total, gf.perRow));
        Assert.Equal(new byte[] { 0xC0, 0, 0xC0, 0, 0xF0, 0, 0xF0, 0 }, gf.bytes);
    }

    [Fact]
    public void Z64_graphic_doubles_and_keeps_black_area()
    {
        var source = ZplDpi.DecodeGraphic(Z64Sample, 1068, 12)!;
        var (result, error) = ZplDpi.Convert($"^XA^FO2210,690^GFA,621,1068,12,{Z64Sample}^FS^XZ", 300, 600);
        Assert.Null(error);
        Assert.Contains("^FO4420,1380^GFA,4272,4272,24,:Z64:", result);
        var gf = GraphicOf(result!);
        Assert.Equal(BlackPixels(source) * 4, BlackPixels(gf.bytes));
        // CRC của ảnh mới phải đúng để máy in nhận
        string data = result![(result.IndexOf(":Z64:") + 5)..result.IndexOf("^FS^XZ")];
        string b64 = data[..data.LastIndexOf(':')];
        Assert.Equal(ZplDpi.Crc16(System.Text.Encoding.ASCII.GetBytes(b64)).ToString("X4"), data[(data.LastIndexOf(':') + 1)..]);
        // Bộ vẽ xem trước đọc được ảnh đã ghi lại
        var preview = ZplPreviewService.Render(result, "4x6", 24);
        Assert.Equal(1, preview.TotalLabels);
        Assert.Empty(preview.SkippedElements);
    }

    [Fact]
    public void Graphic_shrinks_keeping_any_black_dot()
    {
        // 3 dòng × 1 byte: 1000 0000, 0000 0001, 0100 0000 -> 2 dòng × 1 byte (4 điểm): 1001 0000, 1000 0000
        var (result, error) = ZplDpi.Convert("^XA^FO10,10^GFA,3,3,1,800140^FS^XZ", 600, 300);
        Assert.Null(error);
        Assert.Contains("^FO5,5^GFA,2,2,1,", result);
        Assert.Equal(new byte[] { 0x90, 0x80 }, GraphicOf(result!).bytes);
    }

    [Fact]
    public void Z64_graphic_shrinks_and_renders()
    {
        var (result, error) = ZplDpi.Convert($"^XA^FO2210,690^GFA,621,1068,12,{Z64Sample}^FS^XZ", 600, 300);
        Assert.Null(error);
        // 96 × 89 điểm -> 48 × 45 điểm = 6 byte × 45 dòng
        Assert.Contains("^FO1105,345^GFA,270,270,6,:Z64:", result);
        Assert.True(BlackPixels(GraphicOf(result!).bytes) > 0);
        var preview = ZplPreviewService.Render(result, "4x6", 12);
        Assert.Empty(preview.SkippedElements);
    }

    [Fact]
    public void Hex_compression_is_decoded()
    {
        // 2 byte / dòng: "J0" = 3 nibble 0, rồi F -> 000F; "," = hết dòng toàn 0; ":" = lặp dòng trước; "!" = hết dòng toàn 1
        var bytes = ZplDpi.DecodeGraphic("I0F\n,:F!", 8, 2)!;
        Assert.Equal(new byte[] { 0x00, 0x0F, 0, 0, 0, 0, 0xFF, 0xFF }, bytes);
    }

    [Fact]
    public void Standard_check_for_templates()
    {
        Assert.Null(ZplDpi.StandardError(new LabelTemplate { Dpi = 300, ZplData = "^XA^FO1,1^A0N,20,20^FDx^FS^XZ" }));
        Assert.Null(ZplDpi.StandardError(new LabelTemplate { Dpi = 600, ZplData = "^XA^FO1,1^A0N,20,20^FDx^FS^XZ" }));
        Assert.Contains("^XG", ZplDpi.StandardError(new LabelTemplate { Dpi = 600, ZplData = "^XA^XGR:A.GRF^FS^XZ" }));
        Assert.Contains("^XG", ZplDpi.StandardError(new LabelTemplate { Dpi = 300, ZplData = "^XA^XGR:A.GRF^FS^XZ" }));
        Assert.Contains("203 dpi", ZplDpi.StandardError(new LabelTemplate { Dpi = 203, ZplData = "^XA^XZ" }));
    }

    static (int total, int perRow, byte[] bytes) GraphicOf(string zpl)
    {
        int start = zpl.IndexOf("^GFA,") + 5;
        var parts = zpl[start..zpl.IndexOf("^FS", start)].Split(',', 4);
        int total = int.Parse(parts[1]), perRow = int.Parse(parts[2]);
        return (total, perRow, ZplDpi.DecodeGraphic(parts[3], total, perRow)!);
    }

    static int BlackPixels(byte[] bytes) => bytes.Sum(b => BitOperations.PopCount(b));
}
