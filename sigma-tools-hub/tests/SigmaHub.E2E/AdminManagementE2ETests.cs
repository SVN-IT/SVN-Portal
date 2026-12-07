using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using SigmaHub.E2E.Infrastructure;
using SigmaHub.Web.Data;
using SigmaHub.Web.Features.Admins;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace SigmaHub.E2E;

/// <summary>
/// T-109 / AC-33..AC-36 / AC-39 in a real browser: add via the modal (Viindoo lookup), reset, delete with the shared
/// confirmation, read-only super admin and self rows, one row per shadowed code, session invalidation, VI/EN text.
/// The super admin reaches the app only through environment variables; the Viindoo directory is the read-only stub.
/// </summary>
[Trait("Category", "E2E")]
public sealed class AdminManagementE2ETests : IClassFixture<E2EFixture>, IAsyncLifetime
{
    readonly E2EFixture fx;
    IBrowserContext ctx = null!;
    IPage page = null!;

    public AdminManagementE2ETests(E2EFixture fixture) => fx = fixture;

    public async Task InitializeAsync()
    {
        if (BrowserSupport.SkipReason != null) return;
        fx.ResetViindoo();
        // The outage test leaves a cached "Viindoo unavailable" result that lives for an hour; clear it so no test
        // inherits that state and every lookup sees the freshly reset stub.
        ClearViindooCache();
        SeedAdmins(("SVN0902", "Admin Có Sẵn", "seed-pass-902"));
        ctx = await fx.NewContextAsync();
        page = await ctx.NewPageAsync();
        await AdminLogin.GoAsync(page, fx.BaseUrl);
        await page.GotoAsync(fx.BaseUrl + "/admin/accounts");
        await Expect(page.Locator("#adm-tbody tr")).ToHaveCountAsync(2);
    }

    public async Task DisposeAsync()
    {
        if (ctx != null) await ctx.CloseAsync();
    }

    ILocator Row(string code) => page.Locator($"#adm-tbody tr[data-code='{code}']");

    void SeedAdmins(params (string Code, string Name, string Password)[] admins)
    {
        using var scope = fx.Host.AppServices.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HubDbContext>();
        db.Admins.RemoveRange(db.Admins.ToList());
        db.SaveChanges();
        foreach (var (code, name, password) in admins)
        {
            var row = new HubAdmin
            {
                EmployeeCode = code,
                Name = name,
                CreatedAt = HubClock.Now,
                CreatedBy = TestSuperAdmin.Code,
                PasswordChangedAt = HubClock.Now,
            };
            row.PasswordHash = new PasswordHasher<HubAdmin>().HashPassword(row, password);
            db.Admins.Add(row);
        }
        db.SaveChanges();
    }

    void ClearViindooCache() => ((MemoryCache)fx.Host.AppServices.GetRequiredService<IMemoryCache>()).Compact(1.0);

    async Task<IBrowserContext> SignInAsync(string code, string password)
    {
        var context = await fx.NewContextAsync();
        var p = await context.NewPageAsync();
        await p.GotoAsync(fx.BaseUrl + "/admin/account/login");
        await p.FillAsync("#ac-code", code);
        await p.FillAsync("#ac-password", password);
        await p.Locator("form:has(#ac-code) button.btn-primary").ClickAsync();
        await Expect(p.Locator("#tl-page")).ToBeVisibleAsync();
        return context;
    }

    async Task OpenAddAsync()
    {
        await page.ClickAsync("#adm-add");
        await Expect(page.Locator("#adm-add-modal")).ToBeVisibleAsync();
    }

    async Task AddAsync(string digits, string password, string confirm)
    {
        await OpenAddAsync();
        await page.FillAsync("#adm-code", digits);
        await page.FillAsync("#adm-password", password);
        await page.FillAsync("#adm-confirm", confirm);
        await page.ClickAsync("#adm-add-save");
    }

    // ---- list (AC-35, AC-36, AC-39, D11) -----------------------------------------------------------------------------

    [BrowserFact] // TC-36.3, TC-35.2, TC-39.2: super admin and self are read-only; DB admin has both actions
    public async Task Super_admin_and_self_rows_have_no_actions_and_db_admin_has_both()
    {
        var codes = await page.Locator("#adm-tbody tr").EvaluateAllAsync<string[]>("els => els.map(e => e.getAttribute('data-code'))");
        Assert.Equal(new[] { "SVN0001", "SVN0902" }, codes);
        var superRow = Row("SVN0001");
        await Expect(superRow).ToContainTextAsync("Super admin (config)");
        await Expect(superRow).ToContainTextAsync("Bạn");
        await Expect(superRow.Locator("button[data-action]")).ToHaveCountAsync(0);
        await Expect(Row("SVN0902")).ToContainTextAsync("Admin");
        await Expect(Row("SVN0902").Locator("button[data-action=reset]")).ToHaveCountAsync(1);
        await Expect(Row("SVN0902").Locator("button[data-action=delete]")).ToHaveCountAsync(1);
        await Expect(superRow.Locator("[data-flag=orphan]")).ToHaveCountAsync(0);
    }

