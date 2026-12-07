namespace SigmaHub.E2E.Infrastructure;

/// <summary>
/// Test-only super admin for browser tests. The values reach the app only through environment variables, which the
/// default ASP.NET Core configuration provider maps to <c>Hub:SuperAdmins:0:*</c>. No config file is written and no
/// real credential is stored: these are fixed dummy values used solely by the in-memory test hosts.
/// </summary>
public static class TestSuperAdmin
{
    public const string CodeVariable = "Hub__SuperAdmins__0__EmployeeCode";
    public const string PasswordVariable = "Hub__SuperAdmins__0__Password";

    const string DefaultCode = "SVN0001";
    const string DefaultPassword = "e2e-Password-1";

    public static string Code => Environment.GetEnvironmentVariable(CodeVariable)
        ?? throw new InvalidOperationException($"Set {CodeVariable} before starting the E2E host.");

    public static string Password => Environment.GetEnvironmentVariable(PasswordVariable)
        ?? throw new InvalidOperationException($"Set {PasswordVariable} before starting the E2E host.");

    /// <summary>Fills in the test-only values when the caller has not supplied its own environment variables.</summary>
    public static void EnsureEnvironment()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(CodeVariable)))
            Environment.SetEnvironmentVariable(CodeVariable, DefaultCode);
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(PasswordVariable)))
            Environment.SetEnvironmentVariable(PasswordVariable, DefaultPassword);
    }
}
