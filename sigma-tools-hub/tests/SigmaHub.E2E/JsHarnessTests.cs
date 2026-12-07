using System.Diagnostics;
using SigmaHub.E2E.Infrastructure;
using Xunit;

namespace SigmaHub.E2E;

/// <summary>
/// T-111 harnesses run against the real wwwroot/js/portal/portal.js. They need node but no browser, so they stay
/// separate from the Playwright tests (<see cref="NodeFactAttribute"/>).
/// </summary>
[Trait("Category", "E2E")]
public sealed class JsHarnessTests
{
    static string RepoRoot => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    static void RunHarness(string harness)
    {
        string script = Path.Combine(AppContext.BaseDirectory, "js", harness);
        string source = Path.Combine(RepoRoot, "src", "SigmaHub.Web", "wwwroot", "js", "portal", "portal.js");
        Assert.True(File.Exists(script), $"Thiếu harness: {script}");
        Assert.True(File.Exists(source), $"Thiếu portal.js: {source}");

        using var p = Process.Start(new ProcessStartInfo("node", $"\"{script}\" \"{source}\"")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        })!;
        string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        Assert.True(p.WaitForExit(30_000), $"node treo quá 30 giây: {harness}");
        Assert.True(p.ExitCode == 0, $"{harness} thất bại (exit {p.ExitCode}):\n{output}");
    }

    [NodeFact] // TC-08.x, TC-13.x: search + idle/timer edge cases in a fake DOM
    public void Portal_qa_harness_passes() => RunHarness("portal-qa.check.js");

    [NodeFact] // ADR-002: touch throttle leading/trailing, PM-2 cross-tab activity
    public void Portal_timer_harness_passes() => RunHarness("portal-timer.check.js");
}
