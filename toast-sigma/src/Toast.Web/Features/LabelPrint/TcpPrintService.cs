using System.Diagnostics;
using System.Net.Sockets;
using System.Text;

namespace Toast.Web.Features.LabelPrint;

// Gửi ZPL tới máy in qua TCP (cổng raw 9100) có timeout và trả lỗi thật.
// Lưu ý: gửi thành công = máy in đã nhận dữ liệu, chưa chắc tem đã in ra (hết giấy, mở nắp...).
public static class TcpPrintService
{
    const int ConnectTimeoutMs = 5000;
    const int WriteTimeoutMs = 10000;

    public class SendResult
    {
        public bool Ok { get; set; }
        public string? Error { get; set; }
        public int Bytes { get; set; }
        public long ElapsedMs { get; set; }
    }

    // copies bản: gửi lặp ZPL trên cùng 1 kết nối
    public static Task<SendResult> SendAsync(string ip, int port, string zpl, int copies) =>
        SendCoreAsync(ip, port, Encoding.UTF8.GetBytes(zpl), copies, WriteTimeoutMs);

    // Gửi nguyên byte (font nhị phân ~DY, không qua UTF-8), 1 kết nối tới khi gửi xong
    public static Task<SendResult> SendBytesAsync(string ip, int port, byte[] data, int writeTimeoutMs) =>
        SendCoreAsync(ip, port, data, 1, writeTimeoutMs);

    static async Task<SendResult> SendCoreAsync(string ip, int port, byte[] data, int copies, int writeTimeoutMs)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            using var client = new TcpClient();
            string? connectError = await ConnectAsync(client, ip, port);
            if (connectError != null) return new SendResult { Error = connectError, ElapsedMs = sw.ElapsedMilliseconds };

            using var stream = client.GetStream();
            using var cts = new CancellationTokenSource(writeTimeoutMs * copies);
            for (int i = 0; i < copies; i++)
            {
                await stream.WriteAsync(data, cts.Token);
            }
            await stream.FlushAsync(cts.Token);
            return new SendResult { Ok = true, Bytes = data.Length * copies, ElapsedMs = sw.ElapsedMilliseconds };
        }
        catch (OperationCanceledException)
        {
            return new SendResult { Error = $"Gửi dữ liệu tới {ip}:{port} quá {writeTimeoutMs * copies / 1000} giây.", ElapsedMs = sw.ElapsedMilliseconds };
        }
        catch (Exception ex)
        {
            return new SendResult { Error = $"Lỗi khi gửi dữ liệu tới {ip}:{port}: {ex.Message}", ElapsedMs = sw.ElapsedMilliseconds };
        }
    }

    public class QueryResult
    {
        public bool Ok { get; set; }
        public string? Error { get; set; }
        public string Reply { get; set; } = "";
    }

    // Gửi lệnh hỏi (VD ^HW) rồi đọc trả lời tới ký tự ETX (0x03) thứ etxCount (~HS trả 3 chuỗi = 3 ETX) hoặc hết giờ
    public static async Task<QueryResult> QueryAsync(string ip, int port, string command, int timeoutMs, int etxCount = 1)
    {
        try
        {
            using var client = new TcpClient();
            string? connectError = await ConnectAsync(client, ip, port);
            if (connectError != null) return new QueryResult { Error = connectError };

            using var stream = client.GetStream();
            using var cts = new CancellationTokenSource(timeoutMs);
            await stream.WriteAsync(Encoding.ASCII.GetBytes(command), cts.Token);
            var reply = new StringBuilder();
            var buffer = new byte[4096];
            int etx = 0;
            try
            {
                while (true)
                {
                    int n = await stream.ReadAsync(buffer, cts.Token);
                    if (n == 0) break;
                    reply.Append(Encoding.ASCII.GetString(buffer, 0, n));
                    for (int i = 0; i < n; i++) if (buffer[i] == 0x03) etx++;
                    if (etx >= etxCount) break;
                }
            }
            catch (OperationCanceledException) { }
            if (reply.Length == 0) return new QueryResult { Error = $"Máy in {ip}:{port} không trả lời sau {timeoutMs / 1000} giây." };
            return new QueryResult { Ok = true, Reply = reply.ToString() };
        }
        catch (Exception ex)
        {
            return new QueryResult { Error = $"Lỗi khi hỏi máy in {ip}:{port}: {ex.Message}" };
        }
    }

    // Chỉ mở rồi đóng kết nối để kiểm tra máy in có phản hồi không (không in gì)
    public static async Task<SendResult> TestAsync(string ip, int port)
    {
        var sw = Stopwatch.StartNew();
        using var client = new TcpClient();
        string? error = await ConnectAsync(client, ip, port);
        return new SendResult { Ok = error == null, Error = error, ElapsedMs = sw.ElapsedMilliseconds };
    }

    static async Task<string?> ConnectAsync(TcpClient client, string ip, int port)
    {
        using var cts = new CancellationTokenSource(ConnectTimeoutMs);
        try
        {
            await client.ConnectAsync(ip, port, cts.Token);
            return null;
        }
        catch (OperationCanceledException)
        {
            return $"Không kết nối được máy in: {ip}:{port} không phản hồi sau {ConnectTimeoutMs / 1000} giây. Kiểm tra máy in đã bật, cắm mạng và đúng IP/Port.";
        }
        catch (SocketException ex)
        {
            return $"Không kết nối được máy in {ip}:{port}: {ex.Message}";
        }
    }
}
