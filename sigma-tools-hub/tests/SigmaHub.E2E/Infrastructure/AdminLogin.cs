using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace SigmaHub.E2E.Infrastructure;

/// <summary>Signs in the test-only super admin passed through environment variables (no config file is written).</summary>
public static class AdminLogin
{
    public static async Task GoAsync(IPage page, string baseUrl)
    {
        await page.GotoAsync(baseUrl + "/admin/account/login");
        await page.FillAsync("#ac-code", TestSuperAdmin.Code);
        await page.FillAsync("#ac-password", TestSuperAdmin.Password);
        await page.Locator("form:has(#ac-code) button.btn-primary").ClickAsync();
        await Expect(page.Locator("#tl-page")).ToBeVisibleAsync();
    }
}
