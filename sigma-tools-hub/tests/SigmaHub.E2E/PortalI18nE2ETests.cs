using Microsoft.Playwright;
using SigmaHub.E2E.Infrastructure;
using SigmaHub.Web.Features.Tools;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace SigmaHub.E2E;

/// <summary>
/// T-113 / D27 / ADR-006 in a real browser: VI default, full-page EN switch, culture cookie, resource fallback,
/// cross-language and accent-insensitive search, keyboard shortcuts, mobile layout and localized empty states.
/// </summary>
[Trait("Category", "E2E")]
public sealed class PortalI18nE2ETests : IClassFixture<E2EFixture>, IAsyncLifetime
{
    readonly E2EFixture fx;
    IBrowserContext ctx = null!;
    IPage page = null!;

    public PortalI18nE2ETests(E2EFixture fixture) => fx = fixture;

    public async Task InitializeAsync()
    {
        if (BrowserSupport.SkipReason != null) return;
        fx.ResetViindoo();
        SeedStandardTools();
        ctx = await fx.NewContextAsync();
        page = await ctx.NewPageAsync();
    }

    public async Task DisposeAsync()
    {
        if (ctx != null) await ctx.CloseAsync();
    }

    ILocator Tiles => page.Locator(".hub-tile:not(.d-none)");
    ILocator TileNames => page.Locator(".hub-tile:not(.d-none) .hub-tile-name");
    ILocator GroupTitles => page.Locator(".hub-group:not(.d-none) .hub-group-title > span:first-child");

    void SeedStandardTools() => fx.Seed(s =>
    {
        var report = s.Add("Báo cáo tồn kho", "Văn phòng", 1, isPublic: true);
        SetEnglishText(report, "NameEn", "Stock report");
        SetEnglishText(report, "GroupNameEn", "Office");
        s.Add("Đơn hàng", null, 2, isPublic: true);                         // no English at all: falls back to VI
        var production = s.Add("Phiếu sản xuất", "Sản xuất", 3, isPublic: true);
        SetEnglishText(production, "NameEn", "Production sheet"); // group has no English: falls back to VI
        var onlyMine = s.Add("Tool riêng", "Văn phòng", 4, isPublic: false);
        SetEnglishText(onlyMine, "NameEn", "Private tool");
        E2EFixture.SeedBuilder.WithAccess(onlyMine, ToolAccessKinds.Employee, "SVN0902");
    });

    // T-113 adds these optional columns. Reflection keeps this suite compilable on the pre-T-113 main that the
    // T-112 branch is based on; the tests themselves need the feature branch to run.
    static void SetEnglishText(Tool tool, string property, string value)
    {
        var prop = typeof(Tool).GetProperty(property)
            ?? throw new InvalidOperationException($"Run this suite on a build with Tool.{property} (T-113).");
        prop.SetValue(tool, value);
    }

    async Task SwitchAsync(string culture)
    {
        await page.Locator($".hub-lang button[value={culture}]").ClickAsync();
        await Expect(page.Locator("html")).ToHaveAttributeAsync("lang", culture);
        await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
        await Expect(page.Locator("#pt-grid")).ToBeVisibleAsync();
    }

    [BrowserFact]
    public async Task Switching_language_does_not_add_history_entries()
    {
        await page.GotoAsync(fx.BaseUrl + "/?from=1");
        await page.GotoAsync(fx.BaseUrl + "/");
        int before = await page.EvaluateAsync<int>("() => history.length");
        await SwitchAsync("en");
        await SwitchAsync("vi");
        await SwitchAsync("en");
        Assert.Equal(before, await page.EvaluateAsync<int>("() => history.length"));

        await page.GoBackAsync();   // one Back lands on the page before, not on earlier copies of this one
        Assert.EndsWith("/?from=1", page.Url);
        await Expect(page.Locator("html")).ToHaveAttributeAsync("lang", "en"); // the choice sticks after Back
    }

    static async Task<bool> OverflowsAsync(IPage p) =>
        await p.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > window.innerWidth + 1");

    // ---- default culture and the whole-page switch ---------------------------------------------------------------

    [BrowserFact] // D27: everyone starts in Vietnamese, even with an English Accept-Language header
    public async Task Default_is_Vietnamese_and_browser_language_is_ignored()
    {
        await ctx.SetExtraHTTPHeadersAsync(new Dictionary<string, string> { ["Accept-Language"] = "en-US,en;q=0.9" });
        await page.GotoAsync(fx.BaseUrl + "/");
        await Expect(page.Locator("html")).ToHaveAttributeAsync("lang", "vi");
        await Expect(page.Locator(".hub-hero-title")).ToHaveTextAsync("Công cụ nội bộ Sigma");
        await Expect(page.Locator("#pt-search")).ToHaveAttributeAsync("placeholder", "Tìm tool...");
        await Expect(page.Locator(".hub-lang button[value=vi]")).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(page.Locator(".hub-lang button[value=en]")).ToHaveAttributeAsync("aria-pressed", "false");
    }

