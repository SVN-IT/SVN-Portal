using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Toast.Tests;

// Máy in giả: ghi lại mọi dữ liệu nhận, trả ~HS theo trạng thái đang đặt
sealed class FakeZebra : IDisposable
{
    readonly TcpListener listener = new(IPAddress.Loopback, 0);
    readonly CancellationTokenSource cts = new();
    public ConcurrentQueue<string> Received { get; } = new();
    public int Port { get; }
    public volatile int Remaining;
    public volatile int Formats;

    const string Stx = "\u0002", Etx = "\u0003";

    // ~HS của Zebra: chuỗi 1 b = hết giấy, c = tạm dừng, eee = format chờ; chuỗi 2 o = mở đầu in, p = hết ribbon, t = tem chờ lấy, u = tem còn lại của lô
    public static string HostStatus(bool paused, int formats, int remaining) =>
        $"{Stx}030,0,{(paused ? 1 : 0)},1181,{formats:000},0,0,0,000,0,0,0{Etx}\r\n" +
        $"{Stx}000,0,0,0,1,2,6,0,{remaining:00000000},1,000{Etx}\r\n" +
        $"{Stx}1234,0{Etx}\r\n";

    public FakeZebra()
    {
        listener.Start();
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        _ = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                TcpClient client;
                try { client = await listener.AcceptTcpClientAsync(cts.Token); } catch { return; }
                _ = Task.Run(async () =>
                {
                    using (client)
                    {
                        var stream = client.GetStream();
                        var buffer = new byte[65536];
                        var all = new StringBuilder();
                        try
                        {
                            int n;
                            while ((n = await stream.ReadAsync(buffer, cts.Token)) > 0)
                            {
                                string chunk = Encoding.UTF8.GetString(buffer, 0, n);
                                all.Append(chunk);
                                if (chunk.Contains("~HS"))
                                    await stream.WriteAsync(Encoding.ASCII.GetBytes(HostStatus(all.ToString().Contains("~PP"), Formats, Remaining)), cts.Token);
                            }
                        }
                        catch { /* đóng */ }
                        Received.Enqueue(all.ToString());
                    }
                });
            }
        });
    }

    public void Dispose() { cts.Cancel(); listener.Stop(); }
}
