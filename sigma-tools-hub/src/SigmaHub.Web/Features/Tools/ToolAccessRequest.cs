using System.Globalization;
using SigmaHub.Web.Features.Portal;
using SigmaHub.Web.Features.Viindoo;
using SigmaHub.Web.Shared;

namespace SigmaHub.Web.Features.Tools;

/// <summary>Body of POST /admin/tools/api/{id}/access: the complete wanted state (replaces everything, ADR-003).</summary>
public sealed class ToolAccessRequest
{
    public bool IsPublic { get; set; }
    public List<int>? Departments { get; set; }
    public List<string>? Employees { get; set; }

    public const int MaxEntries = 500;

    /// <summary>A permission to keep or create; <see cref="IsNew"/> entries are inserted with this label.</summary>
    public sealed record Grant(string Kind, string Value, string Label, bool IsNew);

    /// <summary>
    /// Turns the request into the full list of grants. Only entries that are NEW for this tool are checked against
    /// Viindoo (REQ Q9): a new employee code must be active (AC-32), a new department must exist. Existing entries are kept
    /// as they are even when no longer on Viindoo, so admins can keep or remove them (AC-42). When Viindoo cannot be read,
    /// new entries are refused (cannot be verified) but saving existing ones or removing entries still works.
    /// </summary>
    public (IReadOnlyList<Grant>? Grants, UserMessage? Error) Plan(IReadOnlyCollection<ToolAccess> existing,
        DirectoryResult<string, ViindooEmployee> employees, DirectoryResult<int, ViindooDepartment> departments)
    {
        var departmentIds = (Departments ?? []).Distinct().ToList();
        var rawCodes = (Employees ?? []).Where(c => !string.IsNullOrWhiteSpace(c)).ToList();
        if (departmentIds.Count + rawCodes.Count > MaxEntries)
            return (null, new("Access.Err.TooMany", MaxEntries));

        var current = existing.ToDictionary(a => (a.Kind, a.Value));
        var grants = new List<Grant>();

        foreach (int id in departmentIds)
        {
            string value = id.ToString(CultureInfo.InvariantCulture);
            if (current.TryGetValue((ToolAccessKinds.Department, value), out var kept))
            {
                grants.Add(new Grant(kept.Kind, kept.Value, kept.Label, false));
                continue;
            }
            if (!departments.Available)
                return (null, new("Access.Err.ViindooDepartment"));
            if (!departments.Items.TryGetValue(id, out var dept))
                return (null, new("Access.Err.DepartmentUnknown", id));
            grants.Add(new Grant(ToolAccessKinds.Department, value, Truncate(dept.Name), true));
        }

        foreach (string raw in rawCodes)
        {
            // Existing (possibly orphan) values are matched as stored; new ones must be a valid SVN#### code.
            string code = EmployeeAuth.NormalizeCode(raw) ?? raw.Trim().ToUpperInvariant();
            if (grants.Any(g => g.Kind == ToolAccessKinds.Employee && g.Value == code))
                continue;
            if (current.TryGetValue((ToolAccessKinds.Employee, code), out var kept))
            {
                grants.Add(new Grant(kept.Kind, kept.Value, kept.Label, false));
                continue;
            }
            if (EmployeeAuth.NormalizeCode(raw) == null)
                return (null, new("Access.Err.CodeFormat", Truncate(raw.Trim(), 20)));
            if (!employees.Available)
                return (null, new("Access.Err.ViindooEmployee"));
            if (!employees.Items.TryGetValue(code, out var employee))
                return (null, new("Access.Err.CodeUnknown", code));
            grants.Add(new Grant(ToolAccessKinds.Employee, code, Truncate(employee.Name), true));
        }
        return (grants, null);
    }

    static string Truncate(string s, int max = 200) => s.Length <= max ? s : s[..max];
}
