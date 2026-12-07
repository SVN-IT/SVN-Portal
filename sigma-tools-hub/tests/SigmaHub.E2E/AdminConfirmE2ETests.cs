using Microsoft.Playwright;
using SigmaHub.E2E.Infrastructure;
using SigmaHub.Web.Features.Tools;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace SigmaHub.E2E;

/// <summary>
/// T-115 (D26): the shared SweetAlert2 confirm dialog in a real browser, its computed styles, the toast-like row
/// buttons (title + aria-label), Cancel/Escape, delete, and the phone-sized layout.
/// </summary>
[Trait("Category", "E2E")]
public sealed class AdminConfirmE2ETests : IClassFixture<E2EFixture>, IAsyncLifetime
{
    readonly E2EFixture fx;
    IBrowserContext ctx = null!;
    IPage page = null!;
    Tool keepTool = null!, deleteTool = null!;
    int keepId => keepTool.Id;
    int deleteId => deleteTool.Id;

    public AdminConfirmE2ETests(E2EFixture fixture) => fx = fixture;

    public async Task InitializeAsync()
    {
        if (BrowserSupport.SkipReason != null) return;
        fx.ResetViindoo();
        fx.Seed(s =>
        {
            keepTool = s.Add("Giữ lại", "Văn phòng", 1, isPublic: true);
            deleteTool = s.Add("Xoá thử", "Văn phòng", 2, isPublic: true);
        });
        ctx = await fx.NewContextAsync();
        page = await ctx.NewPageAsync();
        await AdminLogin.GoAsync(page, fx.BaseUrl);
    }

    public async Task DisposeAsync()
    {
        if (ctx != null) await ctx.CloseAsync();
    }

    ILocator Row(int id) => page.Locator($"#tl-tbody tr[data-id='{id}']");

    async Task OpenDeleteAsync(int id) => await Row(id).Locator("button[data-action='delete']").ClickAsync();

    // ---- layout / style --------------------------------------------------------------------------------------------

    [BrowserFact] // AC-1: title, colours, spacing, backdrop and default focus
    public async Task Delete_dialog_is_centred_readable_and_uses_bootstrap_buttons()
    {
        await OpenDeleteAsync(deleteId);
        var dialog = page.Locator(".swal2-container .swal2-popup");
        await Expect(dialog).ToBeVisibleAsync();
        await Expect(dialog.Locator(".swal2-title")).ToHaveTextAsync("Xoá tool?");
        await Expect(dialog.Locator(".swal2-html-container")).ToContainTextAsync("Xoá thử");
        await Expect(dialog.Locator(".swal2-icon.swal2-warning")).ToBeVisibleAsync();

        var button = dialog.Locator(".swal2-confirm");
        var cancel = dialog.Locator(".swal2-cancel");
        await Expect(button).ToHaveTextAsync("Xoá");
        await Expect(cancel).ToHaveTextAsync("Huỷ");
        Assert.Contains("btn-danger", await button.GetAttributeAsync("class") ?? "");
        Assert.Contains("btn-label-secondary", await cancel.GetAttributeAsync("class") ?? "");
        Assert.DoesNotContain("me-2", await button.GetAttributeAsync("class") ?? "");
        Assert.True(await page.EvaluateAsync<bool>("() => document.activeElement?.classList.contains('swal2-cancel') === true"),
            "Cancel must be focused by default");

        await page.WaitForTimeoutAsync(250); // the 0.1s backdrop transition must settle before reading computed styles
        var style = await page.EvaluateAsync<Dictionary<string, string>>(@"() => {
            const title = document.querySelector('.swal2-title');
            const popup = document.querySelector('.swal2-popup');
            const t = getComputedStyle(title);
            const confirm = document.querySelector('.swal2-confirm');
            const cancel = document.querySelector('.swal2-cancel');
            const b = getComputedStyle(confirm);
            const c = getComputedStyle(cancel);
            const back = document.querySelector('.swal2-backdrop-show');
            const mid = e => e.getBoundingClientRect().left + e.getBoundingClientRect().width / 2;
            return {
                fontSize: t.fontSize, weight: t.fontWeight, color: t.color, bodyColor: getComputedStyle(document.body).color,
                left: t.marginInlineStart, right: t.marginInlineEnd,
                titleMid: String(Math.round(mid(title))), popupMid: String(Math.round(mid(popup))),
                gap: String(Math.round(cancel.getBoundingClientRect().left - confirm.getBoundingClientRect().right)),
                backdrop: back ? getComputedStyle(back).backgroundColor : ''
            };
        }");
        Assert.Equal("24px", style["fontSize"]);                       // 1.5rem, not Vuexy's 38px
        Assert.Equal("600", style["weight"]);
        Assert.NotEqual(style["bodyColor"], style["color"]);           // heading colour, not muted body colour
        Assert.Equal(style["left"], style["right"]);                   // margin-inline: auto on both sides
        Assert.InRange(Math.Abs(int.Parse(style["titleMid"]) - int.Parse(style["popupMid"])), 0, 2); // centred
        Assert.InRange(int.Parse(style["gap"]), 4, 32);                // one gap, not doubled by me-2
        Assert.Contains("0.4", style["backdrop"]);                     // 40% black overlay

        var box = await dialog.BoundingBoxAsync();
        Assert.NotNull(box);
        Assert.InRange(box!.X, 0, 1280);
        Assert.True(box.X + box.Width <= 1281);
    }

