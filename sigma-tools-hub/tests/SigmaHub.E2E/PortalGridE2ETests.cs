using System.Text.RegularExpressions;
using Microsoft.Playwright;
using SigmaHub.E2E.Infrastructure;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace SigmaHub.E2E;

/// <summary>
/// Main page in a real browser (T-105): grid, groups, search, new tab, code entry. TC ids refer to docs/qa/TP-REQ-001.md.
/// </summary>
[Trait("Category", "E2E")]
public sealed class PortalGridE2ETests : IClassFixture<E2EFixture>, IAsyncLifetime
{
    readonly E2EFixture fx;
    IBrowserContext ctx = null!;
    IPage page = null!;

    public PortalGridE2ETests(E2EFixture fixture) => fx = fixture;

    public async Task InitializeAsync()
    {
        if (BrowserSupport.SkipReason != null) return;
        fx.ResetViindoo();
        fx.Seed(s =>
        {
            s.Add("Toast", "Văn phòng", 1);
            s.Add("Báo cáo tồn kho", "Văn phòng", 2);
            s.Add("Đơn hàng", null, 1);
            s.Add("Sổ tay", "", 2);
            s.Add("Tool tắt", "Văn phòng", 3, active: false);
            s.Add("Bí mật", "Văn phòng", 4, isPublic: false);
            s.Dept("Phiếu sản xuất", 10, "Sản xuất", 1);
            s.Person("Phiếu của An", "SVN0902", "sản xuất ", 2);
            s.Dept("Kho vận", 20, "Kho", 1);
            var both = s.Dept("Kép", 10, "Kép", 1);
            SigmaHub.E2E.Infrastructure.E2EFixture.SeedBuilder.WithAccess(both, SigmaHub.Web.Features.Tools.ToolAccessKinds.Employee, "SVN0902");
        });
        ctx = await fx.NewContextAsync();
        page = await ctx.NewPageAsync();
        await page.GotoAsync(fx.BaseUrl + "/");
    }

    public async Task DisposeAsync()
    {
        if (ctx != null) await ctx.CloseAsync();
    }

    ILocator Tiles => page.Locator(".hub-tile:not(.d-none)");
    // The redesigned title has a second span with the tool count; only the label is the group name.
    ILocator GroupTitles => page.Locator(".hub-group:not(.d-none) .hub-group-title > span:first-child");

    async Task SignInAsync(string digits)
    {
        await page.FillAsync("#pt-digits", digits);
        await page.ClickAsync("#pt-enter button[type=submit]");
    }

    // ---- sort (default / A–Z / Z–A) ---------------------------------------------------------------------------------

    async Task<string[]> NamesAsync() => (await Tiles.Locator(".hub-tile-name").AllInnerTextsAsync()).ToArray();

    [BrowserFact]
    public async Task Sort_switches_between_groups_and_flat_alphabetical_order_and_is_remembered()
    {
        await Expect(page.Locator("#pt-sort button[data-sort=default]")).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(page.Locator("#pt-sort button[data-sort=default]")).ToHaveTextAsync("Mặc định");
        string[] grouped = await NamesAsync();

        await page.ClickAsync("#pt-sort button[data-sort=az]");
        await Expect(page.Locator("#pt-sort button[data-sort=az]")).ToHaveAttributeAsync("aria-pressed", "true");
        Assert.Equal(new[] { "Báo cáo tồn kho", "Đơn hàng", "Sổ tay", "Toast" }, await NamesAsync());
        await Expect(page.Locator(".hub-groups")).ToBeHiddenAsync();
        await Expect(page.Locator("#pt-flat")).ToBeVisibleAsync();

        await page.ClickAsync("#pt-sort button[data-sort=za]");
        Assert.Equal(new[] { "Toast", "Sổ tay", "Đơn hàng", "Báo cáo tồn kho" }, await NamesAsync());

        // search still filters in the flat list, and arrow keys follow the sorted order
        await page.FillAsync("#pt-search", "o");
        await Expect(page.Locator("#pt-flat")).ToBeVisibleAsync();
        await page.FillAsync("#pt-search", "");
        await Tiles.First.FocusAsync();
        await page.Keyboard.PressAsync("ArrowRight");
        Assert.Equal("Sổ tay", await page.EvaluateAsync<string>("() => document.activeElement.querySelector('.hub-tile-name').textContent"));

        await page.ReloadAsync();   // remembered per browser
        await Expect(page.Locator("#pt-sort button[data-sort=za]")).ToHaveAttributeAsync("aria-pressed", "true");
        Assert.Equal(new[] { "Toast", "Sổ tay", "Đơn hàng", "Báo cáo tồn kho" }, await NamesAsync());

        await page.ClickAsync("#pt-sort button[data-sort=default]");
        Assert.Equal(grouped, await NamesAsync());
        await Expect(page.Locator(".hub-groups")).ToBeVisibleAsync();
        await Expect(page.Locator("#pt-flat")).ToBeHiddenAsync();
        await Expect(GroupTitles).ToHaveCountAsync(2);
    }

