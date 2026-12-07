using Toast.Web.Data;
namespace Toast.Web.Features.Station;

/// <summary>
/// Chạy nền trong app: mỗi phút tự chốt các phiên Open đã tới giờ chốt ca (Session.CloseAt, gán lúc mở phiên theo Toast:Shifts), kết thúc
/// lần lượt từng phiên và nhập KQSX lên Viindoo theo Toast:PushProduction (Auto = nhập ngay; Manual = Chờ đẩy; Off = Chưa nhập), như kết
/// thúc tay. Server tắt đúng giờ chốt: bật lại thì lần kiểm tra đầu chốt bù. Phiên không có CloseAt không tự chốt (admin kết thúc tay).
/// Trên IIS: app pool phải chạy liên tục (Start Mode AlwaysRunning, Idle Time-out 0, site Preload Enabled), không thì app bị tắt
/// khi không ai truy cập và tác vụ này dừng theo.
/// Mỗi phiên tự chốt / lỗi ghi 1 dòng vào file log trạm (màn Log trạm, Máy = server, sự kiện session.autoEnd) vì IIS không giữ console.
/// </summary>
public sealed class SessionAutoEndService(
    IServiceScopeFactory scopes,
    ClientLogService fileLog,
    ILogger<SessionAutoEndService> logger) : BackgroundService
{
    static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        try
        {
            // Lần đầu sau 1 phút (để app khởi động xong), sau đó mỗi phút
            while (await timer.WaitForNextTickAsync(stoppingToken))
                await RunOnceAsync();
        }
        catch (OperationCanceledException) { }
    }

    // 1 lần kiểm tra (now = giờ hiện tại; test truyền giờ khác)
    public async Task RunOnceAsync(DateTime? now = null)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var sessions = scope.ServiceProvider.GetRequiredService<SessionService>();
            var ended = await sessions.EndDueAsync(now ?? ToastClock.Now, (s, ex) =>
            {
                logger.LogError(ex, "Tự chốt phiên #{Id} ({Wo}) lỗi", s.Id, s.WoName);
                fileLog.WriteServer("error", "session.autoEnd", s.WoName,
                    $"Tự chốt phiên #{s.Id} lỗi (ca {s.Shift}, chốt {s.CloseAt:HH:mm dd/MM}), phút sau thử lại: {ex.GetBaseException().Message}",
                    new { sessionId = s.Id, s.Shift, s.CloseAt }, ex: ex);
            });
            foreach (var s in ended)
            {
                logger.LogInformation("Tự chốt phiên #{Id} ({Wo}), {EndedBy}. KQSX: {Status} {Message}",
                    s.Id, s.WoName, s.EndedBy, s.PushStatus, s.PushMessage);
                // KQSX lỗi / lệch thì mức cảnh báo (phiên vẫn đã kết thúc, admin đẩy lại ở màn Phiên làm việc)
                bool pushBad = s.PushStatus is PushStatus.Error or PushStatus.Mismatch;
                fileLog.WriteServer(pushBad ? "warn" : "info", "session.autoEnd", s.WoName,
                    $"Tự chốt phiên #{s.Id} · {s.EndedBy} · KQSX: {s.PushStatus}{(string.IsNullOrEmpty(s.PushMessage) ? "" : " " + s.PushMessage)}",
                    new { sessionId = s.Id, s.Shift, s.CloseAt, s.EndedAt, s.PushStatus, s.PushQty, s.PushMessage });
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Kiểm tra phiên tới giờ chốt ca lỗi");
            fileLog.WriteServer("error", "session.autoEnd", null, "Kiểm tra phiên tới giờ chốt ca lỗi: " + ex.GetBaseException().Message, ex: ex);
        }
    }
}