    [BrowserFact] // AC-2: Escape and Cancel leave the tool alone
    public async Task Escape_and_cancel_close_the_dialog_without_deleting()
    {
        await OpenDeleteAsync(deleteId);
        await page.Keyboard.PressAsync("Escape");
        await Expect(page.Locator(".swal2-container")).ToBeHiddenAsync();
        await Expect(Row(deleteId)).ToBeVisibleAsync();

        await OpenDeleteAsync(deleteId);
        await page.Locator(".swal2-cancel").ClickAsync();
        await Expect(page.Locator(".swal2-container")).ToBeHiddenAsync();
        await Expect(Row(deleteId)).ToBeVisibleAsync();
        await Expect(page.Locator("#tl-summary")).ToContainTextAsync("2 tool");
    }

    [BrowserFact] // AC-2: confirming deletes only that tool
    public async Task Confirming_deletes_the_tool_and_updates_the_list()
    {
        await OpenDeleteAsync(deleteId);
        await page.Locator(".swal2-confirm").ClickAsync();
        await Expect(Row(deleteId)).ToHaveCountAsync(0);
        await Expect(Row(keepId)).ToBeVisibleAsync();
        await Expect(page.Locator("#tl-summary")).ToContainTextAsync("1 tool");
    }

    // ---- row actions ------------------------------------------------------------------------------------------------

    [BrowserFact] // D26: toast label-template buttons with tooltip and aria-label
    public async Task Row_actions_have_tinted_buttons_and_accessible_names()
    {
        var row = Row(deleteId);
        await Expect(row.Locator("button[data-action]")).ToHaveCountAsync(4);
        foreach (var (action, tone, label) in new[]
        {
            ("access", "btn-label-warning", "Phân quyền"),
            ("edit", "btn-label-primary", "Sửa"),
            ("duplicate", "btn-label-info", "Nhân bản"),
            ("delete", "btn-label-danger", "Xoá"),
        })
        {
            var b = row.Locator($"button[data-action='{action}']");
            string classes = await b.GetAttributeAsync("class") ?? "";
            Assert.Contains("btn-sm", classes);
            Assert.Contains("btn-icon", classes);
            Assert.Contains(tone, classes);
            await Expect(b).ToHaveAttributeAsync("title", label);
            await Expect(b).ToHaveAttributeAsync("aria-label", label);
            Assert.Contains("ti tabler-", await b.Locator("i").GetAttributeAsync("class") ?? "");
        }
        await Expect(page.Locator("th .visually-hidden")).ToHaveTextAsync("Chức năng");
    }

    [BrowserFact] // D26: the confirmation popup fits a phone screen
    public async Task Dialog_fits_a_phone_screen()
    {
        await page.SetViewportSizeAsync(390, 844);
        await OpenDeleteAsync(deleteId);
        await Expect(page.Locator(".swal2-popup")).ToBeVisibleAsync();
        var box = await page.Locator(".swal2-popup").BoundingBoxAsync();
        Assert.NotNull(box);
        Assert.True(box!.X >= 0 && box.X + box.Width <= 391, $"popup overflows horizontally: {box.X}+{box.Width}");
        Assert.True(box.Y >= 0 && box.Y + box.Height <= 845, $"popup overflows vertically: {box.Y}+{box.Height}");
    }
}
