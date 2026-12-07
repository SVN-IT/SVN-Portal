using Xunit;

namespace SigmaHub.E2E.Infrastructure;

/// <summary>
/// `dotnet test` on a machine without the Playwright browser must not fail: browser tests are skipped with the install
/// command in the message. Set E2E_REQUIRE_BROWSER=1 (CI) to make a missing browser a failure instead of a skip.
/// </summary>
public static class BrowserSupport
{
    public const string InstallHint =
        "Chromium chưa được cài cho Playwright. Chạy: dotnet build tests/SigmaHub.E2E && " +
        "pwsh tests/SigmaHub.E2E/bin/Debug/net8.0/playwright.ps1 install chromium (xem tests/SigmaHub.E2E/README.md)";

    public static bool Required => Environment.GetEnvironmentVariable("E2E_REQUIRE_BROWSER") == "1";

    static readonly Lazy<bool> installed = new(() =>
    {
        string? path = Environment.GetEnvironmentVariable("PLAYWRIGHT_BROWSERS_PATH");
        if (path == "0")
            return true; // browsers live inside the package; let Playwright decide
        path ??= OperatingSystem.IsWindows()
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ms-playwright")
            : OperatingSystem.IsMacOS()
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Caches", "ms-playwright")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "ms-playwright");
        return Directory.Exists(path) && Directory.GetDirectories(path, "chromium*").Length > 0;
    });

    public static bool Installed => installed.Value;

    public static string? SkipReason => Installed || Required ? null : InstallHint;
}

/// <summary>[Fact] that is skipped (not failed) when Chromium is not installed.</summary>
public sealed class BrowserFactAttribute : FactAttribute
{
    public BrowserFactAttribute() => Skip = BrowserSupport.SkipReason;
}

/// <summary>[Theory] that is skipped (not failed) when Chromium is not installed.</summary>
public sealed class BrowserTheoryAttribute : TheoryAttribute
{
    public BrowserTheoryAttribute() => Skip = BrowserSupport.SkipReason;
}

/// <summary>[Fact] for the node harness: skipped when node is not on PATH.</summary>
public sealed class NodeFactAttribute : FactAttribute
{
    public NodeFactAttribute() => Skip = NodeSupport.SkipReason;
}

public static class NodeSupport
{
    static readonly Lazy<bool> available = new(() =>
    {
        try
        {
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("node", "--version")
            { RedirectStandardOutput = true, RedirectStandardError = true });
            p!.WaitForExit(5000);
            return p.ExitCode == 0;
        }
        catch { return false; }
    });

    public static bool Available => available.Value;
    public static string? SkipReason => Available || BrowserSupport.Required ? null : "node không có trong PATH, bỏ qua harness JS";
}