    [BrowserFact] // TC-39.2/39.3: a DB record shadowed by config shows as one super-admin row and cannot be added again
    public async Task Shadowed_super_admin_record_is_hidden_and_its_code_cannot_be_added()
    {
        SeedAdmins(("SVN0001", "Bản ghi DB bị che", "shadow-db-pass"), ("SVN0902", "Admin Có Sẵn", "seed-pass-902"));
        await page.ReloadAsync();
        await Expect(page.Locator("#adm-tbody tr")).ToHaveCountAsync(2);
        var codes = await page.Locator("#adm-tbody tr").EvaluateAllAsync<string[]>("els => els.map(e => e.getAttribute('data-code'))");
        Assert.Single(codes, c => c == "SVN0001");
        await Expect(Row("SVN0001").Locator("button[data-action]")).ToHaveCountAsync(0);

        await AddAsync("0001", "shadow-db-pass", "shadow-db-pass");
        await Expect(page.Locator(".notyf__toast").Last).ToContainTextAsync("là super admin");
        await Expect(page.Locator("#adm-tbody tr")).ToHaveCountAsync(2);
    }

    // ---- add (AC-33) ------------------------------------------------------------------------------------------------

    [BrowserFact] // TC-33.1..33.3: live Viindoo lookup, add from the browser, hashed password, new admin can sign in
    public async Task Adding_an_active_employee_creates_a_hashed_admin_who_can_sign_in()
    {
        SeedAdmins();
        await page.ReloadAsync();
        await OpenAddAsync();
        await page.FillAsync("#adm-code", "0903");
        await Expect(page.Locator("#adm-code-info")).ToHaveClassAsync(new Regex("text-success"));
        await Expect(page.Locator("#adm-code-info")).ToHaveTextAsync("Trần Thị Bình");
        await page.FillAsync("#adm-password", "fresh-pass-903");
        await page.FillAsync("#adm-confirm", "fresh-pass-903");
        await page.ClickAsync("#adm-add-save");
        await Expect(page.Locator("#adm-add-modal")).ToBeHiddenAsync();
        await Expect(Row("SVN0903")).ToContainTextAsync("Trần Thị Bình");

        using (var scope = fx.Host.AppServices.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HubDbContext>();
            var saved = await db.Admins.SingleAsync(a => a.EmployeeCode == "SVN0903");
            Assert.StartsWith("AQAAAA", saved.PasswordHash);
            Assert.DoesNotContain("fresh-pass-903", saved.PasswordHash);
            Assert.Equal("SVN0001", saved.CreatedBy);
        }

        await using var other = await SignInAsync("SVN0903", "fresh-pass-903");
        await Expect(other.Pages[0].Locator("#tl-page")).ToBeVisibleAsync();
    }

    [BrowserFact] // TC-33.4..33.7, 39.3: unknown code, existing admin, bad password format and short password are refused
    public async Task Invalid_adds_are_refused_and_leave_the_list_unchanged()
    {
        await AddAsync("0199", "valid-pass-99", "valid-pass-99");                 // not on Viindoo
        await Expect(page.Locator(".notyf__toast").Last).ToContainTextAsync("không tồn tại");
        await page.FillAsync("#adm-code", "0902");
        await page.ClickAsync("#adm-add-save");                                    // already a DB admin
        await Expect(page.Locator(".notyf__toast").Last).ToContainTextAsync("đã là admin");
        await page.FillAsync("#adm-code", "0903");
        await page.FillAsync("#adm-password", "short");
        await page.FillAsync("#adm-confirm", "short");
        await page.ClickAsync("#adm-add-save");                                    // client-side: < 8 chars
        await Expect(page.Locator("#adm-password")).ToHaveClassAsync(new Regex("is-invalid"));
        await Expect(page.Locator("#adm-add-modal")).ToBeVisibleAsync();
        await page.FillAsync("#adm-password", "valid-pass-93");
        await page.FillAsync("#adm-confirm", "different-pass");
        await page.ClickAsync("#adm-add-save");                                    // client-side: mismatch
        await Expect(page.Locator("#adm-confirm")).ToHaveClassAsync(new Regex("is-invalid"));
        await Expect(page.Locator("#adm-tbody tr")).ToHaveCountAsync(2);
    }

