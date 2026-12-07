namespace SigmaHub.Web.Features.Signage;

/// <summary>A file in the signage library (table Hub_Media, REQ-002). The bytes live in <see cref="SignageOptions.StoragePath"/>.</summary>
public sealed class SignageMedia
{
    public const string Image = "image";
    public const string Video = "video";
    /// <summary>A PDF shown page by page; the pages are pictures made at upload (see <see cref="MediaStore"/>).</summary>
    public const string Pdf = "pdf";

    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary><see cref="Image"/>, <see cref="Video"/> or <see cref="Pdf"/>.</summary>
    public string Kind { get; set; } = Image;
    /// <summary>File name inside the storage folder: 32 hex chars + extension. Also the public URL key (/tv/media/{StoredFile}).</summary>
    public string StoredFile { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long SizeBytes { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }
    /// <summary>Video length in seconds, measured by the admin's browser; null for images or when unknown.</summary>
    public double? DurationSec { get; set; }
    /// <summary>Comma-separated tags, trimmed, no empty entries.</summary>
    public string? Tags { get; set; }
    /// <summary>True when a <c>{StoredFile}.thumb.jpg</c> sits next to the file.</summary>
    public bool HasThumb { get; set; }
    public DateTime CreatedAt { get; set; }
    public string CreatedBy { get; set; } = "";

    /// <summary>Pages of a PDF, 0 otherwise. Read from <see cref="StoredFile"/>, not stored (no setter, so EF ignores it).</summary>
    public int Pages => MediaStore.PagesOf(StoredFile);

    public List<PlaylistItem> Items { get; set; } = [];
}

/// <summary>An ordered list of media played in a loop (table Hub_Playlist).</summary>
public sealed class Playlist
{
    public const int DefaultImageSeconds = 10;

    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Default time an image stays on screen when its item has no own duration.</summary>
    public int ImageSeconds { get; set; } = DefaultImageSeconds;
    /// <summary><c>none</c> or <c>fade</c>.</summary>
    public string Transition { get; set; } = "fade";
    /// <summary>Background colour behind letterboxed media, #rrggbb.</summary>
    public string Background { get; set; } = "#000000";
    /// <summary>Bumped on every change of the playlist or its items, so screens know to reload the content.</summary>
    public int Version { get; set; } = 1;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    public List<PlaylistItem> Items { get; set; } = [];
}

/// <summary>One media in a playlist (table Hub_PlaylistItem).</summary>
public sealed class PlaylistItem
{
    public int Id { get; set; }
    public int PlaylistId { get; set; }
    public Playlist? Playlist { get; set; }
    public int MediaId { get; set; }
    public SignageMedia? Media { get; set; }
    public int SortOrder { get; set; }
    /// <summary>
    /// Image: seconds on screen (null = playlist default). PDF: seconds per page (null = playlist default).
    /// Video: cut after N seconds (null = play to the end).
    /// </summary>
    public int? DurationSec { get; set; }
    /// <summary><c>contain</c>, <c>cover</c> or <c>fill</c> (CSS object-fit).</summary>
    public string Fit { get; set; } = "contain";
    /// <summary>Video only. Browsers start videos muted anyway until someone presses a key (REQ-002 AC-25).</summary>
    public bool Muted { get; set; } = true;
}

/// <summary>A paired TV / Pi (table Hub_Screen). It proves who it is with a secret token; only the token's hash is stored.</summary>
public sealed class SignageScreen
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Location { get; set; }
    /// <summary>SHA-256 hex of the screen token kept in the TV's browser.</summary>
    public string TokenHash { get; set; } = "";
    /// <summary>Assigned playlist; null = the TV plays what was picked on it.</summary>
    public int? PlaylistId { get; set; }
    public Playlist? Playlist { get; set; }
    public DateTime? LastSeenAt { get; set; }
    public string? NowPlaying { get; set; }
    public string? UserAgent { get; set; }
    /// <summary>Set by the admin's "Reload" button; the TV reloads when the value changes.</summary>
    public DateTime? ReloadAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public string CreatedBy { get; set; } = "";
}

public static class SignageValues
{
    public static readonly string[] Fits = ["contain", "cover", "fill"];
    public static readonly string[] Transitions = ["none", "fade"];
}
