using System.Text;
using System.Text.RegularExpressions;
using Toast.Web.Features.LabelPrint;

namespace Toast.Web.Features.Printer;

// Font Toast nạp vào bộ nhớ flash E: của máy in Zebra (27/11/2026, người dùng chốt): mẫu tem gọi ^A@N,h,w,E:ARIAL.TTF.
// File thật là Arimo (giấy phép OFL, cùng độ rộng chữ với Arial, có tiếng Việt), nhúng trong dll (Features/LabelTemplate/Fonts),
// cùng file với xem trước. Chỉ nạp được các font trong danh sách này, không tải file lên, không xoá file trên máy in.
// Chỉ qua Server TCP (server tới được IP:port máy in): cần gửi byte nhị phân và đọc trả lời ^HW.
public static class PrinterFonts
{
    public sealed record Font(string Key, string Resource, string Label)
    {
        // Tên trên máy in và trong ZPL
        public string PrinterFile => "E:" + Key + ".TTF";
    }

    public static readonly IReadOnlyList<Font> All =
    [
        new("ARIAL", "Arimo-Regular.ttf", "Arial"),
        new("ARIALBD", "Arimo-Bold.ttf", "Arial đậm")
    ];

    public static Font? Find(string key) => All.FirstOrDefault(f => f.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> Cache = new();

    public static byte[] Bytes(Font font) => Cache.GetOrAdd(font.Resource, ReadResource);

    static byte[] ReadResource(string resource)
    {
        using var stream = typeof(PrinterFonts).Assembly.GetManifestResourceStream("Toast.Fonts." + resource)
            ?? throw new InvalidOperationException("Thiếu font nhúng " + resource);
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    // ~DYE:<tên>,B,T,<số byte>,,<byte font>: B = dữ liệu nhị phân, T = TrueType; lệnh ~ nên không cần ^XA / ^XZ
    public static byte[] BuildDownload(string key, byte[] font)
    {
        byte[] head = Encoding.ASCII.GetBytes($"~DYE:{key},B,T,{font.Length},,");
        var data = new byte[head.Length + font.Length];
        head.CopyTo(data, 0);
        font.CopyTo(data, head.Length);
        return data;
    }

    // Hỏi danh sách file .TTF trên E: (máy in trả chuỗi trong STX…ETX)
    public const string ListCommand = "^XA^HWE:*.TTF^XZ";

    public sealed record Directory(Dictionary<string, long> Files, long? FreeBytes);

    static readonly Regex FileLine = new(@"\*\s*([A-Z]):\s*(\S+)\s+(\d+)", RegexOptions.IgnoreCase);
    static readonly Regex FreeLine = new(@"-\s*(\d+)\s+bytes\s+free", RegexOptions.IgnoreCase);

    // Dòng "* E:ARIAL.TTF 478712" (khoảng trắng tuỳ firmware), dòng "-1234567 bytes free E:ONBOARD FLASH"
    public static Directory ParseDirectory(string reply)
    {
        var files = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        long? free = null;
        foreach (var raw in reply.Split('\n'))
        {
            string line = raw.Trim('\r', ' ', '\x02', '\x03');
            var m = FileLine.Match(line);
            if (m.Success) { files[m.Groups[1].Value.ToUpperInvariant() + ":" + m.Groups[2].Value.ToUpperInvariant()] = long.Parse(m.Groups[3].Value); continue; }
            var f = FreeLine.Match(line);
            if (f.Success) free = long.Parse(f.Groups[1].Value);
        }
        return new Directory(files, free);
    }

    public sealed record Status(string? Error, Directory? Dir);

    public static async Task<Status> ListAsync(string ip, int port)
    {
        var r = await TcpPrintService.QueryAsync(ip, port, ListCommand, 5000);
        if (!r.Ok) return new Status(r.Error, null);
        if (!r.Reply.Contains("bytes free", StringComparison.OrdinalIgnoreCase) && !FileLine.IsMatch(r.Reply))
            return new Status("Máy in không trả lời lệnh xem danh sách file (^HW). Firmware có thể không hỗ trợ, hoặc cổng này không trả dữ liệu về.", null);
        return new Status(null, ParseDirectory(r.Reply));
    }

    public sealed record InstallResult(bool Ok, string? Error, int Bytes, long ElapsedMs, long? PrinterSize);

    // Máy in đang ghi flash có thể chưa trả lời ^HW ngay: sau khi gửi hỏi lại tới khi thấy file (tối đa ~30 giây)
    public static async Task<InstallResult> InstallAsync(string ip, int port, Font font, TimeSpan? pollDelay = null)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var before = await ListAsync(ip, port);
        if (before.Error != null)
            return new InstallResult(false, "Chưa nạp: không đọc được bộ nhớ máy in, nên không kiểm tra được chỗ trống và kết quả. " + before.Error, 0, sw.ElapsedMilliseconds, null);

        byte[] fontBytes = Bytes(font);
        long have = before.Dir!.Files.TryGetValue(font.PrinterFile, out long old) ? old : 0; // nạp lại: file cũ được ghi đè
        if (before.Dir.FreeBytes is long free && free + have < fontBytes.Length)
            return new InstallResult(false, $"Chưa nạp: máy in còn trống {free / 1024} KB, font cần {fontBytes.Length / 1024} KB.", 0, sw.ElapsedMilliseconds, null);

        byte[] data = BuildDownload(font.Key, fontBytes);
        var sent = await TcpPrintService.SendBytesAsync(ip, port, data, 60000);
        if (!sent.Ok) return new InstallResult(false, sent.Error, 0, sw.ElapsedMilliseconds, null);

        var delay = pollDelay ?? TimeSpan.FromSeconds(2);
        for (int i = 0; i < 15; i++)
        {
            await Task.Delay(delay);
            var after = await ListAsync(ip, port);
            if (after.Dir != null && after.Dir.Files.TryGetValue(font.PrinterFile, out long size))
            {
                bool sameSize = size == fontBytes.Length;
                return new InstallResult(sameSize, sameSize ? null : $"Máy in có {font.PrinterFile} nhưng {size} byte, font gửi {fontBytes.Length} byte. Bấm Nạp lại.",
                    data.Length, sw.ElapsedMilliseconds, size);
            }
        }
        return new InstallResult(false, $"Đã gửi {data.Length / 1024} KB nhưng sau 30 giây chưa thấy {font.PrinterFile} trên máy in. Bấm Kiểm tra lại, chưa có thì Nạp lại.",
            data.Length, sw.ElapsedMilliseconds, null);
    }
}
