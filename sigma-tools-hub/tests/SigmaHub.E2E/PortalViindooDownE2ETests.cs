using SigmaHub.E2E.Infrastructure;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace SigmaHub.E2E;

/// <summary>Own class (own host) so the Viindoo directory cache is empty and the outage is really seen (D2, AC-5).</summary>
[Trait("Category", "E2E")]
public sealed class PortalViindooDownE2ETests : IClassFixture<E2EFixture>
{
    readonly E2EFixture fx;
    public PortalViindooDownE2ETests(E2EFixture fixture) => fx = fixture;

    [BrowserFact] // TC-05.1
    public async Task Viindoo_down_shows_warning_does_not_identify_and_public_tools_remain()
    {
        fx.ResetViindoo();
        fx.Seed(s => { s.Add("Toast", "Văn phòng", 1); s.Dept("Phiếu sản xuất", 10, "Sản xuất", 1); });
        fx.Host.Viindoo.Failing = true;
        await using var ctx = await fx.NewContextAsync();
        var page = await ctx.NewPageAsync();
        await page.GotoAsync(fx.BaseUrl + "/");
        await page.FillAsync("#pt-digits", "0902");
        await page.ClickAsync("#pt-enter button[type=submit]");
        await Expect(page.Locator("#pt-digits-error")).ToHaveTextAsync("Không kiểm tra được mã, thử lại sau");
        await Expect(page.Locator("#pt-who")).ToHaveCountAsync(0);
        await Expect(page.Locator(".hub-tile-name")).ToHaveTextAsync("Toast"); // public tool still usable
        Assert.Empty(await page.Locator(".hub-tile-name", new() { HasTextString = "Phiếu sản xuất" }).AllInnerTextsAsync());
    }
}
