using System.Globalization;
using System.Text;
using SigmaHub.Web.Shared;

namespace SigmaHub.Web.Features.Tools;

/// <summary>
/// Body of POST /admin/tools/api[/{id}] (JSON). Every field is optional on the wire and checked by <see cref="Validate"/>.
/// The public flag is NOT here: it is part of the permissions and only changes through api/{id}/access, so the tool form
/// cannot overwrite it with a stale value (review T-108 #1). New tools start not public.
/// </summary>
public sealed class ToolRequest
{
    public string? Name { get; set; }
    public string? NameEn { get; set; }
    public string? Url { get; set; }
    public string? Icon { get; set; }
    public string? Color { get; set; }
    public string? GroupName { get; set; }
    public string? GroupNameEn { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;

    public const int MaxName = 100;
    public const int MaxUrl = 500;
    public const int MaxGroup = 100;
    public const int MaxSortOrder = 99999;

    /// <summary>Clean, validated values ready to copy into a <see cref="Tool"/>.</summary>
    public sealed record Values(string Name, string? NameEn, string Url, string Icon, string Color, string? GroupName, string? GroupNameEn,
        int SortOrder, bool IsActive);

    /// <summary>
    /// Server-side validation (AC-21, AC-22, AC-23, ADR-006). Texts are trimmed and normalized to NFC, so a name or group
    /// pasted in decomposed form (NFD) groups with the same text typed normally (T-105 review finding 4). Empty group means
    /// "Khác". English name / group are optional (empty → null → the Vietnamese text is used); an English group without a
    /// Vietnamese group is refused, because grouping always uses the Vietnamese group (ADR-006).
    /// Icon and color must come from <see cref="ToolPalette"/>; empty picks the default.
    /// Returns either values or a message to localize.
    /// </summary>
    public (Values? Values, UserMessage? Error) Validate()
    {
        string name = Clean(Name);
        if (name.Length == 0)
            return (null, new("Tools.Err.NameRequired"));
        if (name.Length > MaxName)
            return (null, new("Tools.Err.NameTooLong", MaxName));
        string nameEn = Clean(NameEn);
        if (nameEn.Length > MaxName)
            return (null, new("Tools.Err.NameEnTooLong", MaxName));

        string url = (Url ?? "").Trim();
        if (url.Length == 0)
            return (null, new("Tools.Err.UrlRequired"));
        if (url.Length > MaxUrl)
            return (null, new("Tools.Err.UrlTooLong", MaxUrl));
        if (!IsHttpUrl(url))
            return (null, new("Tools.Err.UrlInvalid"));

        string icon = string.IsNullOrWhiteSpace(Icon) ? Tool.DefaultIcon : Icon.Trim();
        if (!ToolPalette.IsIcon(icon))
            return (null, new("Tools.Err.IconInvalid"));
        string color = string.IsNullOrWhiteSpace(Color) ? Tool.DefaultColor : Color.Trim();
        if (!ToolPalette.IsColor(color))
            return (null, new("Tools.Err.ColorInvalid"));

        string group = Clean(GroupName);
        if (group.Length > MaxGroup)
            return (null, new("Tools.Err.GroupTooLong", MaxGroup));
        string groupEn = Clean(GroupNameEn);
        if (groupEn.Length > MaxGroup)
            return (null, new("Tools.Err.GroupEnTooLong", MaxGroup));
        if (groupEn.Length > 0 && group.Length == 0)
            return (null, new("Tools.Err.GroupEnWithoutGroup"));

        if (SortOrder < -MaxSortOrder || SortOrder > MaxSortOrder)
            return (null, new("Tools.Err.SortOrderRange", MaxSortOrder));

        return (new Values(name, NullIfEmpty(nameEn), url, icon, color, NullIfEmpty(group), NullIfEmpty(groupEn), SortOrder, IsActive), null);
    }

    static string? NullIfEmpty(string s) => s.Length == 0 ? null : s;

    /// <summary>Absolute http(s) URL with a host (rejects "javascript:", relative paths, "http://").</summary>
    public static bool IsHttpUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && uri.Host.Length > 0;

    // Trim, NFC, collapse inner runs of whitespace (including tabs / newlines pasted from elsewhere) into one space,
    // drop control and invisible format characters.
    static string Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "";
        var sb = new StringBuilder(text.Length);
        bool space = false;
        foreach (char c in text.Normalize(NormalizationForm.FormC).Trim())
        {
            if (char.IsWhiteSpace(c) || char.IsControl(c))
            {
                space = true;
                continue;
            }
            // Invisible format characters (zero-width space, RTL override...) would make "Kho" and "Kho" + U+200B two
            // different groups (review T-107 #2).
            if (char.GetUnicodeCategory(c) == UnicodeCategory.Format)
                continue;
            if (space && sb.Length > 0)
                sb.Append(' ');
            space = false;
            sb.Append(c);
        }
        return sb.ToString();
    }
}
