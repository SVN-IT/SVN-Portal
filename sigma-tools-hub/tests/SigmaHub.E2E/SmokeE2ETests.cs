using SigmaHub.E2E.Infrastructure;
using Xunit;

namespace SigmaHub.E2E;

[Trait("Category", "E2E")]
public sealed class SmokeE2ETests : IClassFixture<E2EFixture>
{
    readonly E2EFixture fx;
    public SmokeE2ETests(E2EFixture fixture) => fx = fixture;

    [BrowserFact]
    public async Task App_runs_on_a_real_port_and_the_browser_loads_the_main_page()
    {
        await using var ctx = await fx.NewContextAsync();
        var page = await ctx.NewPageAsync();
        var errors = new List<string>();
        page.PageError += (_, e) => errors.Add(e);
        var resp = await page.GotoAsync(fx.BaseUrl + "/");
        Assert.Equal(200, resp!.Status);
        Assert.Contains("Sigma Hub", await page.TitleAsync());
        Assert.Empty(errors); // no JavaScript error on load
    }
}
