using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Toast.Web.Features.LabelTemplate;
using Toast.Web.Features.Printer;

namespace Toast.Tests;

/// <summary>Nạp font Arial (Arimo) vào máy in: lệnh ~DY nhị phân, đọc ^HW, API màn Máy in với máy in giả qua TCP.</summary>
public class PrinterFontTests(ToastFactory factory) : IClassFixture<ToastFactory>
{
    const string Api = "/admin/printer/api";

    [Fact]
    public void Download_command_is_header_plus_raw_font_bytes()
    {
        byte[] font = [0x00, 0x01, 0xFF, 0x03, 0x7E];
        byte[] data = PrinterFonts.BuildDownload("ARIAL", font);
        string head = "~DYE:ARIAL,B,T,5,,";
        Assert.Equal(head, Encoding.ASCII.GetString(data, 0, head.Length));
        Assert.Equal(font, data[head.Length..]);

        // Font nhúng thật đọc được, đúng TrueType
        var regular = PrinterFonts.Bytes(PrinterFonts.Find("arial")!);
        Assert.True(regular.Length > 400_000);
        Assert.Equal(new byte[] { 0, 1, 0, 0 }, regular[..4]);
        Assert.All(PrinterFonts.All, f => Assert.Matches("^[A-Z0-9]{1,8}$", f.Key));
    }

    [Fact]
    public void Directory_reply_is_parsed()
    {
        string reply = "\x02\r\n- DIR E:*.TTF\r\n* E:ARIAL.TTF   478712\r\n*E:TT0003M_.TTF 102400\r\n-6789012 bytes free E:ONBOARD FLASH\r\n\x03";
        var dir = PrinterFonts.ParseDirectory(reply);
        Assert.Equal(478712, dir.Files["E:ARIAL.TTF"]);
        Assert.Equal(102400, dir.Files["e:tt0003m_.ttf"]);
        Assert.Equal(6789012, dir.FreeBytes);
        Assert.Empty(PrinterFonts.ParseDirectory("\x02- DIR E:*.TTF\r\n-100 bytes free E:\r\n\x03").Files);
    }

    [Fact]
    public async Task Install_writes_font_and_confirms_from_printer()
    {
        using var printer = new FakeZebra(freeBytes: 5_000_000);
        var (client, token) = await factory.LoginAsync("/admin/printer");
        var target = new { ip = "127.0.0.1", port = printer.Port }; // không cần thêm máy in vào danh sách

        var before = await ToastFactory.PostAsync(client, token, $"{Api}/fonts", target);
        Assert.True(before.GetProperty("success").GetBoolean(), before.ToString());
        Assert.Equal(5_000_000, before.GetProperty("freeBytes").GetInt64());
        Assert.All(before.GetProperty("fonts").EnumerateArray(), f => Assert.Equal(JsonValueKind.Null, f.GetProperty("printerSize").ValueKind));

        var res = await ToastFactory.PostAsync(client, token, $"{Api}/fonts/ARIALBD/install", target);
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());
        byte[] bold = PrinterFonts.Bytes(PrinterFonts.Find("ARIALBD")!);
        Assert.Equal(bold, printer.Files["E:ARIALBD.TTF"]); // byte nhận được đúng nguyên file

