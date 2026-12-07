using SigmaHub.Web.Features.Portal;

namespace SigmaHub.Web.Features.Account;

/// <summary>
/// Super admins declared in config (<c>Hub:SuperAdmins[i]:EmployeeCode / :Password</c>, D3). Read through IOptionsMonitor,
/// so editing appsettings on the server applies without restart (ADR-004). Declare them in ONE file only: .NET merges
/// arrays by index (ADR-001).
/// </summary>
public sealed class SuperAdminOptions
{
    public const string Section = "Hub";

    public List<SuperAdminEntry> SuperAdmins { get; set; } = [];

    /// <summary>
    /// Usable entries: code normalized to SVN####, password non-empty. Entries with an empty or malformed code or an
    /// empty password are ignored (the example file ships one empty entry, T-101 review finding 4). First entry wins
    /// when a code is declared twice.
    /// </summary>
    public IReadOnlyDictionary<string, string> ValidEntries()
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in SuperAdmins)
        {
            if (EmployeeAuth.NormalizeCode(entry.EmployeeCode) is string code && !string.IsNullOrEmpty(entry.Password))
                result.TryAdd(code, entry.Password);
        }
        return result;
    }
}

public sealed class SuperAdminEntry
{
    public string? EmployeeCode { get; set; }
    public string? Password { get; set; }
}