    [BrowserFact]
    public async Task Sort_animates_tiles_to_their_new_place()
    {
        await page.ClickAsync("#pt-sort button[data-sort=az]");
        int running = await page.EvaluateAsync<int>("() => document.querySelectorAll('.hub-tile').length && [...document.querySelectorAll('.hub-tile')].filter(t => t.getAnimations().length).length");
        Assert.True(running > 0, "no tile was animating right after the sort click");
    }

    [BrowserFact]
    public async Task Code_entry_sits_in_the_top_bar_left_of_the_language_switch_without_hint_text()
    {
        foreach (var (w, h) in new[] { (1280, 800), (360, 740) })
        {
            await page.SetViewportSizeAsync(w, h);
            var form = page.Locator("header.hub-topbar #pt-enter");
            await Expect(form).ToBeVisibleAsync();
            var f = (await form.BoundingBoxAsync())!;
            var lang = (await page.Locator("header.hub-topbar .hub-lang").BoundingBoxAsync())!;
            Assert.True(f.X + f.Width <= lang.X + 1, $"{w}px: code entry is not left of the language switch");
            Assert.True(Math.Abs((f.Y + f.Height / 2) - (lang.Y + lang.Height / 2)) < 6, $"{w}px: not on the same line");
            Assert.False(await page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > window.innerWidth + 1"), $"{w}px overflows");
        }
        await Expect(page.Locator("#pt-digits-help")).ToHaveCountAsync(0);
        await Expect(page.Locator("body")).Not.ToContainTextAsync("Chưa nhập mã vẫn dùng được");
    }

    [BrowserFact]
    public async Task Code_box_accepts_digits_only_and_hero_has_no_lead_text()
    {
        await page.Locator("#pt-digits").PressSequentiallyAsync("a1b2-c3 x");
        await Expect(page.Locator("#pt-digits")).ToHaveValueAsync("123");
        await page.FillAsync("#pt-digits", "");
        await page.Locator("#pt-digits").FocusAsync();
        await page.EvaluateAsync("() => { const i = document.querySelector('#pt-digits'); i.value = 'SVN09021'; i.dispatchEvent(new Event('input', { bubbles: true })); }"); // paste / autofill
        await Expect(page.Locator("#pt-digits")).ToHaveValueAsync("0902");
        await Expect(page.Locator(".hub-hero-lead")).ToHaveCountAsync(0);
        await Expect(page.Locator("body")).Not.ToContainTextAsync("Tất cả công cụ và trang web nội bộ");
    }

    [BrowserFact]
    public async Task Favicon_and_brand_use_the_green_compass_mark()
    {
        foreach (var (sel, type) in new[] { ("link[rel=icon][type='image/svg+xml']", "image/svg+xml"), ("link[rel=icon][sizes=any]", "image/x-icon"), ("link[rel=apple-touch-icon]", "image/png") })
        {
            string href = (await page.Locator(sel).GetAttributeAsync("href"))!;
            var res = await page.APIRequest.GetAsync(new Uri(new Uri(page.Url), href).ToString());
            Assert.Equal(200, res.Status);
            Assert.StartsWith(type, res.Headers["content-type"]);
        }
        await Expect(page.Locator(".hub-brand-mark i")).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("tabler-compass"));
        if (Environment.GetEnvironmentVariable("HUB_SHOT") is string shot) await page.Locator("header.hub-topbar").ScreenshotAsync(new() { Path = shot });
    }

    // ---- AC-1, AC-6, AC-7 -----------------------------------------------------------------------------------------

