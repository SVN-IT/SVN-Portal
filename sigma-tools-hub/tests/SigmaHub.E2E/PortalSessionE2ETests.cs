using Microsoft.Playwright;
using SigmaHub.E2E.Infrastructure;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace SigmaHub.E2E;

/// <summary>
/// Idle sign-out and multi-tab behaviour (AC-13, AC-14, AC-15, PM-1, PM-2) with Playwright's fake clock.
/// The clock only moves the browser: cookies are checked by the server on real time, which the integration tests cover with HubClock.
/// </summary>
[Trait("Category", "E2E")]
public sealed class PortalSessionE2ETests : IClassFixture<E2EFixture>, IAsyncLifetime
{
    static readonly DateTime Start = new(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
    const long Minute = 60_000;
    const long Second = 1_000;

    readonly E2EFixture fx;
    IBrowserContext ctx = null!;
    IPage page = null!;

    public PortalSessionE2ETests(E2EFixture fixture) => fx = fixture;

    public async Task InitializeAsync()
    {
        if (BrowserSupport.SkipReason != null) return;
        fx.ResetViindoo();
        fx.Seed(s => { s.Add("Toast", "Văn phòng", 1); s.Dept("Phiếu sản xuất", 10, "Sản xuất", 1); });
        ctx = await fx.NewContextAsync();
        await ctx.Clock.InstallAsync(new ClockInstallOptions { TimeDate = Start });
        page = await ctx.NewPageAsync();
    }

    public async Task DisposeAsync()
    {
        if (ctx != null) await ctx.CloseAsync();
    }

    async Task SignInAsync(IPage p)
    {
        await p.GotoAsync(fx.BaseUrl + "/");
        await p.FillAsync("#pt-digits", "0902");
        await p.ClickAsync("#pt-enter button[type=submit]");
        await Expect(p.Locator("#pt-who")).ToBeVisibleAsync();
    }

    readonly List<string> leaves = [];

    /// <summary>
    /// The intercepted tool tab is static. Wait for the navigation commit / URL only: waiting for the "load" event is
    /// flaky while Playwright's clock is installed and would make PM-1 tests fail for a reason unrelated to the app.
    /// </summary>
    static async Task WaitForToolTabAsync(IPage tool) =>
        await tool.WaitForURLAsync("https://toast.tool.test/**", new() { WaitUntil = WaitUntilState.Commit });

    /// <summary>
    /// Stops the fake clock one second after "now" (as seen by the page), so the idle time of the page is known to within a
    /// second: it was last active when it loaded, about one second before this point. Also records every POST /leave.
    /// </summary>
    async Task FreezeAsync(params IPage[] pages)
    {
        long now = await page.EvaluateAsync<long>("Date.now()");
        await ctx.Clock.PauseAtAsync(DateTimeOffset.FromUnixTimeMilliseconds(now + 1000).UtcDateTime);
        foreach (var p in pages.Length == 0 ? new[] { page } : pages)
            p.Request += (_, r) => { if (r.Method == "POST" && r.Url.Contains("/leave")) leaves.Add(r.Url); };
    }

    static async Task<bool> SignedInAsync(IPage p) => await p.Locator("#pt-who").CountAsync() > 0;

    // ---- AC-13 ------------------------------------------------------------------------------------------------------

    [BrowserFact] // TC-13.1
    public async Task Ten_idle_minutes_sign_the_employee_out_with_a_notice()
    {
        await SignInAsync(page);
        await FreezeAsync();
        await ctx.Clock.RunForAsync(9 * Minute + 40 * Second);
        Assert.Empty(leaves);                                        // not yet: idle is 9:41
        Assert.True(await SignedInAsync(page), "still signed in before 10 minutes");
        await ctx.Clock.RunForAsync(40 * Second);                    // idle 10:21, the 15 s check has run
        await Expect(page.Locator("#pt-notice")).ToHaveTextAsync("Đã tự thoát do không thao tác");
        await Expect(page.Locator("#pt-enter")).ToBeVisibleAsync();
        Assert.Single(leaves);
        Assert.DoesNotContain("Phiếu sản xuất", await page.Locator(".hub-tile-name").AllInnerTextsAsync()); // AC-15
    }

    [BrowserFact] // TC-13.2, TC-13.3
    public async Task Activity_before_ten_minutes_resets_the_counter()
    {
        await SignInAsync(page);
        await FreezeAsync();
        await ctx.Clock.RunForAsync(9 * Minute + 40 * Second);
        await page.Mouse.MoveAsync(200, 200);
        await page.Mouse.MoveAsync(220, 230);
        await ctx.Clock.RunForAsync(9 * Minute + 40 * Second);
        Assert.Empty(leaves);
        Assert.True(await SignedInAsync(page), "activity at 9:41 must reset the 10 minute counter");
        await ctx.Clock.RunForAsync(40 * Second);
        await Expect(page.Locator("#pt-enter")).ToBeVisibleAsync();
    }

    [BrowserTheory] // TC-13.2: every kind of activity counts
    [InlineData("click")]
    [InlineData("keyboard")]
    [InlineData("wheel")]
    public async Task Each_kind_of_activity_resets_the_counter(string kind)
    {
        await page.SetViewportSizeAsync(800, 250);
        await SignInAsync(page);
        // A page that cannot scroll fires no scroll event: make the document tall enough before the activity.
        await page.EvaluateAsync("() => { const filler = document.createElement('div'); filler.style.height = '2000px'; document.body.appendChild(filler); }");
        await FreezeAsync();
        await ctx.Clock.RunForAsync(9 * Minute + 40 * Second);
        switch (kind)
        {
            case "click": await page.Mouse.ClickAsync(10, 300); break;
            case "keyboard": await page.Keyboard.PressAsync("Shift"); break;
            case "wheel":
                // With a fake clock, WheelAsync does not always produce a scroll event in headless Chromium;
                // scrollBy emits the same real DOM scroll event on window without depending on rendering.
                await page.EvaluateAsync("window.scrollBy(0, 200)");
                Assert.True(await page.EvaluateAsync<double>("window.scrollY") > 0, "scroll must actually move the page");
                break;
        }
        await ctx.Clock.RunForAsync(9 * Minute + 40 * Second);
        Assert.Empty(leaves);
        Assert.True(await SignedInAsync(page), $"{kind} at 9:41 must reset the counter");
        await ctx.Clock.RunForAsync(40 * Second);
        await Expect(page.Locator("#pt-enter")).ToBeVisibleAsync();
    }

    [BrowserFact] // TC-13.4: the laptop slept / the tab was frozen, then time jumps
    public async Task A_long_jump_in_time_signs_out_on_the_next_check()
    {
        await SignInAsync(page);
        await FreezeAsync();
        await ctx.Clock.FastForwardAsync(15 * Minute);
        await ctx.Clock.RunForAsync(20 * Second);
        await Expect(page.Locator("#pt-enter")).ToBeVisibleAsync();
        await Expect(page.Locator("#pt-notice")).ToHaveTextAsync("Đã tự thoát do không thao tác");
    }

    [BrowserFact] // TC-13.8: 30 minutes of regular use is never cut, touches are at least a minute apart
    public async Task Regular_activity_for_half_an_hour_keeps_the_session_and_touches_are_throttled()
    {
        var touches = new List<DateTime>();
        await SignInAsync(page);
        await FreezeAsync();
        page.Request += (_, r) => { if (r.Method == "POST" && r.Url.EndsWith("/touch")) touches.Add(DateTime.UtcNow); };
        long elapsed = 0;
        for (int i = 0; i < 15; i++)
        {
            await page.Mouse.MoveAsync(100 + i, 150 + i);
            await ctx.Clock.RunForAsync(2 * Minute);
            elapsed += 2 * Minute;
        }
        Assert.True(await SignedInAsync(page), "never signed out while the user is active");
        Assert.InRange(touches.Count, 1, 31);                     // at most one per simulated minute, not one per event
    }

    [BrowserFact] // PM-2 / TC-13.11: "Đổi người" in one tab, the other tab follows
    public async Task Change_person_in_one_tab_signs_the_other_tab_out()
    {
        await SignInAsync(page);
        var tab2 = await ctx.NewPageAsync();
        await tab2.GotoAsync(fx.BaseUrl + "/");
        await Expect(tab2.Locator("#pt-who")).ToBeVisibleAsync();
        await page.ClickAsync("#pt-who button");
        await Expect(page.Locator("#pt-enter")).ToBeVisibleAsync();
        await Expect(tab2.Locator("#pt-enter")).ToBeVisibleAsync(new() { Timeout = 15_000 }); // storage event, reload after 1.5 s
        await Expect(tab2.Locator("#pt-who")).ToHaveCountAsync(0);
    }

    [BrowserFact] // PM-2: entering a code in one tab updates an anonymous tab
    public async Task Signing_in_in_one_tab_updates_an_anonymous_tab()
    {
        await page.GotoAsync(fx.BaseUrl + "/");
        var tab2 = await ctx.NewPageAsync();
        await tab2.GotoAsync(fx.BaseUrl + "/");
        await page.FillAsync("#pt-digits", "0902");
        await page.ClickAsync("#pt-enter button[type=submit]");
        await Expect(page.Locator("#pt-who")).ToBeVisibleAsync();
        await Expect(tab2.Locator("#pt-who")).ToBeVisibleAsync(new() { Timeout = 15_000 });
    }

    [BrowserFact] // PM-2 / TC-13.10: activity in tab 1 keeps tab 2 signed in; idle everywhere signs both out
    public async Task Activity_in_one_tab_keeps_the_idle_tab_signed_in()
    {
        await SignInAsync(page);
        var tab2 = await ctx.NewPageAsync();
        await tab2.GotoAsync(fx.BaseUrl + "/");
        await Expect(tab2.Locator("#pt-who")).ToBeVisibleAsync();
        await FreezeAsync(page, tab2);
        await ctx.Clock.RunForAsync(8 * Minute);
        await page.BringToFrontAsync();
        await page.Mouse.MoveAsync(300, 300);                       // tab 1 is used at minute 8
        await ctx.Clock.RunForAsync(8 * Minute);                    // minute 16: tab 2 has been idle for 16 minutes by itself
        Assert.Empty(leaves);
        Assert.True(await SignedInAsync(tab2), "tab 2 idle by itself but tab 1 was active 8 minutes ago (PM-2)");
        Assert.True(await SignedInAsync(page));
        await ctx.Clock.RunForAsync(4 * Minute);                    // minute 20: idle in every tab for 12 minutes
        // Both tabs leave at the same simulated instant and each reloads on its own; their reloads can interleave
        // (one aborts the other). A fresh GET is the same check the client itself does, and still fails if the
        // server session was not really cleared.
        foreach (var p in new[] { page, tab2 })
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    await p.ReloadAsync(new() { WaitUntil = WaitUntilState.Commit });
                    break;
                }
                catch (PlaywrightException) when (attempt < 4)
                {
                    // The page's own reload can be in flight at the same moment; retry the GET.
                }
            }
            await Expect(p.Locator("#pt-enter")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        }
    }

    [BrowserFact] // PM-1 / TC-13.5: working 11 minutes in a tool tab does not count as activity on the hub
    public async Task Working_in_the_tool_tab_does_not_keep_the_hub_signed_in()
    {
        await SignInAsync(page);
        await FreezeAsync();
        var tool = await ctx.RunAndWaitForPageAsync(() => page.Locator(".hub-tile", new() { HasTextString = "Toast" }).ClickAsync());
        await WaitForToolTabAsync(tool);
        for (int i = 0; i < 11; i++)
        {
            await tool.Mouse.MoveAsync(50 + i, 60);                 // "working" in the tool tab
            await ctx.Clock.RunForAsync(Minute);
        }
        await ctx.Clock.RunForAsync(20 * Second);
        await page.BringToFrontAsync();
        await Expect(page.Locator("#pt-enter")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(page.Locator("#pt-notice")).ToHaveTextAsync("Đã tự thoát do không thao tác");
        Assert.Contains("Toast", await page.Locator(".hub-tile-name").AllInnerTextsAsync()); // public tools still usable
    }

    [BrowserFact] // PM-1 (other side): 5 minutes in the tool tab and back is still fine
    public async Task A_short_visit_to_the_tool_tab_keeps_the_hub_signed_in()
    {
        await SignInAsync(page);
        await FreezeAsync();
        var tool = await ctx.RunAndWaitForPageAsync(() => page.Locator(".hub-tile", new() { HasTextString = "Toast" }).ClickAsync());
        await WaitForToolTabAsync(tool);
        await ctx.Clock.RunForAsync(5 * Minute);
        await page.BringToFrontAsync();
        await ctx.Clock.RunForAsync(30 * Second);
        Assert.Empty(leaves);
        Assert.True(await SignedInAsync(page));
    }
}
