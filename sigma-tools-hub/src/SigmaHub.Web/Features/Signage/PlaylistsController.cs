using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using SigmaHub.Web.Data;
using SigmaHub.Web.Features.Account;
using SigmaHub.Web.Shared;

namespace SigmaHub.Web.Features.Signage;

/// <summary>Playlists (/admin/playlists, REQ-002 AC-8..13). A save replaces the settings and the whole item list at once.</summary>
[Authorize]
[Route("admin/playlists")]
[PingScreens]
public sealed partial class PlaylistsController(HubDbContext db, IStringLocalizer<SharedResource> l) : Controller
{
    public const int MaxName = 100;
    public const int MaxItems = 500;
    public const int MaxSeconds = 24 * 3600;
    const string NotFoundKey = "Playlists.Err.NotFound";

    [HttpGet("")]
    public IActionResult Index() => View("/Features/Signage/Playlists.cshtml");

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Edit(int id)
    {
        if (!await db.Playlists.AnyAsync(p => p.Id == id))
            return Redirect(Url.Content("~/admin/playlists"));
        ViewData["PlaylistId"] = id;
        return View("/Features/Signage/PlaylistEdit.cshtml");
    }

    [HttpGet("api")]
    public async Task<IActionResult> GetAll()
    {
        var playlists = await db.Playlists.AsNoTracking().Include(p => p.Items).ThenInclude(i => i.Media)
            .OrderBy(p => p.Name).ToListAsync();
        var screens = (await db.Screens.AsNoTracking().Where(s => s.PlaylistId != null)
                .Select(s => new { s.PlaylistId, s.Name }).ToListAsync())
            .ToLookup(s => s.PlaylistId!.Value, s => s.Name);
        return Json(new
        {
            success = true,
            data = playlists.Select(p =>
            {
                var (thumb, count, seconds) = PlayerContent.Summary(p);
                return new
                {
                    p.Id,
                    p.Name,
                    count,
                    seconds,
                    thumb,
                    screens = screens[p.Id].Order().ToList(),
                    p.UpdatedAt,
                };
            }),
        });
    }

