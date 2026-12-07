using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SigmaHub.Web.Data;
using SigmaHub.Web.Features.Tools;

namespace SigmaHub.Web.Features.Portal;

/// <summary>One tile on the main page. <see cref="Name"/> / <see cref="GroupName"/> are Vietnamese; En are optional.</summary>
public sealed record ToolTile(int Id, string Name, string? NameEn, string Url, string Icon, string Color,
    string? GroupName, string? GroupNameEn, int SortOrder)
{
    /// <summary>Name shown in the given language (fallback to Vietnamese, ADR-006).</summary>
    public string DisplayName(bool english) => ToolText.Pick(english, Name, NameEn);

    /// <summary>The name in the other language, for cross-language search (empty when there is none).</summary>
    public string AlternateName(bool english) =>
        english ? (DisplayName(true) == Name ? "" : Name) : (string.IsNullOrWhiteSpace(NameEn) ? "" : NameEn!);
}

/// <summary>A block of tiles under a group heading. <see cref="IsOther"/>: the "Khác" / "Other" block (D8).</summary>
public sealed record ToolGroup(string Name, bool IsOther, IReadOnlyList<ToolTile> Tools);

/// <summary>Language fallback for tool texts (D27, ADR-006): English only when asked for and not empty.</summary>
public static class ToolText
{
    public static string Pick(bool english, string vietnamese, string? englishText) =>
        english && !string.IsNullOrWhiteSpace(englishText) ? englishText! : vietnamese;
}

/// <summary>
/// Which tools a visitor sees (ADR-003) and how they are grouped (AC-6, D8, PM-5, ADR-006). Knows nothing about how the
/// employee was identified: it only receives <see cref="CurrentEmployee"/> (ADR-005).
/// </summary>
public static class ToolVisibility
{
    /// <summary>Vietnamese name of the default group; a group typed as "Khác" (any case) joins it (PM-5).</summary>
    public const string OtherGroup = "Khác";

    /// <summary>
    /// Anonymous: active and public. Employee: active and (public ∪ own department ∪ own code). One query with Any(),
    /// so a tool granted several ways still appears once (AC-30). Departments match by exact id, no inheritance (D10).
    /// </summary>
    public static IQueryable<Tool> Query(HubDbContext db, CurrentEmployee? employee)
    {
        var tools = db.Tools.AsNoTracking().Where(t => t.IsActive);
        if (employee == null)
            return tools.Where(t => t.IsPublic);

        string code = employee.Code;
        string? department = employee.DepartmentId?.ToString(CultureInfo.InvariantCulture);
        return tools.Where(t => t.IsPublic
            || t.Access.Any(a => a.Kind == ToolAccessKinds.Employee && a.Value == code)
            || (department != null && t.Access.Any(a => a.Kind == ToolAccessKinds.Department && a.Value == department)));
    }

    public static async Task<IReadOnlyList<ToolGroup>> GetGroupsAsync(HubDbContext db, CurrentEmployee? employee, bool english, string otherLabel)
    {
        var tiles = await Query(db, employee)
            .Select(t => new ToolTile(t.Id, t.Name, t.NameEn, t.Url, t.Icon, t.Color, t.GroupName, t.GroupNameEn, t.SortOrder))
            .ToListAsync();
        return Group(tiles.Where(t => IsSafeUrl(t.Url)), english, otherLabel);
    }

    /// <summary>
    /// Grouping key = Vietnamese group, trimmed, case-insensitive, diacritics kept ("San xuat" ≠ "Sản xuất", PM-5), so the
    /// groups are the same in both languages. Display name: Vietnamese → group of the tile with the smallest SortOrder;
    /// English → first non-empty GroupNameEn in (SortOrder, Id) order, else the Vietnamese name. Empty or "Khác" →
    /// <paramref name="otherLabel"/>, always last. Groups sorted by display name, tiles by SortOrder then display name,
    /// with the comparer of the current language.
    /// </summary>
    public static IReadOnlyList<ToolGroup> Group(IEnumerable<ToolTile> tiles, bool english = false, string otherLabel = OtherGroup)
    {
        var order = StringComparer.Create(CultureInfo.GetCultureInfo(english ? "en" : "vi-VN"), ignoreCase: true);
        var ordered = tiles
            .OrderBy(t => t.SortOrder)
            .ThenBy(t => t.DisplayName(english), order)
            .ThenBy(t => t.Id)
            .ToList();

        var groups = ordered
            .GroupBy(t => GroupKey(t.GroupName), StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                if (g.Key.Length == 0)
                    return new ToolGroup(otherLabel, true, g.ToList());
                string vietnamese = g.First().GroupName!.Trim();
                string? englishName = english
                    ? g.OrderBy(t => t.SortOrder).ThenBy(t => t.Id).Select(t => t.GroupNameEn).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))
                    : null;
                return new ToolGroup(englishName?.Trim() ?? vietnamese, false, g.ToList());
            })
            .ToList();

        return groups
            .OrderBy(g => g.IsOther)
            .ThenBy(g => g.Name, order)
            .ToList();
    }

    static string GroupKey(string? groupName)
    {
        string name = groupName?.Trim() ?? "";
        return string.Equals(name, OtherGroup, StringComparison.OrdinalIgnoreCase) ? "" : name;
    }

    /// <summary>Defense in depth: only absolute http(s) links are rendered, even if bad data reached the DB.</summary>
    public static bool IsSafeUrl(string? url) => ToolRequest.IsHttpUrl(url);
}
