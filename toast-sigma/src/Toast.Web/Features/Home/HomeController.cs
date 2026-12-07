using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Toast.Web.Data;
using Toast.Web.Features.Station;

namespace Toast.Web.Features.Home;

// Trang chủ khu quản trị: /admin = dashboard sản lượng theo ngày sản xuất / ca (DashboardService)
[Authorize]
[Route("admin")]
public sealed class HomeController(ToastDbContext db, IOptionsMonitor<StationOptions> station) : Controller
{
    [HttpGet("")]
    public IActionResult Index() => View();

    // date = ngày sản xuất yyyy-MM-dd, trống = ngày sản xuất đang chạy (VD 06:00 sáng 28 vẫn là ngày 27 nếu ca đầu bắt đầu 08:00); shift = tên ca, trống = cả ngày
    [HttpGet("api/dashboard")]
    public async Task<IActionResult> Dashboard(string? date, string? shift)
    {
        var shifts = station.CurrentValue.Shifts;
        var now = ToastClock.Now;
        var today = ShiftRules.ProductionDay(shifts, now).From > now ? now.Date.AddDays(-1) : now.Date;
        var day = today;
        if (!string.IsNullOrWhiteSpace(date) &&
            !DateTime.TryParseExact(date.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
            return Json(new { success = false, error = "Ngày không hợp lệ." });

        DashboardService.Result r;
        try
        {
            r = await new DashboardService(db, shifts).LoadAsync(day, shift);
        }
        catch (ArgumentException ex)
        {
            return Json(new { success = false, error = ex.Message });
        }
        return Json(new
        {
            success = true,
            date = r.Date.ToString("yyyy-MM-dd"),
            today = today.ToString("yyyy-MM-dd"),
            from = r.From.ToString("yyyy-MM-ddTHH:mm"),
            to = r.To.ToString("yyyy-MM-ddTHH:mm"),
            shift = r.Shift,
            shifts = r.Shifts.Select(w => new { name = w.Name, from = w.From.ToString("HH:mm"), to = w.To.ToString("HH:mm") }),
            loadedAt = ToastClock.Now.ToString("HH:mm:ss"),
            warnings = r.Warnings,
            rows = r.Rows.Select(x => new
            {
                project = x.Project,
                operation = x.Operation,
                defaultCode = x.DefaultCode,
                productIds = x.ProductIds,
                wos = x.Wos,
                isToast = x.IsToast,
                target = x.Target,
                dashQty = x.DashQty,
                logQty = x.LogQty,
                logCount = x.LogCount,
                printQty = x.PrintQty,
                printBoxes = x.PrintBoxes,
                notPrinted = x.NotPrinted,
                viindooQty = x.ViindooQty,
                pendingSessions = x.PendingSessions,
                pendingPcs = x.PendingPcs
            })
        });
    }
}
