using System.Globalization;
using SigmaHub.Web.Features.Viindoo;

namespace SigmaHub.Web.Features.Tools;

/// <summary>One permission as shown to admins. <see cref="Orphan"/>: true = no longer on Viindoo, false = fine, null = unknown.</summary>
public sealed record AccessView(string Kind, string Value, string Label, bool? Orphan);

/// <summary>
/// D11 marks (ADR-003): compares stored permissions with the Viindoo caches. Never deletes anything. When a directory
/// cannot be read the mark is null ("cannot tell"), so a Viindoo outage never labels everyone as gone (AC-43).
/// </summary>
public static class AccessCheck
{
    public static bool? IsOrphan(string kind, string value,
        DirectoryResult<string, ViindooEmployee> employees, DirectoryResult<int, ViindooDepartment> departments) => kind switch
        {
            ToolAccessKinds.Employee => employees.Available ? !employees.Items.ContainsKey(value) : null,
            ToolAccessKinds.Department => departments.Available
                ? !(int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int id) && departments.Items.ContainsKey(id))
                : null,
            _ => true,
        };

    public static IReadOnlyList<AccessView> Mark(IEnumerable<ToolAccess> accesses,
        DirectoryResult<string, ViindooEmployee> employees, DirectoryResult<int, ViindooDepartment> departments) =>
        accesses
            .OrderBy(a => a.Kind, StringComparer.Ordinal).ThenBy(a => a.Label, StringComparer.CurrentCulture).ThenBy(a => a.Value, StringComparer.Ordinal)
            .Select(a => new AccessView(a.Kind, a.Value, a.Label, IsOrphan(a.Kind, a.Value, employees, departments)))
            .ToList();

    /// <summary>Number of orphans, or null when any needed directory is unavailable.</summary>
    public static int? CountOrphans(IReadOnlyList<AccessView> marked) =>
        marked.Any(m => m.Orphan == null) ? null : marked.Count(m => m.Orphan == true);
}