    [BrowserFact] // D27/ADR-006: server texts, client strings and the JS error message all change together
    public async Task Switching_to_English_and_back_translates_server_and_client_strings()
    {
        await page.GotoAsync(fx.BaseUrl + "/");
        await SwitchAsync("en");
        await Expect(page.Locator(".hub-hero-title")).ToHaveTextAsync("Sigma internal tools");
        await Expect(page.Locator("#pt-search")).ToHaveAttributeAsync("placeholder", "Search tools...");
        await Expect(page.Locator("#pt-search")).ToHaveAttributeAsync("aria-label", "Search tools");
        await Expect(page.Locator(".hub-lang button[value=en]")).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(page.Locator("#pt-sort button[data-sort=default]")).ToHaveTextAsync("Default");

        var js = await page.EvaluateAsync<Dictionary<string, string>>("() => window.HubI18n");
        Assert.Equal("The code must be exactly 4 digits.", js["Js.Portal.CodeFormat"]);
        Assert.Equal("Delete tool?", js["Js.Tools.DeleteTitle"]);
        Assert.Equal("Cancel", js["Js.Common.Cancel"]);

        await page.FillAsync("#pt-digits", "abc");
        await page.ClickAsync("#pt-enter button[type=submit]");
        await Expect(page.Locator("#pt-digits-error")).ToHaveTextAsync("The code must be exactly 4 digits.");

        await SwitchAsync("vi");
        await Expect(page.Locator(".hub-hero-title")).ToHaveTextAsync("Công cụ nội bộ Sigma");
        js = await page.EvaluateAsync<Dictionary<string, string>>("() => window.HubI18n");
        Assert.Equal("Mã phải gồm đúng 4 chữ số.", js["Js.Portal.CodeFormat"]);
        await page.FillAsync("#pt-digits", "xyz");
        await page.ClickAsync("#pt-enter button[type=submit]");
        await Expect(page.Locator("#pt-digits-error")).ToHaveTextAsync("Mã phải gồm đúng 4 chữ số.");
    }

    [BrowserFact] // ADR-006: only the cookie carries the choice, so it survives reload and a new tab but not a new context
    public async Task Culture_cookie_persists_in_the_context_and_resets_in_a_fresh_one()
    {
        await page.GotoAsync(fx.BaseUrl + "/");
        await SwitchAsync("en");
        var cookie = Assert.Single((await ctx.CookiesAsync()).Where(c => c.Name.Contains("Culture")));
        Assert.Contains("en", cookie.Value);

        await page.ReloadAsync();
        await Expect(page.Locator("html")).ToHaveAttributeAsync("lang", "en");
        var tab = await ctx.NewPageAsync();
        await tab.GotoAsync(fx.BaseUrl + "/");
        await Expect(tab.Locator("html")).ToHaveAttributeAsync("lang", "en");

        await using var fresh = await fx.NewContextAsync();
        var freshPage = await fresh.NewPageAsync();
        await freshPage.GotoAsync(fx.BaseUrl + "/");
        await Expect(freshPage.Locator("html")).ToHaveAttributeAsync("lang", "vi");
    }

    // ---- names, groups and search ----------------------------------------------------------------------------------

    [BrowserFact] // D27: NameEn/GroupNameEn are used when present and the VI value is the fallback
    public async Task English_names_and_groups_fall_back_to_Vietnamese_when_translation_is_missing()
    {
        await page.GotoAsync(fx.BaseUrl + "/");
        Assert.Contains("Báo cáo tồn kho", await TileNames.AllInnerTextsAsync());
        Assert.Contains("Văn phòng", (await GroupTitles.AllTextContentsAsync()).Select(t => t.Trim()));
        Assert.Contains("Khác", (await GroupTitles.AllTextContentsAsync()).Select(t => t.Trim()));

        await SwitchAsync("en");
        var names = await TileNames.AllInnerTextsAsync();
        Assert.Contains("Stock report", names);
        Assert.Contains("Production sheet", names);
        Assert.Contains("Đơn hàng", names);                 // no NameEn: VI text stays
        Assert.DoesNotContain("Báo cáo tồn kho", names);
        var groups = (await GroupTitles.AllTextContentsAsync()).Select(t => t.Trim()).ToList();
        Assert.Contains("Office", groups);
        Assert.Contains("Sản xuất", groups);                 // no GroupNameEn
        Assert.Contains("Other", groups);
        await Expect(page.Locator(".hub-tile", new() { HasTextString = "Stock report" }))
            .ToHaveAttributeAsync("data-name-alt", "Báo cáo tồn kho");
        await Expect(page.Locator(".hub-tile", new() { HasTextString = "Đơn hàng" }))
            .ToHaveAttributeAsync("data-name-alt", "");
    }

