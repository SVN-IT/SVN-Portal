using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SigmaHub.Web.Data;
using SigmaHub.Web.Shared;

namespace SigmaHub.Web.Features.Signage;

/// <summary>
/// The screen player (/tv, REQ-002 AC-19..29). No login: a TV proves who it is with its token; access is limited by network.
/// The page polls <c>api/state</c> every 30 seconds: that call is the heartbeat, carries the pairing code while the TV is not
/// paired, and returns the content to play (the admin's playlist for a paired screen, otherwise what was picked on the TV).
/// </summary>
[SignageNetwork]
[Route("tv")]
public sealed class TvController(HubDbContext db, ScreenPairing pairing, MediaStore store, SignageSignal signal, ScreenResets resets,
    Microsoft.AspNetCore.Mvc.ViewFeatures.IFileVersionProvider files) : Controller
{
    public const string TokenCookie = "hub_tv";

    [HttpGet("")]
    public IActionResult Index() => View("/Features/Signage/Tv.cshtml");

    public sealed class StateRequest
    {
        public string? Token { get; set; }
        /// <summary>Content picked on this TV: "playlist" or "media".</summary>
        public string? PickType { get; set; }
        public int? PickId { get; set; }
        public string? NowPlaying { get; set; }
    }

    [HttpPost("api/state"), IgnoreAntiforgeryToken]
    public async Task<IActionResult> State([FromBody] StateRequest? req)
    {
        req ??= new StateRequest();
        string token = ScreenPairing.IsToken(req.Token) ? req.Token!
            : ScreenPairing.IsToken(Request.Cookies[TokenCookie]) ? Request.Cookies[TokenCookie]!
            : ScreenPairing.NewToken();
        Response.Cookies.Append(TokenCookie, token, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Path = Request.PathBase.HasValue ? Request.PathBase.Value : "/",
            Expires = DateTimeOffset.UtcNow.AddYears(10),
            IsEssential = true,
        });

        string hash = ScreenPairing.Hash(token);
        var screen = await db.Screens.FirstOrDefaultAsync(s => s.TokenHash == hash);
        string? code = null;
        int? codeSeconds = null;
        if (screen != null)
        {
            screen.LastSeenAt = HubClock.Now;
            screen.NowPlaying = Text.Clip(req.NowPlaying, 200);
            screen.UserAgent = Text.Clip(Request.Headers.UserAgent.ToString(), 300);
            await db.SaveChangesAsync();
        }
        else
        {
            var (c, expires) = pairing.CodeFor(hash);
            code = c;
            codeSeconds = (int)Math.Max(1, (expires - HubClock.Now).TotalSeconds);
        }

        // A paired screen with a playlist plays what the admin chose; anything else plays the TV's own pick.
        bool locked = screen?.PlaylistId != null;
        PlayerContent? content = locked
            ? await PlayerContent.ForPlaylistAsync(db, screen!.PlaylistId!.Value)
            : req.PickId is int id
                ? req.PickType == "media" ? await PlayerContent.ForMediaAsync(db, id) : await PlayerContent.ForPlaylistAsync(db, id)
                : null;

        return Json(new
        {
            success = true,
            token,
            screen = screen == null ? null : new { screen.Id, screen.Name, screen.Location, locked },
            code,
            codeSeconds,
            reloadAt = screen?.ReloadAt?.ToString("O"),
            resetAt = screen == null ? null : resets.For(screen.Id),
            // Same string as the page's script src; a different one means a new release, so the TV reloads the page.
            player = files.AddFileVersionToPath(Request.PathBase, Url.Content("~/js/tv/player.js")),
            content,
            // The pick no longer exists (deleted in the admin): the TV forgets it and shows the picker.
            pickMissing = !locked && req.PickId != null && content == null,
        });
    }

    /// <summary>
    /// Server-Sent Events: "check" as soon as an admin changes anything, a comment every 25 s to keep proxies from closing
    /// the line. The stream ends after 10 minutes; EventSource reconnects by itself. TVs without EventSource keep polling.
    /// </summary>
    [HttpGet("api/events")]
    public async Task Events(CancellationToken aborted, [FromServices] IHostApplicationLifetime life)
    {
        // Ends with the request or with the app (an open stream must not hold up an IIS recycle or a restart).
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(aborted, life.ApplicationStopping);
        var ct = linked.Token;
        Response.ContentType = "text/event-stream";
        Response.Headers.CacheControl = "no-cache";
        Response.Headers["X-Accel-Buffering"] = "no";
        HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpResponseBodyFeature>()?.DisableBuffering();
        var end = DateTime.UtcNow.AddMinutes(10);
        try
        {
            await Response.WriteAsync("retry: 5000\n\n", ct);
            await Response.Body.FlushAsync(ct);
            while (DateTime.UtcNow < end)
            {
                var changed = signal.Next;
                var woke = await Task.WhenAny(changed, Task.Delay(TimeSpan.FromSeconds(25), ct));
                ct.ThrowIfCancellationRequested();
                await Response.WriteAsync(woke == changed ? "data: check\n\n" : ": ping\n\n", ct);
                await Response.Body.FlushAsync(ct);
            }
        }
        catch (OperationCanceledException)
        {
            // The TV went away.
        }
    }

    /// <summary>Everything a TV can pick: playlists with their first picture, then single files (REQ-002 AC-19, AC-26).</summary>
    [HttpGet("api/catalog")]
    public async Task<IActionResult> Catalog()
    {
        var playlists = await db.Playlists.AsNoTracking().Include(p => p.Items).ThenInclude(i => i.Media)
            .OrderBy(p => p.Name).ToListAsync();
        var media = await db.Media.AsNoTracking().OrderByDescending(m => m.CreatedAt).ToListAsync();
        return Json(new
        {
            success = true,
            playlists = playlists.Select(p =>
            {
                var (thumb, count, seconds) = PlayerContent.Summary(p);
                return new { p.Id, p.Name, count, seconds, thumb };
            }),
            media = media.Select(m => new { m.Id, m.Name, m.Kind, m.Tags, thumb = PlayerContent.ThumbUrl(m), m.DurationSec, m.Pages }),
        });
    }

    /// <summary>
    /// A stored file or thumbnail. Names are random and never reused, so the TV may cache them for a year. Range requests
    /// let videos seek and resume (AC-29).
    /// </summary>
    [HttpGet("media/{name}")]
    public IActionResult File(string name)
    {
        string? path = store.PathOf(name);
        if (path == null)
            return NotFound();
        string ext = name.EndsWith(MediaStore.ThumbSuffix, StringComparison.Ordinal) ? ".jpg" : Path.GetExtension(name);
        string type = MediaStore.Types.TryGetValue(ext, out var t) ? t.ContentType : "application/octet-stream";
        Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        return PhysicalFile(path, type, enableRangeProcessing: true);
    }

}
