using System.Globalization;

namespace Toast.Web.Features.LabelPrint;

/// <summary>
/// Trạng thái máy in Zebra qua TCP (chỉ chế độ Server TCP: server đọc được trả lời). Dùng cho màn POP (02/12/2026, người dùng chốt):
/// xem đã in bao nhiêu tem của lô <c>^PQ n</c>, dừng (<c>~PP</c>), chạy tiếp (<c>~PS</c>), huỷ (<c>~JA</c>: xoá mọi thứ trong bộ đệm máy in).
/// <c>~HS</c> trả 3 chuỗi STX…ETX: chuỗi 1 = aaa,b(hết giấy),c(tạm dừng),dddd,eee(số format đang chờ trong bộ đệm),…;
/// chuỗi 2 = mmm,n,o(mở đầu in),p(hết ribbon),q,r,s,t(tem chờ lấy),uuuuuuuu(số tem còn lại của lô),…
/// </summary>
public static class ZebraStatus
{
    public const string Pause = "~PP", Resume = "~PS", CancelAll = "~JA", HostStatus = "~HS";
    const int TimeoutMs = 4000;

    public sealed record Status(bool PaperOut, bool Paused, int Formats, bool HeadUp, bool RibbonOut, bool LabelWaiting, int Remaining);

    public static Status? Parse(string reply)
    {
        var lines = reply.Split((char)0x03)
            .Select(x => x.Replace("\u0002", "").Trim('\u0002', '\r', '\n', ' '))
            .Where(x => x.Length > 0).ToList();
        if (lines.Count < 2) return null;
        var a = lines[0].Split(',');
        var b = lines[1].Split(',');
        if (a.Length < 5 || b.Length < 9) return null;
        return new Status(Flag(a[1]), Flag(a[2]), Int(a[4]), Flag(b[2]), Flag(b[3]), Flag(b[7]), Int(b[8]));

        static bool Flag(string s) => s.Trim() == "1";
        static int Int(string s) => int.TryParse(s.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int v) ? v : 0;
    }

    public static async Task<(Status? status, string? error)> ReadAsync(string ip, int port)
    {
        var r = await TcpPrintService.QueryAsync(ip, port, HostStatus, TimeoutMs, etxCount: 3);
        if (!r.Ok) return (null, r.Error);
        var status = Parse(r.Reply);
        return status == null ? (null, "Máy in trả trạng thái không đọc được.") : (status, null);
    }

    public static async Task<string?> SendAsync(string ip, int port, string command)
    {
        var r = await TcpPrintService.SendAsync(ip, port, command, 1);
        return r.Ok ? null : r.Error;
    }
}
