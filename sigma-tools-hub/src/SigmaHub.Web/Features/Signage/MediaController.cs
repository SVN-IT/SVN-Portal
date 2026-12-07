using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using SigmaHub.Web.Data;
using SigmaHub.Web.Features.Account;
using SigmaHub.Web.Shared;

namespace SigmaHub.Web.Features.Signage;

/// <summary>Signage library (/admin/media, REQ-002 AC-1..7). Same JSON shape as the tools API: { success, data | error }.</summary>
[Authorize]
[Route("admin/media")]
[PingScreens]
public sealed class MediaController(HubDbContext db, MediaStore store, IOptionsMonitor<SignageOptions> options,
    IStringLocalizer<SharedResource> l) : Controller
{
    public const int MaxName = 200;
    public const int MaxTags = 300;
    const long MaxThumbBytes = 2 * 1024 * 1024;

    [HttpGet("")]
    public IActionResult Index() => View("/Features/Signage/Media.cshtml");

    [HttpGet("api")]
    public async Task<IActionResult> GetAll()
    {
        var media = await db.Media.AsNoTracking().OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id).ToListAsync();
        var usage = (await db.PlaylistItems.AsNoTracking()
                .Select(i => new { i.MediaId, i.PlaylistId, i.Playlist!.Name })
                .Distinct().ToListAsync())
            .ToLookup(u => u.MediaId, u => u.Name);
        var o = options.CurrentValue;
        return Json(new
        {
            success = true,
            data = media.Select(m => Row(m, usage[m.Id].Order().ToList())),
            usedBytes = media.Sum(m => m.SizeBytes),
            maxTotalBytes = o.MaxTotalBytes,
            maxFileBytes = o.MaxFileBytes,
        });
    }

    /// <summary>
    /// One file per request (the page sends them one by one with a progress bar). The thumbnail, size and length are made by
    /// the admin's browser (REQ-002 business rule 5); for a PDF it also sends one JPEG per page in <c>pages</c>, since TVs
    /// cannot show PDFs. IIS's own limit is raised in web.config; this action checks the real one.
    /// </summary>
    [HttpPost("api"), ValidateAntiForgeryToken, DisableRequestSizeLimit, RequestFormLimits(MultipartBodyLengthLimit = long.MaxValue)]
    public async Task<IActionResult> Upload(UploadForm form, CancellationToken ct)
    {
        var (saved, error) = await SaveUploadAsync(form, replacing: null, ct);
        if (saved == null)
            return Json(new { success = false, error });

        string fallbackName = Path.GetFileNameWithoutExtension(form.File!.FileName);
        var media = new SignageMedia
        {
            Name = Text.Clip(string.IsNullOrWhiteSpace(form.Name) ? fallbackName : form.Name.Trim(), MaxName) ?? "file",
            Tags = JoinTags(form.Tags),
            CreatedAt = HubClock.Now,
            CreatedBy = Code,
        };
        saved.ApplyTo(media);
        db.Media.Add(media);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            store.Delete(saved.StoredFile);
            throw;
        }
        return Json(new { success = true, id = media.Id, message = l["Media.Msg.Uploaded", media.Name].Value });
    }

    /// <summary>
    /// "Replace file": a new version of the same library item (a corrected PDF, a re-cut video). Name, tags and its place in
    /// every playlist stay; the playlists using it move to the new file at the end of their current round (AC-3b).
    /// The new bytes get a new name, so no TV can keep showing a cached copy of the old one.
    /// </summary>
    [HttpPost("api/{id:int}/replace"), ValidateAntiForgeryToken, DisableRequestSizeLimit, RequestFormLimits(MultipartBodyLengthLimit = long.MaxValue)]
    public async Task<IActionResult> Replace(int id, UploadForm form, CancellationToken ct)
    {
        var media = await db.Media.FirstOrDefaultAsync(m => m.Id == id, ct);
        if (media == null)
            return Json(new { success = false, error = l["Media.Err.NotFound"].Value });
        var (saved, error) = await SaveUploadAsync(form, replacing: media, ct);
        if (saved == null)
            return Json(new { success = false, error });

        string old = media.StoredFile;
        saved.ApplyTo(media);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            store.Delete(saved.StoredFile);
            throw;
        }
        await BumpPlaylistsAsync([id]);
        // Not deleted yet: TVs finishing their round still show the old pages. The sweep removes them after an hour.
        store.Retire(old);
        await SweepAsync();
        return Json(new { success = true, message = l["Media.Msg.Replaced", media.Name].Value, data = Row(media, []) });
    }

    public sealed class UploadForm
    {
        public IFormFile? File { get; set; }
        public IFormFile? Thumb { get; set; }
        /// <summary>PDF only: page pictures in page order.</summary>
        public List<IFormFile>? Pages { get; set; }
        public string? Name { get; set; }
        public int? Width { get; set; }
        public int? Height { get; set; }
        public double? Duration { get; set; }
        public string? Tags { get; set; }
    }

    sealed record SavedUpload(string Kind, string StoredFile, string ContentType, long SizeBytes, int? Width, int? Height,
        double? DurationSec, bool HasThumb)
    {
        public void ApplyTo(SignageMedia m)
        {
            m.Kind = Kind;
            m.StoredFile = StoredFile;
            m.ContentType = ContentType;
            m.SizeBytes = SizeBytes;
            m.Width = Width;
            m.Height = Height;
            m.DurationSec = DurationSec;
            m.HasThumb = HasThumb;
        }
    }

    /// <summary>Checks an upload against the limits and writes it to disk; on any failure nothing is left behind.</summary>
    async Task<(SavedUpload? Saved, string? Error)> SaveUploadAsync(UploadForm form, SignageMedia? replacing, CancellationToken ct)
    {
        var o = options.CurrentValue;
        var file = form.File;
        if (file == null || file.Length == 0)
            return (null, l["Media.Err.NoFile"].Value);
        string ext = Path.GetExtension(file.FileName);
        if (!MediaStore.Types.TryGetValue(ext, out var type))
            return (null, l["Media.Err.Type", file.FileName].Value);
        bool pdf = type.Kind == SignageMedia.Pdf;
        var pages = pdf ? form.Pages ?? [] : [];
        if (pdf && (pages.Count == 0 || pages.Count > MediaStore.MaxPages || pages.Any(p => p.Length == 0)))
            return (null, l["Media.Err.Pages", MediaStore.MaxPages].Value);
        if (file.Length > o.MaxFileBytes || pages.Any(p => p.Length > o.MaxFileBytes))
            return (null, l["Media.Err.TooBig", file.FileName, o.MaxFileMb].Value);
        long size = file.Length + pages.Sum(p => p.Length);
        long used = await db.Media.SumAsync(m => m.SizeBytes, ct) - (replacing?.SizeBytes ?? 0);
        if (used + size > o.MaxTotalBytes)
            return (null, l["Media.Err.Full", o.MaxTotalGb].Value);

        string stored = pdf ? MediaStore.NewPdfName(pages.Count) : MediaStore.NewName(ext);
        bool hasThumb = false;
        try
        {
            await using (var s = file.OpenReadStream())
                await store.SaveAsync(stored, s, ct);
            for (int n = 1; n <= pages.Count; n++)
            {
                await using var s = pages[n - 1].OpenReadStream();
                await store.SaveAsync(MediaStore.PageName(stored, n), s, ct);
            }
            if (form.Thumb is { Length: > 0 and <= MaxThumbBytes })
            {
                await using var s = form.Thumb.OpenReadStream();
                await store.SaveAsync(stored + MediaStore.ThumbSuffix, s, ct);
                hasThumb = true;
            }
        }
        catch
        {
            // Cancelled or failed half way (tab closed, disk full): leave nothing behind.
            store.Delete(stored);
            throw;
        }
        return (new SavedUpload(type.Kind, stored, type.ContentType, size,
            form.Width is > 0 and < 100_000 ? form.Width : null,
            form.Height is > 0 and < 100_000 ? form.Height : null,
            type.Kind == SignageMedia.Video && form.Duration is > 0 and < 1_000_000 ? Math.Round(form.Duration.Value, 1) : null,
            hasThumb), null);
    }

    public sealed class MediaUpdate
    {
        public string? Name { get; set; }
        public string? Tags { get; set; }
    }

    [HttpPost("api/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(int id, [FromBody] MediaUpdate? req)
    {
        var media = await db.Media.FirstOrDefaultAsync(m => m.Id == id);
        if (media == null)
            return Json(new { success = false, error = l["Media.Err.NotFound"].Value });
        string name = (req?.Name ?? "").Trim();
        if (name.Length == 0)
            return Json(new { success = false, error = l["Media.Err.NameRequired"].Value });
        media.Name = Text.Clip(name, MaxName)!;
        media.Tags = JoinTags(req?.Tags);
        await db.SaveChangesAsync();
        // The name shows in the player overlay and the screens list: tell the playlists using it.
        await BumpPlaylistsAsync([id]);
        return Json(new { success = true, message = l["Media.Msg.Saved"].Value });
    }

    public sealed class IdsRequest
    {
        public List<int>? Ids { get; set; }
    }

    /// <summary>Deletes files and removes them from every playlist (AC-6). The page lists the affected playlists first.</summary>
    [HttpPost("api/delete"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete([FromBody] IdsRequest? req)
    {
        var ids = (req?.Ids ?? []).Distinct().ToList();
        var media = await db.Media.Where(m => ids.Contains(m.Id)).ToListAsync();
        if (media.Count == 0)
            return Json(new { success = false, error = l["Media.Err.NotFound"].Value });
        await BumpPlaylistsAsync(media.Select(m => m.Id).ToList());
        db.Media.RemoveRange(media);
        await db.SaveChangesAsync();
        foreach (var m in media)
            store.Delete(m.StoredFile);
        // Files a TV still had open could not go just now; clear those (and older leftovers) once they are free.
        await SweepAsync();
        return Json(new { success = true, message = l["Media.Msg.Deleted", media.Count].Value });
    }

    async Task SweepAsync()
    {
        var known = (await db.Media.AsNoTracking().Select(m => m.StoredFile).ToListAsync()).ToHashSet();
        store.SweepOrphans(known, TimeSpan.FromHours(1));
    }

    async Task BumpPlaylistsAsync(List<int> mediaIds)
    {
        var playlists = await db.Playlists.Where(p => p.Items.Any(i => mediaIds.Contains(i.MediaId))).ToListAsync();
        foreach (var p in playlists)
        {
            p.Version++;
            p.UpdatedAt = HubClock.Now;
            p.UpdatedBy = Code;
        }
        await db.SaveChangesAsync();
    }

    /// <summary>A library item as the admin pages read it (library grid, playlist editor's picker).</summary>
    static object Row(SignageMedia m, List<string> playlists) => new
    {
        m.Id,
        m.Name,
        m.Kind,
        m.SizeBytes,
        m.Width,
        m.Height,
        m.DurationSec,
        m.Pages,
        tags = SplitTags(m.Tags),
        src = PlayerContent.MediaUrl(m.StoredFile),
        thumb = PlayerContent.ThumbUrl(m),
        m.CreatedAt,
        playlists,
    };

    string Code => User.FindFirstValue(AdminAuth.CodeClaim) ?? "";

    public static List<string> SplitTags(string? tags) =>
        (tags ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    public static string? JoinTags(string? tags)
    {
        var list = new List<string>();
        foreach (string t in SplitTags(tags))
        {
            if (string.Join(", ", list.Append(t)).Length > MaxTags)
                break;
            list.Add(t);
        }
        return list.Count == 0 ? null : string.Join(", ", list);
    }

}