    [BrowserFact] // TC-33.8: Viindoo outage is visible and adding is refused instead of trusting a stale directory
    public async Task Viindoo_outage_warns_and_blocks_adding()
    {
        ClearViindooCache();
        fx.Host.Viindoo.Failing = true;
        await page.ReloadAsync();
        await Expect(page.Locator("#adm-viindoo-warning")).ToBeVisibleAsync();
        await AddAsync("0903", "valid-pass-93", "valid-pass-93");
        await Expect(page.Locator(".notyf__toast").Last).ToContainTextAsync("Không kiểm tra được Viindoo");
        await Expect(Row("SVN0903")).ToHaveCountAsync(0);
    }

    // ---- delete and reset (AC-34, AC-35) -----------------------------------------------------------------------------

    [BrowserFact] // TC-34.2/34.6: cancel keeps the admin and their open session; confirm ends the open session
    public async Task Confirm_dialog_cancels_safely_and_delete_ends_the_victims_session()
    {
        await using var victim = await SignInAsync("SVN0902", "seed-pass-902");
        await Expect(victim.Pages[0].Locator("#tl-page")).ToBeVisibleAsync();

        await Row("SVN0902").Locator("button[data-action=delete]").ClickAsync();
        var dialog = page.Locator(".swal2-popup");
        await Expect(dialog).ToBeVisibleAsync();
        await Expect(dialog).ToContainTextAsync("Xoá admin?");
        await dialog.Locator(".swal2-cancel").ClickAsync();
        await Expect(Row("SVN0902")).ToHaveCountAsync(1);
        await victim.Pages[0].ReloadAsync();
        await Expect(victim.Pages[0].Locator("#tl-page")).ToBeVisibleAsync();

        await Row("SVN0902").Locator("button[data-action=delete]").ClickAsync();
        await Expect(dialog).ToBeVisibleAsync();
        await dialog.Locator(".swal2-confirm").ClickAsync();
        await Expect(Row("SVN0902")).ToHaveCountAsync(0);
        await victim.Pages[0].ReloadAsync();
        await Expect(victim.Pages[0].Locator("#ac-code")).ToBeVisibleAsync();
    }

    [BrowserFact] // TC-33.10: resetting from the UI invalidates the old cookie and the old password
    public async Task Resetting_password_in_the_ui_ends_the_old_session()
    {
        await using var victim = await SignInAsync("SVN0902", "seed-pass-902");
        await Row("SVN0902").Locator("button[data-action=reset]").ClickAsync();
        var modal = page.Locator("#adm-reset-modal");
        await Expect(modal).ToBeVisibleAsync();
        await Expect(modal.Locator("#adm-reset-who")).ToContainTextAsync("SVN0902");
        // The list (and therefore the reset dialog) shows the live Viindoo name when Viindoo can be read.
        await Expect(modal.Locator("#adm-reset-who")).ToContainTextAsync("Nguyễn Văn An");
        await modal.Locator("#adm-reset-password").FillAsync("new-pass-902");
        await modal.Locator("#adm-reset-confirm").FillAsync("new-pass-902");
        await modal.Locator("#adm-reset-save").ClickAsync();
        await Expect(modal).ToBeHiddenAsync();
        await Expect(page.Locator(".notyf__toast").Last).ToContainTextAsync("Đã đặt lại mật khẩu");

        await victim.Pages[0].ReloadAsync();
        await Expect(victim.Pages[0].Locator("#ac-code")).ToBeVisibleAsync();
        await using var fresh = await SignInAsync("SVN0902", "new-pass-902");
        await Expect(fresh.Pages[0].Locator("#tl-page")).ToBeVisibleAsync();
    }

    // ---- localization (ADR-006) --------------------------------------------------------------------------------------

    [BrowserFact] // page, modal and the shared confirm dialog all follow the culture cookie
    public async Task Admin_screen_and_dialogs_are_localized()
    {
        await page.Locator(".hub-lang button[value=en]").ClickAsync();
        await Expect(page.Locator("html")).ToHaveAttributeAsync("lang", "en");
        await Expect(page.Locator("h4.card-title")).ToHaveTextAsync("Admins");
        await Expect(Row("SVN0001")).ToContainTextAsync("Super admin (config)");
        await Expect(Row("SVN0001")).ToContainTextAsync("You");
        await page.ClickAsync("#adm-add");
        await Expect(page.Locator("#adm-add-title")).ToHaveTextAsync("Add admin");
        await page.Locator("#adm-add-modal button.btn-label-secondary").ClickAsync();

        await Row("SVN0902").Locator("button[data-action=delete]").ClickAsync();
        await Expect(page.Locator(".swal2-popup")).ToContainTextAsync("Remove admin?");
        await Expect(page.Locator(".swal2-cancel")).ToHaveTextAsync("Cancel");
    }
}
