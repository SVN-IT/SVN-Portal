using Microsoft.Playwright;
using SigmaHub.E2E.Infrastructure;
using SigmaHub.Web.Features.Tools;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace SigmaHub.E2E;

/// <summary>
/// AC-43 with a real browser and an own host: the directory cache is still empty when the admin list loads, so the
/// Viindoo outage is really observed and no row is wrongly marked as an orphan.
/// </summary>
[Trait("Category", "E2E")]
public sealed class AdminViindooDownE2ETests : IClassFixture<E2EFixture>, IAsyncLifetime
{
    readonly E2EFixture fx;
    IBrowserContext ctx = null!;
    IPage page = null!;

    public AdminViindooDownE2ETests(E2EFixture fixture) => fx = fixture;

    public async Task InitializeAsync()
    {
        if (BrowserSupport.SkipReason != null) return;
        fx.ResetViindoo();
        fx.Seed(s =>
        {
            var tool = s.Add("Có mã cũ", null, 1, isPublic: true);
            E2EFixture.SeedBuilder.WithAccess(tool, ToolAccessKinds.Employee, "SVN0100");
        });
        fx.Host.Viindoo.Failing = true;
        ctx = await fx.NewContextAsync();
        page = await ctx.NewPageAsync();
        await AdminLogin.GoAsync(page, fx.BaseUrl);
    }

    public async Task DisposeAsync()
    {
        if (ctx != null) await ctx.CloseAsync();
    }

    [BrowserFact] // AC-43, D2: warning instead of mass "no longer on Viindoo" labels
    public async Task Viindoo_down_warns_and_does_not_mark_orphans()
    {
        await Expect(page.Locator("#tl-viindoo-warning")).ToBeVisibleAsync();
        await Expect(page.Locator("#tl-viindoo-warning")).ToContainTextAsync("Không kiểm tra được");
        await Expect(page.Locator("#tl-tbody [data-flag=orphans]")).ToHaveCountAsync(0);
        await Expect(page.Locator("#tl-tbody tr")).ToHaveCountAsync(1);
        await Expect(page.Locator("#tl-tbody tr")).ToContainTextAsync("Có mã cũ");
    }
}
