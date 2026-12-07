using SigmaHub.Web.Features.Viindoo;

namespace SigmaHub.Web.Features.Admins;

/// <summary>
/// One row of the admin list. <see cref="Id"/> is the Hub_Admin id, null for super admins (config only).
/// <see cref="Orphan"/>: DB admin no longer active on Viindoo (true), still active (false), unknown because Viindoo cannot
/// be read (null); always false for super admins, who never depend on Viindoo (AC-48).
/// </summary>
public sealed record AdminRow(int? Id, string EmployeeCode, string Name, bool IsSuper, bool IsSelf, bool CanDelete,
    bool CanResetPassword, bool? Orphan, DateTime? CreatedAt, string? CreatedBy);

/// <summary>Builds the admin list (ADR-004, D12): super admins first, then DB admins, one row per code (AC-39, REQ Q12).</summary>
public static class AdminList
{
    public static IReadOnlyList<AdminRow> Build(IEnumerable<string> superCodes, IEnumerable<HubAdmin> dbAdmins,
        DirectoryResult<string, ViindooEmployee> employees, string? currentCode)
    {
        var supers = superCodes.Distinct(StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
        var rows = new List<AdminRow>();

        foreach (string code in supers.Order(StringComparer.Ordinal))
        {
            // A DB record with the same code exists but is shadowed by config (AC-39): never deletable from the UI.
            string name = employees.Items.GetValueOrDefault(code)?.Name ?? code;
            rows.Add(new AdminRow(null, code, name, true, code == currentCode, false, false, false, null, null));
        }

        foreach (var admin in dbAdmins.Where(a => !supers.Contains(a.EmployeeCode)).OrderBy(a => a.EmployeeCode, StringComparer.Ordinal))
        {
            var current = employees.Items.GetValueOrDefault(admin.EmployeeCode);
            bool self = admin.EmployeeCode == currentCode;
            rows.Add(new AdminRow(admin.Id, admin.EmployeeCode, current?.Name ?? admin.Name, false, self,
                CanDelete: !self, CanResetPassword: !self,
                Orphan: employees.Available ? current == null : null,
                admin.CreatedAt, admin.CreatedBy));
        }
        return rows;
    }
}