    [BrowserFact] // TC-01.1, TC-01.2
    public async Task Anonymous_sees_public_grid_and_code_form_with_fixed_svn_prefix()
    {
        await Expect(page.Locator("#pt-enter .input-group-text")).ToHaveTextAsync("SVN");
        await Expect(page.Locator("#pt-digits")).ToHaveAttributeAsync("pattern", @"\d{4}"); // length is capped by the digits-only filter (paste "SVN0902" must survive)
        Assert.Equal(0, await page.Locator("#pt-enter .input-group-text input").CountAsync()); // prefix is not editable
        var names = await page.Locator(".hub-tile-name").AllInnerTextsAsync();
        Assert.Equal(new[] { "Toast", "Báo cáo tồn kho", "Đơn hàng", "Sổ tay" }.OrderBy(x => x), names.OrderBy(x => x));
        Assert.DoesNotContain("Bí mật", names);      // TC-07
        Assert.DoesNotContain("Tool tắt", names);    // TC-06.3
        Assert.DoesNotContain("Phiếu sản xuất", names);
        Assert.Equal(0, await page.Locator("#pt-who").CountAsync());
    }

    [BrowserFact] // TC-06.1, TC-06.4
    public async Task Groups_are_blocks_with_titles_and_other_is_last()
    {
        var titles = await GroupTitles.AllTextContentsAsync();
        Assert.Equal(new[] { "Văn phòng", "Khác" }, titles.Select(t => t.Trim()).ToArray());
        var inGroup = await page.Locator(".hub-group").First.Locator(".hub-tile-name").AllInnerTextsAsync();
        Assert.Equal(new[] { "Toast", "Báo cáo tồn kho" }, inGroup.ToArray());
        var other = await page.Locator(".hub-group").Last.Locator(".hub-tile-name").AllInnerTextsAsync();
        Assert.Equal(new[] { "Đơn hàng", "Sổ tay" }, other.ToArray()); // null and "" both land in "Khác", ordered by SortOrder
    }

    // ---- AC-8, AC-9 -----------------------------------------------------------------------------------------------

    [BrowserFact]
    public async Task Search_caret_stays_clear_of_the_icon_when_focused()
    {
        await page.FocusAsync("#pt-search");
        // Vuexy's .form-control-lg:focus resets padding-inline; the hub rule must keep the text right of the icon
        double gap = await page.EvaluateAsync<double>(@"() => {
            const input = document.querySelector('#pt-search'), icon = document.querySelector('.hub-search-icon');
            const textStart = input.getBoundingClientRect().left + parseFloat(getComputedStyle(input).paddingLeft) + parseFloat(getComputedStyle(input).borderLeftWidth);
            return textStart - icon.getBoundingClientRect().right; }");
        Assert.True(gap >= 8, $"text starts only {gap}px after the search icon");
    }

    [BrowserFact] // TC-08.1
    public async Task Search_filters_instantly_and_hides_empty_groups()
    {
        await page.FillAsync("#pt-search", "toa");
        await Expect(Tiles).ToHaveCountAsync(1);
        await Expect(Tiles.First).ToContainTextAsync("Toast");
        await Expect(GroupTitles).ToHaveCountAsync(1);
        await Expect(page.Locator("#pt-empty")).ToBeHiddenAsync();
    }

    [BrowserTheory] // TC-08.2
    [InlineData("TOA", "Toast")]
    [InlineData("  toa  ", "Toast")]
    [InlineData("bao cao", "Báo cáo tồn kho")]
    [InlineData("BÁO CÁO", "Báo cáo tồn kho")]
    [InlineData("don hang", "Đơn hàng")]
    [InlineData("Đơn", "Đơn hàng")]
    [InlineData("d", "Đơn hàng")]
    [InlineData("so tay", "Sổ tay")]
    public async Task Search_ignores_case_and_diacritics(string query, string expectedFirst)
    {
        await page.FillAsync("#pt-search", query);
        await Expect(Tiles.First).ToContainTextAsync(expectedFirst);
    }

    [BrowserFact] // TC-09.1, TC-09.2, TC-09.3
    public async Task No_match_shows_message_and_clearing_restores_the_grid()
    {
        await page.FillAsync("#pt-search", "zzzz");
        await Expect(page.Locator("#pt-empty")).ToBeVisibleAsync();
        await Expect(page.Locator("#pt-empty h2")).ToHaveTextAsync("Không tìm thấy tool");
        await Expect(Tiles).ToHaveCountAsync(0);
        foreach (string q in new[] { "(", ".*", "\\", "[" })
        {
            await page.FillAsync("#pt-search", q);
            await Expect(page.Locator("#pt-empty")).ToBeVisibleAsync(); // never a JS error, treated as plain text
        }
        await page.FillAsync("#pt-search", "");
        await Expect(page.Locator("#pt-empty")).ToBeHiddenAsync();
        await Expect(Tiles).ToHaveCountAsync(4);
    }

