using Microsoft.EntityFrameworkCore;
using SigmaHub.Web.Data;

namespace SigmaHub.Web.Features.Signage;

/// <summary>What a screen plays, in the shape the player script reads. <see cref="Key"/> changes whenever the content does.</summary>
public sealed record PlayerContent(string Key, string Kind, int Id, string Name, int ImageSeconds, string Transition, string Background,
    IReadOnlyList<PlayerItem> Items)
{
    public static string MediaUrl(string storedFile) => "tv/media/" + storedFile;

    public static string? ThumbUrl(SignageMedia m) => m.HasThumb ? MediaUrl(m.StoredFile + MediaStore.ThumbSuffix) : null;

    public static async Task<PlayerContent?> ForPlaylistAsync(HubDbContext db, int id)
    {
        var p = await db.Playlists.AsNoTracking().Include(x => x.Items).ThenInclude(i => i.Media).FirstOrDefaultAsync(x => x.Id == id);
        if (p == null)
            return null;
        var items = p.Items.OrderBy(i => i.SortOrder).ThenBy(i => i.Id)
            .SelectMany(i => Play(i.Id, i.Media!, i.DurationSec, i.Fit, i.Muted))
            .ToList();
        return new PlayerContent($"p{p.Id}.v{p.Version}", "playlist", p.Id, p.Name, p.ImageSeconds, p.Transition, p.Background, items);
    }

    /// <summary>
    /// What the player shows for one library file. A PDF becomes its pages, one picture each, every page on screen for
    /// <paramref name="duration"/> seconds (null = the playlist's picture time). The player itself knows nothing about PDFs.
    /// </summary>
    public static IEnumerable<PlayerItem> Play(int id, SignageMedia m, int? duration, string fit, bool muted)
    {
        if (m.Kind != SignageMedia.Pdf)
        {
            yield return new PlayerItem(id, m.Name, m.Kind, MediaUrl(m.StoredFile), ThumbUrl(m), duration, fit, muted);
            yield break;
        }
        int pages = m.Pages;
        for (int n = 1; n <= pages; n++)
            yield return new PlayerItem(id, pages > 1 ? $"{m.Name} ({n}/{pages})" : m.Name, SignageMedia.Image,
                MediaUrl(MediaStore.PageName(m.StoredFile, n)), n == 1 ? ThumbUrl(m) : null, duration, fit, muted);
    }

    /// <summary>First picture, item count and length of a playlist, shared by the TV picker and the admin list.</summary>
    public static (string? Thumb, int Count, int Seconds) Summary(Playlist p)
    {
        var first = p.Items.OrderBy(i => i.SortOrder).ThenBy(i => i.Id).Select(i => i.Media!).FirstOrDefault();
        return (first == null ? null : ThumbUrl(first), p.Items.Count, PlaylistsController.TotalSeconds(p));
    }

    // Stable across restarts (string.GetHashCode is not).
    static uint Fnv(string s)
    {
        uint h = 2166136261;
        foreach (char c in s)
            h = (h ^ c) * 16777619;
        return h;
    }

    /// <summary>A single library file played on its own (picked on the TV): images stay, videos loop, PDF pages turn.</summary>
    public static async Task<PlayerContent?> ForMediaAsync(HubDbContext db, int id)
    {
        var m = await db.Media.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (m == null)
            return null;
        var items = Play(0, m, null, "contain", muted: false).ToList();
        // The key changes with the name and the file, so a rename or a replaced file reaches the TV straight away.
        return new PlayerContent($"m{m.Id}.{Fnv(m.Name + "/" + m.StoredFile):x8}", "media", m.Id, m.Name, Playlist.DefaultImageSeconds,
            m.Kind == SignageMedia.Pdf ? "fade" : "none", "#000000", items);
    }
}

public sealed record PlayerItem(int Id, string Name, string Kind, string Src, string? Thumb, int? Duration, string Fit, bool Muted);