    [HttpGet("api/{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var p = await db.Playlists.AsNoTracking().Include(x => x.Items).ThenInclude(i => i.Media).FirstOrDefaultAsync(x => x.Id == id);
        if (p == null)
            return Json(new { success = false, error = l[NotFoundKey].Value });
        var screens = await db.Screens.AsNoTracking().Where(s => s.PlaylistId == id).Select(s => s.Name).OrderBy(n => n).ToListAsync();
        return Json(new
        {
            success = true,
            data = new
            {
                p.Id,
                p.Name,
                p.ImageSeconds,
                p.Transition,
                p.Background,
                screens,
                items = p.Items.OrderBy(i => i.SortOrder).ThenBy(i => i.Id).Select(i => new
                {
                    i.MediaId,
                    i.DurationSec,
                    i.Fit,
                    i.Muted,
                    name = i.Media!.Name,
                    kind = i.Media.Kind,
                    thumb = PlayerContent.ThumbUrl(i.Media),
                    src = PlayerContent.MediaUrl(i.Media.StoredFile),
                    mediaSeconds = i.Media.DurationSec,
                    pages = i.Media.Pages,
                }),
            },
        });
    }

    public sealed class CreateRequest
    {
        public string? Name { get; set; }
        /// <summary>Optional: the new playlist starts with these files in this order ("Make a slide show", AC-12).</summary>
        public List<int>? MediaIds { get; set; }
    }

    [HttpPost("api"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([FromBody] CreateRequest? req)
    {
        string name = (req?.Name ?? "").Trim();
        if (name.Length == 0 || name.Length > MaxName)
            return Json(new { success = false, error = l["Playlists.Err.Name", MaxName].Value });
        var ids = (req?.MediaIds ?? []).Take(MaxItems).ToList();
        var known = (await db.Media.Where(m => ids.Contains(m.Id)).Select(m => m.Id).ToListAsync()).ToHashSet();

        var p = New(name);
        int order = 0;
        foreach (int mediaId in ids.Where(known.Contains))
            p.Items.Add(new PlaylistItem { MediaId = mediaId, SortOrder = order++ });
        db.Playlists.Add(p);
        await db.SaveChangesAsync();
        return Json(new { success = true, id = p.Id, message = l["Playlists.Msg.Created"].Value });
    }

    public sealed class SaveRequest
    {
        public string? Name { get; set; }
        public int? ImageSeconds { get; set; }
        public string? Transition { get; set; }
        public string? Background { get; set; }
        public List<ItemRequest>? Items { get; set; }
    }

    public sealed class ItemRequest
    {
        public int MediaId { get; set; }
        public int? DurationSec { get; set; }
        public string? Fit { get; set; }
        public bool? Muted { get; set; }
    }

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex HexColor();

    [HttpPost("api/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(int id, [FromBody] SaveRequest? req)
    {
        if (!ModelState.IsValid || req == null)
            return Json(new { success = false, error = l["Common.Err.BadBody"].Value });
        var p = await db.Playlists.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id);
        if (p == null)
            return Json(new { success = false, error = l[NotFoundKey].Value });

        string name = (req.Name ?? "").Trim();
        if (name.Length == 0 || name.Length > MaxName)
            return Json(new { success = false, error = l["Playlists.Err.Name", MaxName].Value });
        if (req.ImageSeconds is not (>= 1 and <= MaxSeconds))
            return Json(new { success = false, error = l["Playlists.Err.Seconds", MaxSeconds].Value });
        var items = req.Items ?? [];
        if (items.Count > MaxItems)
            return Json(new { success = false, error = l["Playlists.Err.TooMany", MaxItems].Value });
        if (items.Any(i => i.DurationSec is not null and not (>= 1 and <= MaxSeconds)))
            return Json(new { success = false, error = l["Playlists.Err.Seconds", MaxSeconds].Value });
        var ids = items.Select(i => i.MediaId).Distinct().ToList();
        if (await db.Media.CountAsync(m => ids.Contains(m.Id)) != ids.Count)
            return Json(new { success = false, error = l["Playlists.Err.MediaGone"].Value });

        p.Name = name;
        p.ImageSeconds = req.ImageSeconds.Value;
        p.Transition = SignageValues.Transitions.Contains(req.Transition) ? req.Transition! : "fade";
        p.Background = req.Background is { } bg && HexColor().IsMatch(bg) ? bg.ToLowerInvariant() : "#000000";
        db.PlaylistItems.RemoveRange(p.Items);
        int order = 0;
        foreach (var i in items)
        {
            db.PlaylistItems.Add(new PlaylistItem
            {
                PlaylistId = p.Id,
                MediaId = i.MediaId,
                SortOrder = order++,
                DurationSec = i.DurationSec,
                Fit = SignageValues.Fits.Contains(i.Fit) ? i.Fit! : "contain",
                Muted = i.Muted ?? true,
            });
        }
        Touch(p);
        await db.SaveChangesAsync();
        return Json(new { success = true, message = l["Playlists.Msg.Saved"].Value });
    }

    [HttpPost("api/{id:int}/duplicate"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Duplicate(int id)
    {
        var src = await db.Playlists.AsNoTracking().Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id);
        if (src == null)
            return Json(new { success = false, error = l[NotFoundKey].Value });
        string suffix = " " + l["Js.Tools.CopySuffix"].Value;
        var p = New(src.Name.Length + suffix.Length > MaxName ? src.Name[..(MaxName - suffix.Length)] + suffix : src.Name + suffix);
        p.ImageSeconds = src.ImageSeconds;
        p.Transition = src.Transition;
        p.Background = src.Background;
        foreach (var i in src.Items.OrderBy(i => i.SortOrder).ThenBy(i => i.Id))
            p.Items.Add(new PlaylistItem { MediaId = i.MediaId, SortOrder = i.SortOrder, DurationSec = i.DurationSec, Fit = i.Fit, Muted = i.Muted });
        db.Playlists.Add(p);
        await db.SaveChangesAsync();
        return Json(new { success = true, id = p.Id, message = l["Playlists.Msg.Created"].Value });
    }

    /// <summary>Refused while a screen plays it (AC-8): the admin moves the screens first.</summary>
    [HttpPost("api/{id:int}/delete"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var p = await db.Playlists.FirstOrDefaultAsync(x => x.Id == id);
        if (p == null)
            return Json(new { success = false, error = l[NotFoundKey].Value });
        var screens = await db.Screens.Where(s => s.PlaylistId == id).Select(s => s.Name).ToListAsync();
        if (screens.Count > 0)
            return Json(new { success = false, error = l["Playlists.Err.InUse", string.Join(", ", screens)].Value });
        db.Playlists.Remove(p);
        await db.SaveChangesAsync();
        return Json(new { success = true, message = l["Playlists.Msg.Deleted"].Value });
    }

    Playlist New(string name)
    {
        var p = new Playlist { Name = name, CreatedAt = HubClock.Now };
        Touch(p);
        return p;
    }

    void Touch(Playlist p)
    {
        p.Version++;
        p.UpdatedAt = HubClock.Now;
        p.UpdatedBy = User.FindFirstValue(AdminAuth.CodeClaim);
    }

    public static int TotalSeconds(Playlist p) => (int)p.Items.Sum(i => i.Media?.Kind switch
    {
        SignageMedia.Video => (double?)i.DurationSec ?? i.Media.DurationSec ?? 0,
        SignageMedia.Pdf => (double)(i.DurationSec ?? p.ImageSeconds) * i.Media.Pages,
        _ => i.DurationSec ?? p.ImageSeconds,
    });
}