    [BrowserFact] // ADR-006: the query matches either language, without diacritics, whichever UI language is active
    public async Task Search_matches_both_names_across_languages_without_diacritics()
    {
        await page.GotoAsync(fx.BaseUrl + "/");
        await page.FillAsync("#pt-search", "bao cao");
        await Expect(Tiles).ToHaveCountAsync(1);
        await Expect(Tiles.First).ToContainTextAsync("Báo cáo tồn kho");

        await SwitchAsync("en");
        await page.FillAsync("#pt-search", "bao cao");
        await Expect(Tiles).ToHaveCountAsync(1);
        await Expect(Tiles.First).ToContainTextAsync("Stock report");
        await page.FillAsync("#pt-search", "don hang");
        await Expect(Tiles).ToHaveCountAsync(1);
        await Expect(Tiles.First).ToContainTextAsync("Đơn hàng");

        await SwitchAsync("vi");
        await page.FillAsync("#pt-search", "stock report");
        await Expect(Tiles).ToHaveCountAsync(1);
        await Expect(Tiles.First).ToContainTextAsync("Báo cáo tồn kho");
    }

    [BrowserFact] // D6: / focuses search, ArrowDown moves to the first match, Enter opens it, Escape clears
    public async Task Keyboard_shortcuts_focus_search_navigate_and_open_the_first_match()
    {
        await page.GotoAsync(fx.BaseUrl + "/");
        await page.Locator(".hub-hero-title").ClickAsync();
        await page.Keyboard.PressAsync("/");
        await Expect(page.Locator("#pt-search")).ToBeFocusedAsync();

        await page.FillAsync("#pt-search", "bao cao");
        await page.Keyboard.PressAsync("ArrowDown");
        await Expect(Tiles.First).ToBeFocusedAsync();

        await page.Locator("#pt-search").FocusAsync();
        var popup = await page.RunAndWaitForPopupAsync(() => page.Keyboard.PressAsync("Enter"));
        Assert.Contains("baocaotonkho.tool.test", popup.Url);
        await popup.CloseAsync();

        await page.Keyboard.PressAsync("Escape");
        await Expect(page.Locator("#pt-search")).ToHaveValueAsync("");
        await Expect(Tiles).ToHaveCountAsync(3);
    }

    [BrowserFact] // D27: employee-only tools and localized names still work after switching language
    public async Task Signed_in_employee_sees_own_tool_with_English_name_after_switch()
    {
        await page.GotoAsync(fx.BaseUrl + "/");
        await page.FillAsync("#pt-digits", "0902");
        await page.ClickAsync("#pt-enter button[type=submit]");
        await Expect(page.Locator("#pt-who")).ToBeVisibleAsync();
        await SwitchAsync("en");
        await Expect(page.Locator(".hub-tile", new() { HasTextString = "Private tool" })).ToBeVisibleAsync();
        await Expect(page.Locator(".hub-tile", new() { HasTextString = "Private tool" }))
            .ToHaveAttributeAsync("data-name-alt", "Tool riêng");
        await Expect(page.Locator(".hub-greeting")).ToContainTextAsync("Hello,");
    }

    // ---- mobile and empty states -----------------------------------------------------------------------------------

    [BrowserFact] // D27: the switch, tiles and text stay usable on a phone in both languages
    public async Task Phone_width_layout_is_readable_and_switches_language()
    {
        await page.SetViewportSizeAsync(390, 844);
        await page.GotoAsync(fx.BaseUrl + "/");
        await Expect(page.Locator(".hub-lang")).ToBeVisibleAsync();
        Assert.False(await OverflowsAsync(page));
        var icon = await page.EvaluateAsync<double>("() => document.querySelector('.hub-tile-icon').getBoundingClientRect().width");
        Assert.InRange(icon, 48, 60);                        // mobile CSS: 56px, not the desktop 64px
        await SwitchAsync("en");
        await Expect(page.Locator(".hub-hero-title")).ToHaveTextAsync("Sigma internal tools");
        await Expect(page.Locator(".hub-lang")).ToBeVisibleAsync();
        Assert.False(await OverflowsAsync(page));
    }

    [BrowserFact] // D27: the "no tools" state is translated too
    public async Task Empty_portal_is_localized()
    {
        fx.Seed(s => s.Add("inactive", null, 1, isPublic: true, active: false));
        await page.GotoAsync(fx.BaseUrl + "/");
        await Expect(page.Locator("#pt-none h2")).ToHaveTextAsync("Chưa có tool nào");
        await SwitchAsync("en");
        await Expect(page.Locator("#pt-none h2")).ToHaveTextAsync("No tools yet");
        await Expect(page.Locator("#pt-none p")).ToHaveTextAsync("Enter your employee code above to see the tools made for you.");
    }

    [BrowserFact] // D27: the "no search result" state is translated too
    public async Task No_result_state_is_localized()
    {
        await page.GotoAsync(fx.BaseUrl + "/");
        await page.FillAsync("#pt-search", "khong-co");
        await Expect(page.Locator("#pt-empty h2")).ToHaveTextAsync("Không tìm thấy tool");
        await SwitchAsync("en");
        await page.FillAsync("#pt-search", "nothing-here");
        await Expect(page.Locator("#pt-empty h2")).ToHaveTextAsync("No tools found");
        await Expect(page.Locator("#pt-empty p")).ToHaveTextAsync("Try another keyword.");
    }
}
