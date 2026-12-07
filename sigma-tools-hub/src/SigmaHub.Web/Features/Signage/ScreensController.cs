using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using SigmaHub.Web.Data;
using SigmaHub.Web.Features.Account;
using SigmaHub.Web.Shared;

namespace SigmaHub.Web.Features.Signage;

/// <summary>Paired TVs (/admin/screens, REQ-002 AC-14..18).</summary>
[Authorize]
[Route("admin/screens")]
[PingScreens]
public sealed class ScreensController(HubDbContext db, ScreenPairing pairing, ScreenResets resets, IStringLocalizer<SharedResource> l) : Controller
{
    public const int MaxName = 100;
    /// <summary>A screen is online when it called in within this window (it calls every 30 seconds).</summary>
    public static readonly TimeSpan OnlineWindow = TimeSpan.FromMinutes(2);
    const string NotFoundKey = "Screens.Err.NotFound";

    [HttpGet("")]
    public IActionResult Index() => View("/Features/Signage/Screens.cshtml");

    [HttpGet("api")]
    public async Task<IActionResult> GetAll()
    {
        var now = HubClock.Now;
        var screens = await db.Screens.AsNoTracking().Include(s => s.Playlist).OrderBy(s => s.Name).ToListAsync();
        var playlists = await db.Playlists.AsNoTracking().OrderBy(p => p.Name).Select(p => new { p.Id, p.Name }).ToListAsync();
        return Json(new
        {
            success = true,
            data = screens.Select(s => new
            {
                s.Id,
                s.Name,
                s.Location,
                s.PlaylistId,
                playlistName = s.Playlist?.Name,
                online = s.LastSeenAt != null && now - s.LastSeenAt.Value <= OnlineWindow,
                s.LastSeenAt,
                s.NowPlaying,
                device = Device(s.UserAgent),
            }),
            playlists,
        });
    }

    public sealed class ScreenRequest
    {
        public string? Code { get; set; }
        public string? Name { get; set; }
        public string? Location { get; set; }
        public int? PlaylistId { get; set; }
    }

    /// <summary>Binds the TV showing <c>code</c> to a new screen (AC-14).</summary>
    [HttpPost("api/pair"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Pair([FromBody] ScreenRequest? req)
    {
        if (req == null)
            return Json(new { success = false, error = l["Common.Err.BadBody"].Value });
        if (await ValidateAsync(req) is string error)
            return Json(new { success = false, error });
        string? hash = pairing.Redeem(req.Code);
        if (hash == null)
            return Json(new { success = false, error = l["Screens.Err.Code"].Value });
        if (await db.Screens.AnyAsync(s => s.TokenHash == hash))
            return Json(new { success = false, error = l["Screens.Err.Code"].Value });

        var screen = new SignageScreen
        {
            Name = req.Name!.Trim(),
            Location = Location(req.Location),
            TokenHash = hash,
            PlaylistId = req.PlaylistId,
            CreatedAt = HubClock.Now,
            CreatedBy = User.FindFirstValue(AdminAuth.CodeClaim) ?? "",
        };
        db.Screens.Add(screen);
        await db.SaveChangesAsync();
        return Json(new { success = true, id = screen.Id, message = l["Screens.Msg.Paired", screen.Name].Value });
    }

    [HttpPost("api/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(int id, [FromBody] ScreenRequest? req)
    {
        var screen = await db.Screens.FirstOrDefaultAsync(s => s.Id == id);
        if (screen == null || req == null)
            return Json(new { success = false, error = l[NotFoundKey].Value });
        if (await ValidateAsync(req) is string error)
            return Json(new { success = false, error });
        screen.Name = req.Name!.Trim();
        screen.Location = Location(req.Location);
        screen.PlaylistId = req.PlaylistId;
        await db.SaveChangesAsync();
        return Json(new { success = true, message = l["Screens.Msg.Saved"].Value });
    }

    /// <summary>
    /// Restarts the player inside the page (AC-17): everything is fetched again and the TV stays full screen.
    /// </summary>
    [HttpPost("api/{id:int}/reload"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Reload(int id)
    {
        var screen = await db.Screens.FirstOrDefaultAsync(s => s.Id == id);
        if (screen == null)
            return Json(new { success = false, error = l[NotFoundKey].Value });
        screen.ReloadAt = HubClock.Now;
        await db.SaveChangesAsync();
        return Json(new { success = true, message = l["Screens.Msg.Reload", screen.Name].Value });
    }

    /// <summary>
    /// Reloads the whole page (AC-17b): also picks up a new look of the player after a deploy. The browser leaves full screen,
    /// so on LG / Hisense someone presses a key on the remote afterwards; a Pi in kiosk mode stays full screen.
    /// </summary>
    [HttpPost("api/{id:int}/reset"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Reset(int id)
    {
        var screen = await db.Screens.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
        if (screen == null)
            return Json(new { success = false, error = l[NotFoundKey].Value });
        resets.Ask(id);
        return Json(new { success = true, message = l["Screens.Msg.Reset", screen.Name].Value });
    }

    /// <summary>Unpairs: the TV goes back to showing a pairing code (AC-18).</summary>
    [HttpPost("api/{id:int}/delete"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var screen = await db.Screens.FirstOrDefaultAsync(s => s.Id == id);
        if (screen == null)
            return Json(new { success = false, error = l[NotFoundKey].Value });
        db.Screens.Remove(screen);
        await db.SaveChangesAsync();
        resets.Forget(id);
        return Json(new { success = true, message = l["Screens.Msg.Deleted"].Value });
    }

    async Task<string?> ValidateAsync(ScreenRequest req)
    {
        string name = (req.Name ?? "").Trim();
        if (name.Length == 0 || name.Length > MaxName)
            return l["Screens.Err.Name", MaxName].Value;
        if ((req.Location ?? "").Trim().Length > MaxName)
            return l["Screens.Err.Location", MaxName].Value;
        if (req.PlaylistId is int pid && !await db.Playlists.AnyAsync(p => p.Id == pid))
            return l["Playlists.Err.NotFound"].Value;
        return null;
    }

    static string? Location(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>A short device label from the user agent, enough to tell a Pi from an LG TV.</summary>
    public static string? Device(string? ua)
    {
        if (string.IsNullOrEmpty(ua))
            return null;
        if (ua.Contains("Web0S", StringComparison.OrdinalIgnoreCase) || ua.Contains("webOS", StringComparison.OrdinalIgnoreCase))
            return "LG webOS";
        if (ua.Contains("VIDAA", StringComparison.OrdinalIgnoreCase) || ua.Contains("Hisense", StringComparison.OrdinalIgnoreCase))
            return "Hisense VIDAA";
        if (ua.Contains("Tizen", StringComparison.OrdinalIgnoreCase))
            return "Samsung Tizen";
        if (ua.Contains("Android", StringComparison.OrdinalIgnoreCase))
            return "Android";
        if (ua.Contains("Linux arm", StringComparison.OrdinalIgnoreCase) || ua.Contains("aarch64", StringComparison.OrdinalIgnoreCase)
            || ua.Contains("Raspbian", StringComparison.OrdinalIgnoreCase))
            return "Raspberry Pi";
        if (ua.Contains("Windows", StringComparison.OrdinalIgnoreCase))
            return "Windows";
        if (ua.Contains("Mac OS", StringComparison.OrdinalIgnoreCase))
            return "Mac";
        if (ua.Contains("Linux", StringComparison.OrdinalIgnoreCase))
            return "Linux";
        return null;
    }
}