    // ---- AC-10 ------------------------------------------------------------------------------------------------------

    [BrowserFact] // TC-10.2
    public async Task Clicking_a_tool_opens_a_new_tab_and_keeps_the_hub_page()
    {
        await page.FillAsync("#pt-search", "toa");
        var popup = await ctx.RunAndWaitForPageAsync(() => page.ClickAsync(".hub-tile:not(.d-none)"));
        await popup.WaitForURLAsync("https://toast.tool.test/**", new() { WaitUntil = WaitUntilState.Commit });
        Assert.Matches(new Regex(@"^https://toast\.tool\.test/"), popup.Url);
        Assert.Equal(fx.BaseUrl + "/", page.Url);
        Assert.Equal("toa", await page.InputValueAsync("#pt-search")); // hub page untouched
        Assert.Equal(2, ctx.Pages.Count);
    }

    [BrowserFact] // TC-10.1, D6
    public async Task Every_tile_is_a_blank_target_link_with_noopener()
    {
        var tiles = page.Locator(".hub-tile");
        for (int i = 0; i < await tiles.CountAsync(); i++)
        {
            await Expect(tiles.Nth(i)).ToHaveAttributeAsync("target", "_blank");
            await Expect(tiles.Nth(i)).ToHaveAttributeAsync("rel", "noopener noreferrer");
        }
    }

    [BrowserFact] // TC-10.3: Ctrl/Cmd+click still opens a tab, hub unchanged
    public async Task Ctrl_or_cmd_click_on_a_tile_also_opens_a_tab()
    {
        var popup = await ctx.RunAndWaitForPageAsync(() => page.Locator(".hub-tile").First.ClickAsync(new() { Modifiers = new[] { KeyboardModifier.ControlOrMeta } }));
        await popup.WaitForURLAsync("**/*.tool.test/**", new() { WaitUntil = WaitUntilState.Commit });
        Assert.Equal(fx.BaseUrl + "/", page.Url);
    }

    // ---- AC-3, AC-4, AC-5 -------------------------------------------------------------------------------------------

    [BrowserTheory] // TC-04.1: format error in the browser, no request, no Viindoo call
    [InlineData("12")]
    [InlineData("abcd")]
    [InlineData("12a4")]
    [InlineData("")]
    public async Task Bad_format_is_rejected_in_the_browser_without_any_request(string digits)
    {
        var posts = new List<string>();
        page.Request += (_, r) => { if (r.Method == "POST") posts.Add(r.Url); };
        int before = fx.Host.Viindoo.Calls.Count;
        await SignInAsync(digits);
        await Expect(page.Locator("#pt-digits")).ToHaveClassAsync(new Regex("is-invalid"));
        await Expect(page.Locator("#pt-digits-error")).ToHaveTextAsync("Mã phải gồm đúng 4 chữ số.");
        Assert.Empty(posts);
        Assert.Equal(before, fx.Host.Viindoo.Calls.Count);
        Assert.Equal(fx.BaseUrl + "/", page.Url);
    }

    [BrowserFact] // TC-03.2
    public async Task Unknown_code_shows_red_error_and_keeps_only_public_tools()
    {
        await SignInAsync("9999");
        await Expect(page.Locator("#pt-digits-error")).ToHaveTextAsync("Nhân viên không tồn tại.");
        await Expect(page.Locator("#pt-digits")).ToHaveClassAsync(new Regex("is-invalid"));
        await Expect(page.Locator("#pt-who")).ToHaveCountAsync(0);
        Assert.DoesNotContain("Kho vận", await page.Locator(".hub-tile-name").AllInnerTextsAsync());
    }

    // ---- AC-2, AC-11, AC-30 -----------------------------------------------------------------------------------------

    [BrowserFact] // TC-02.1, TC-07.1, TC-28.3
    public async Task Employee_sees_public_department_and_personal_tools_only()
    {
        await SignInAsync("0902");
        await Expect(page.Locator("#pt-who")).ToContainTextAsync("Nguyễn Văn An");
        await Expect(page.Locator("#pt-who")).ToContainTextAsync("SVN0902");
        var names = await page.Locator(".hub-tile-name").AllInnerTextsAsync();
        Assert.Contains("Toast", names);
        Assert.Contains("Phiếu sản xuất", names);
        Assert.Contains("Phiếu của An", names);
        Assert.DoesNotContain("Kho vận", names);
        Assert.DoesNotContain("Bí mật", names);
        // "Sản xuất" and "sản xuất " are one block (PM-5)
        var titles = (await GroupTitles.AllTextContentsAsync()).Select(t => t.Trim()).ToList();
        Assert.Equal(1, titles.Count(t => t.Equals("Sản xuất", StringComparison.OrdinalIgnoreCase)));
    }

