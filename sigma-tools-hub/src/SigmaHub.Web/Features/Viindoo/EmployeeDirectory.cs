using System.Text.Json.Nodes;
using Microsoft.Extensions.Caching.Memory;

namespace SigmaHub.Web.Features.Viindoo;

/// <summary>Active employee with an SVN#### code. Department is null when the employee has none on Viindoo.</summary>
public sealed record ViindooEmployee(string Code, string Name, int? DepartmentId, string? DepartmentName);

/// <summary>
/// Active employees keyed by code (read-only, D15), cached 1 hour (new employees show up within an hour).
/// Viindoo has no employee-code field: the code is a tag (hr.employee.category) named like the code, same rule as toast.
/// search_read only returns active records, so archived employees are never valid (D11).
/// Only EmployeeAuth (T-104) should use this to identify employees (ADR-005); admin screens use it for lookups and D11 marks.
/// </summary>
public sealed class EmployeeDirectory(ViindooRpc viindoo, IMemoryCache cache, ILogger<EmployeeDirectory> logger)
{
    public const int MaxRecords = 5000;

    readonly CachedDirectory<string, ViindooEmployee> directory = new(cache, logger, "hub-viindoo-employees", "danh sách nhân viên");

    public Task<DirectoryResult<string, ViindooEmployee>> GetAsync() => directory.GetAsync(LoadAsync);

    /// <summary>Employee by normalized code (SVN0902). Employee is null when not found or when Viindoo is unavailable.</summary>
    public async Task<(ViindooEmployee? Employee, bool Available)> FindAsync(string code)
    {
        var result = await GetAsync();
        return (result.Items.GetValueOrDefault(code), result.Available);
    }

    async Task<IReadOnlyDictionary<string, ViindooEmployee>> LoadAsync()
    {
        var tags = await viindoo.SearchReadAsync("hr.employee.category", [], ["id", "name"], limit: MaxRecords);
        var employees = await viindoo.SearchReadAsync("hr.employee", [],
            ["id", "name", "category_ids", "department_id", "__last_update"], limit: MaxRecords);
        return Build(tags, employees);
    }

    /// <summary>
    /// Tag name to code: drop every whitespace, upper-case, then accept only SVN + 4 digits ("SVN 0886" → SVN0886;
    /// "061", "SVN 00892", "HR Staff" → null).
    /// </summary>
    public static string? TagToCode(string? tagName)
    {
        if (tagName == null)
            return null;
        string code = new string(tagName.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
        return code.Length == 7 && code.StartsWith("SVN", StringComparison.Ordinal) && code[3..].All(char.IsAsciiDigit) ? code : null;
    }

    /// <summary>
    /// Builds code → employee. One code on several records (duplicates on Viindoo): the most recently updated record wins
    /// (<c>__last_update</c>), ties go to the smallest id (AC-12, same as toast). Employees without a valid tag are skipped.
    /// </summary>
    public static IReadOnlyDictionary<string, ViindooEmployee> Build(JsonArray tags, JsonArray employees)
    {
        var codeByTag = new Dictionary<int, string>();
        foreach (var t in tags)
        {
            if (ViindooRpc.Int(t?["id"]) is int tagId && TagToCode(ViindooRpc.Str(t?["name"])) is string code)
                codeByTag[tagId] = code;
        }

        var best = new Dictionary<string, (string Updated, int Id, ViindooEmployee Employee)>(StringComparer.Ordinal);
        foreach (var e in employees)
        {
            if (ViindooRpc.Int(e?["id"]) is not int id)
                continue;
            string updated = ViindooRpc.Str(e!["__last_update"]);
            var department = ViindooRpc.Many2One(e["department_id"]);
            foreach (var tag in e["category_ids"] as JsonArray ?? [])
            {
                if (ViindooRpc.Int(tag) is not int tagId || !codeByTag.TryGetValue(tagId, out string? code))
                    continue;
                // Odoo datetimes are "yyyy-MM-dd HH:mm:ss", so ordinal comparison is chronological.
                if (best.TryGetValue(code, out var current)
                    && (string.CompareOrdinal(updated, current.Updated) < 0 || (updated == current.Updated && id > current.Id)))
                    continue;
                best[code] = (updated, id, new ViindooEmployee(code, ViindooRpc.Str(e["name"]), department?.Id, department?.Name));
            }
        }
        return best.ToDictionary(b => b.Key, b => b.Value.Employee, StringComparer.Ordinal);
    }
}
