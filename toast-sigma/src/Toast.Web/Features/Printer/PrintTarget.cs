namespace Toast.Web.Features.Printer;

/// <summary>
/// Cấu hình máy in gửi lên từ trình duyệt (modal "Cấu hình máy in" dùng chung, lưu localStorage toast.print.config):
/// Mode server = server gửi ZPL tới IP; http = trình duyệt POST thẳng http://IP/pstprnt (web server của máy in Zebra, không cần agent);
/// node = trình duyệt gửi qua agent localhost:8021 tới IP; usb = agent in ra máy USB.
/// Source list = máy trong Toast_Printer (PrinterId); manual = IP / Port nhập tay.
/// </summary>
public class PrintTarget
{
    public const string ModeServer = "server", ModeHttp = "http", ModeNode = "node", ModeUsb = "usb";

    public string? Mode { get; set; } = ModeServer;
    public string? Source { get; set; } = "list";
    public string? PrinterId { get; set; }
    public string? Ip { get; set; }
    public int? Port { get; set; }
    public string? UsbName { get; set; }
    // DPI máy in nhập tay / USB (300 / 600, trống = 300). Máy trong danh sách lấy DPI ở Toast_Printer
    public int? Dpi { get; set; }
}

/// <summary>Máy in đã tra xong. PrinterId chỉ có khi chọn máy trong danh sách. Dpi: mẫu tem khác DPI thì đổi ZPL lúc in (ZplDpi).</summary>
public sealed record ResolvedPrintTarget(string Mode, int? PrinterId, string Name, string? Ip, int Port, string? UsbName, int Dpi = 300)
{
    // Trình duyệt gửi tem (agent hoặc HTTP thẳng tới máy in), server chỉ điền biến
    public bool ViaAgent => Mode != PrintTarget.ModeServer;

    static readonly Dictionary<string, string> ModeLabels = new()
    {
        [PrintTarget.ModeServer] = "Server TCP", [PrintTarget.ModeHttp] = "HTTP trực tiếp", [PrintTarget.ModeNode] = "TCP qua Node",
        [PrintTarget.ModeUsb] = "USB qua Node"
    };

    // Ghi vào Toast_Package / Toast_SessionConfirm để biết tem in ra đâu, VD "Server TCP · Máy line 2 · 10.10.99.52:9100"
    public string Describe() => Mode switch
    {
        PrintTarget.ModeUsb => $"{ModeLabels[Mode]} · {Name}",
        PrintTarget.ModeHttp => $"{ModeLabels[Mode]} · {Name} · {Ip}",
        _ => $"{ModeLabels[Mode]} · {Name} · {Ip}:{Port}"
    };
}

/// <summary>Việc in trình duyệt phải gửi (chế độ node / usb / http): Path = /print, /print-usb (agent) hoặc /pstprnt (thẳng tới máy in).</summary>
public sealed record AgentPrintJob(string Path, string Zpl, string? PrinterIp, int? PrinterPort, string? PrinterName);