    [BrowserFact] // TC-28.3: child department does not inherit the parent's tools
    public async Task Child_department_employee_does_not_see_parent_department_tools()
    {
        await SignInAsync("0905");
        await Expect(page.Locator("#pt-who")).ToBeVisibleAsync();
        Assert.DoesNotContain("Phiếu sản xuất", await page.Locator(".hub-tile-name").AllInnerTextsAsync());
    }

    [BrowserFact] // TC-30.1, TC-30.4
    public async Task Tool_granted_by_department_and_person_shows_once_and_search_finds_one()
    {
        await SignInAsync("0902");
        await Expect(page.Locator("#pt-who")).ToBeVisibleAsync();
        Assert.Equal(1, await page.Locator(".hub-tile-name", new() { HasTextString = "Kép" }).CountAsync());
        await page.FillAsync("#pt-search", "kep");
        await Expect(Tiles).ToHaveCountAsync(1);
    }

    [BrowserFact] // TC-11.1, TC-11.2, TC-11.5
    public async Task Change_person_clears_the_previous_employee_completely()
    {
        await SignInAsync("0902");
        await Expect(page.Locator("#pt-who button")).ToContainTextAsync("Đổi người");
        await page.ClickAsync("#pt-who button");
        await Expect(page.Locator("#pt-enter")).ToBeVisibleAsync();
        await Expect(page.Locator("#pt-who")).ToHaveCountAsync(0);
        Assert.DoesNotContain("Phiếu sản xuất", await page.Locator(".hub-tile-name").AllInnerTextsAsync());
        await SignInAsync("0903");
        await Expect(page.Locator("#pt-who")).ToContainTextAsync("Trần Thị Bình");
        var names = await page.Locator(".hub-tile-name").AllInnerTextsAsync();
        Assert.Contains("Kho vận", names);
        Assert.DoesNotContain("Phiếu sản xuất", names);
        Assert.DoesNotContain("Phiếu của An", names);
        Assert.DoesNotContain("Nguyễn Văn An", await page.ContentAsync());
    }

    [BrowserFact] // TC-11.6: the button stays reachable on a phone-sized screen
    public async Task Change_person_button_is_visible_on_a_phone_without_horizontal_scroll()
    {
        await page.SetViewportSizeAsync(360, 740);
        await SignInAsync("0902");
        await Expect(page.Locator("#pt-who button")).ToBeVisibleAsync();
        Assert.False(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth > window.innerWidth + 1"));
    }

    [BrowserFact] // TC-15.3: after leaving, reload and back do not bring the person's tools back
    public async Task After_change_person_reload_and_back_show_no_employee_tools()
    {
        await SignInAsync("0902");
        await Expect(page.Locator("#pt-who")).ToBeVisibleAsync();
        await page.ClickAsync("#pt-who button");
        await Expect(page.Locator("#pt-enter")).ToBeVisibleAsync();
        await page.ReloadAsync();
        Assert.DoesNotContain("Phiếu sản xuất", await page.Locator(".hub-tile-name").AllInnerTextsAsync());
        await page.GoBackAsync();
        await page.ReloadAsync();
        await Expect(page.Locator("#pt-who")).ToHaveCountAsync(0);
        Assert.DoesNotContain("Phiếu sản xuất", await page.Locator(".hub-tile-name").AllInnerTextsAsync());
    }

    [BrowserFact] // TC-06.5, TC-X.16: text with HTML is shown as text
    public async Task Html_in_tool_names_is_shown_as_text()
    {
        fx.Seed(s => s.Add("<b>x</b>", "<i>g</i>"));
        await page.ReloadAsync();
        await Expect(page.Locator(".hub-tile-name")).ToHaveTextAsync("<b>x</b>");
        Assert.Equal(0, await page.Locator("#pt-grid b").CountAsync());
        Assert.Equal(0, await page.Locator("#pt-grid i.g, #pt-grid h6 i").CountAsync());
    }
}
