namespace SigmaHub.Web.Features.Tools;

/// <summary>A tool tile on the main page (table Hub_Tool). Times are hub local time (HubClock.Now).</summary>
public sealed class Tool
{
    public const string DefaultIcon = "tabler-apps";
    public const string DefaultColor = "blue";

    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Optional English name (D27); null means the Vietnamese name is shown in English too.</summary>
    public string? NameEn { get; set; }
    /// <summary>Absolute http(s) URL, validated by the admin API (T-107).</summary>
    public string Url { get; set; } = "";
    /// <summary>Tabler icon class from ToolPalette (D7).</summary>
    public string Icon { get; set; } = DefaultIcon;
    /// <summary>Color key from ToolPalette (D7).</summary>
    public string Color { get; set; } = DefaultColor;
    /// <summary>Free-text group, trimmed; null is shown as "Khác" (D8).</summary>
    public string? GroupName { get; set; }
    /// <summary>Optional English group label (D27). Grouping always uses <see cref="GroupName"/> (ADR-006).</summary>
    public string? GroupNameEn { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsPublic { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    /// <summary>Employee code of the admin who last changed the tool.</summary>
    public string? UpdatedBy { get; set; }

    public List<ToolAccess> Access { get; set; } = [];
}
