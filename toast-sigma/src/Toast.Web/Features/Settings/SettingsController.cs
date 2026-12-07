using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Toast.Web.Features.Station;

namespace Toast.Web.Features.Settings;

// Màn Cài đặt (/admin/settings): sửa các mục cấu hình của trang web trong appsettings.json (SettingsService)
[Authorize]
[Route("admin/settings")]
public sealed class SettingsController(SettingsService settings, ILogger<SettingsController> logger) : Controller
{
    [HttpGet("")]
    public IActionResult Index() => View();

    [HttpGet("api")]
    public IActionResult Get() =>
        Json(new { success = true, data = settings.Read(), overrides = settings.Overrides(), file = settings.FilePath });

    // Kiểm tra cấu hình ca lúc đang sửa (lỗi / cảnh báo / giải thích từng ca), không ghi gì. Lưu cũng kiểm tra lại bằng đúng quy tắc này
    [HttpPost("api/shifts"), ValidateAntiForgeryToken]
    public IActionResult CheckShifts([FromBody] List<ShiftOptions>? shifts) => Json(new { success = true, check = ShiftRules.Check(shifts) });

    [HttpPost("api"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Save([FromBody] SettingsData req)
    {
        string? user = User.Identity?.Name;
        try
        {
            var (error, changed) = await settings.SaveAsync(req, user);
            if (error != null) return Json(new { success = false, error });
            if (changed.Count > 0)
                logger.LogInformation("Cài đặt: {User} sửa {Keys} trong {File}", user, string.Join(", ", changed), settings.FilePath);
            return Json(new { success = true, changed, data = settings.Read(), overrides = settings.Overrides() });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "Cài đặt: không ghi được {File}", settings.FilePath);
            return Json(new { success = false, error = $"Không ghi được file {settings.FilePath}: {ex.Message}" });
        }
    }
}