        var after = await ToastFactory.PostAsync(client, token, $"{Api}/fonts", target);
        var row = after.GetProperty("fonts").EnumerateArray().Single(f => f.GetProperty("key").GetString() == "ARIALBD");
        Assert.Equal(bold.Length, row.GetProperty("printerSize").GetInt64());
        Assert.Equal("E:ARIALBD.TTF", row.GetProperty("file").GetString());
    }

    [Fact]
    public async Task Install_is_refused_when_printer_is_full_or_silent()
    {
        var (client, token) = await factory.LoginAsync("/admin/printer");

        using (var full = new FakeZebra(freeBytes: 100_000))
        {
            var target = new { ip = "127.0.0.1", port = full.Port };
            var res = await ToastFactory.PostAsync(client, token, $"{Api}/fonts/ARIAL/install", target);
            Assert.False(res.GetProperty("success").GetBoolean());
            Assert.Contains("còn trống", res.GetProperty("error").GetString());
            Assert.Empty(full.Files);

            var unknown = await ToastFactory.PostAsync(client, token, $"{Api}/fonts/COMIC/install", target);
            Assert.Contains("không có trong danh sách", unknown.GetProperty("error").GetString());
        }

        // Máy không trả lời ^HW: không nạp mù
        using var silent = new FakeZebra(freeBytes: 5_000_000, answer: false);
        var mute = await ToastFactory.PostAsync(client, token, $"{Api}/fonts/ARIAL/install", new { ip = "127.0.0.1", port = silent.Port });
        Assert.False(mute.GetProperty("success").GetBoolean());
        Assert.Contains("Chưa nạp", mute.GetProperty("error").GetString());
        Assert.Empty(silent.Files);

        var badIp = await ToastFactory.PostAsync(client, token, $"{Api}/fonts", new { ip = "192.168.1", port = 9100 });
        Assert.Contains("IP", badIp.GetProperty("error").GetString());
    }

    [Fact]
    public void Preview_draws_printer_fonts_with_the_installed_files()
    {
        // Chỉ đổi lúc vẽ: ^A@…E:ARIAL.TTF → ^Aa, ARIALBD → ^Ab, ^CW gán font thì ^A<c> / ^CF<c> đổi theo; font khác giữ nguyên
        Assert.Equal("^FO1,1^AaN,50,40^FDx^FS", ZplPreviewService.UsePrinterFonts("^FO1,1^A@N,50,40,E:ARIAL.TTF^FDx^FS"));
        Assert.Equal("^AbN,50,50^FDx", ZplPreviewService.UsePrinterFonts("^A@N,50,50,E:ARIALBD.TTF^FDx"));
        Assert.Equal("^XA^AbN,30,30^FDx^CFb,20", ZplPreviewService.UsePrinterFonts("^XA^CWQ,E:ARIALBD.TTF^AQN,30,30^FDx^CFQ,20"));
        Assert.Equal("^A@N,50,50,E:TT0003M_.TTF^FDARIAL", ZplPreviewService.UsePrinterFonts("^A@N,50,50,E:TT0003M_.TTF^FDARIAL"));

        string Draw(string font) => ZplPreviewService.Render($"^XA^PW600^LL150^FO20,40{font}^FDSản xuất 123 Hello^FS^XZ", null, 12).Images.Single();
        string arial = Draw("^A@N,60,60,E:ARIAL.TTF"), bold = Draw("^A@N,60,60,E:ARIALBD.TTF"), other = Draw("^A@N,60,60,E:TT0003M_.TTF");
        Assert.NotEqual(arial, bold);
        Assert.NotEqual(arial, other); // trước đây mọi ^A@ đều vẽ bằng DejaVu Sans Mono

        // Arial hẹp hơn chữ máy đánh: vùng có mực kết thúc sớm hơn
        Assert.True(InkRight(arial) < InkRight(other), $"{InkRight(arial)} >= {InkRight(other)}");
        Assert.Equal(arial, Draw("^CWZ,E:ARIAL.TTF^AZN,60,60"));
    }

    [Theory]
    // Tem POP: {P_NUMBER} căn giữa trong ^FB, có ^FH + đuôi \5C& của ZebraDesigner
    [InlineData("^FT0,121^FPH,{0}^A@N,62,61,E:ARIALBD.TTF^FB1131,1,16,C^FH\\^CI28^FDF8W974btPNK\\5C&^FS^CI27")]
    [InlineData("^FO20,40^FPH,{0}^A@N,60,60,E:ARIAL.TTF^FDSản xuất 123^FS")]
    public void Preview_draws_char_gap_like_the_printer(string field)
    {
        string Draw(string gap) => ZplPreviewService.Render("^XA^PW1181^LL200" + string.Format(field, gap) + "^XZ", null, 12).Images.Single();
        string none = ZplPreviewService.Render("^XA^PW1181^LL200" + string.Format(field, "0").Replace("^FPH,0", "") + "^XZ", null, 12).Images.Single();
        var (l0, r0) = (InkLeft(none), InkRight(none));

        // ^FPH,0 tách từng ký tự vẫn ra đúng như không tách (độ rộng ký tự đo đúng như thư viện vẽ)
        var (l, r) = (InkLeft(Draw("0")), InkRight(Draw("0")));
        Assert.InRange(l - l0, -1, 1);
        Assert.InRange(r - r0, -1, 1);

        // ^FPH,5: mỗi khoảng giữa 2 ký tự thêm 5 điểm; có ^FB C thì nở đều 2 bên
        int n = field.Contains("F8W974btPNK") ? 11 : "Sản xuất 123".Length;
        string wide = Draw("5");
        Assert.InRange(InkRight(wide) - InkLeft(wide) - (r0 - l0), 5 * (n - 1) - 2, 5 * (n - 1) + 2);
        if (field.Contains(",C^")) Assert.InRange(l0 - InkLeft(wide), 5 * (n - 1) / 2 - 2, 5 * (n - 1) / 2 + 2);
        else Assert.InRange(InkLeft(wide) - l0, -1, 1);
        Assert.Empty(ZplPreviewService.Render("^XA" + string.Format(field, "5") + "^XZ", null, 12).UnsupportedCommands);
    }

    static int InkLeft(string png)
    {
        using var bmp = SkiaSharp.SKBitmap.Decode(Convert.FromBase64String(png));
        for (int x = 0; x < bmp.Width; x++)
            for (int y = 0; y < bmp.Height; y++)
            {
                var c = bmp.GetPixel(x, y);
                if (c.Alpha > 128 && c.Red < 128) return x;
            }
        return -1;
    }

    static int InkRight(string png)
    {
        using var bmp = SkiaSharp.SKBitmap.Decode(Convert.FromBase64String(png));
        for (int x = bmp.Width - 1; x >= 0; x--)
            for (int y = 0; y < bmp.Height; y++)
            {
                var c = bmp.GetPixel(x, y);
                if (c.Alpha > 128 && c.Red < 128) return x;
            }
        return -1;
    }

    // Máy in giả: ^HW trả danh sách file E: theo dạng Zebra, ~DY nhận đúng số byte rồi lưu file
    sealed class FakeZebra : IDisposable
    {
        readonly TcpListener listener = new(IPAddress.Loopback, 0);
        readonly CancellationTokenSource cts = new();
        readonly long free;
        readonly bool answer;
        public Dictionary<string, byte[]> Files { get; } = new();
        public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

        public FakeZebra(long freeBytes, bool answer = true)
        {
            free = freeBytes;
            this.answer = answer;
            listener.Start();
            _ = Task.Run(AcceptLoop);
        }

        async Task AcceptLoop()
        {
            while (!cts.IsCancellationRequested)
            {
                TcpClient c;
                try { c = await listener.AcceptTcpClientAsync(cts.Token); } catch { return; }
                _ = Task.Run(() => Handle(c));
            }
        }

        async Task Handle(TcpClient c)
        {
            using var _ = c;
            var s = c.GetStream();
            var buf = new MemoryStream();
            var chunk = new byte[65536];
            while (true)
            {
                int n;
                try { n = await s.ReadAsync(chunk, cts.Token); } catch { return; }
                if (n == 0) break;
                buf.Write(chunk, 0, n);
                string text = Encoding.Latin1.GetString(buf.GetBuffer(), 0, (int)Math.Min(buf.Length, 64));
                if (text.StartsWith("^XA^HW") && Encoding.Latin1.GetString(buf.ToArray()).Contains("^XZ"))
                {
                    if (!answer) continue;
                    var sb = new StringBuilder("\x02\r\n- DIR E:*.TTF\r\n");
                    lock (Files) foreach (var f in Files) sb.Append($"* {f.Key} {f.Value.Length}\r\n");
                    sb.Append($"-{free} bytes free E:ONBOARD FLASH\r\n\x03");
                    await s.WriteAsync(Encoding.ASCII.GetBytes(sb.ToString()));
                    return;
                }
            }
            // ~DYE:<tên>,B,T,<n>,,<n byte>
            byte[] all = buf.ToArray();
            string head = Encoding.Latin1.GetString(all, 0, Math.Min(all.Length, 64));
            var m = System.Text.RegularExpressions.Regex.Match(head, @"^~DYE:(\w+),B,T,(\d+),,");
            if (!m.Success) return;
            int size = int.Parse(m.Groups[2].Value);
            if (all.Length - m.Length != size) return;
            lock (Files) Files["E:" + m.Groups[1].Value + ".TTF"] = all[m.Length..];
        }

        public void Dispose()
        {
            cts.Cancel();
            listener.Stop();
        }
    }
}
