using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SigmaHub.Web.Data;
using SigmaHub.Web.Features.Account;
using SigmaHub.Web.Features.Admins;

namespace SigmaHub.Tests;

/// <summary>
/// Admin login end to end (ADR-004): super admin from config, DB admins with hash, Viindoo G5 rules (AC-46..48),
/// throttle (AC-19), logout, password change and session invalidation (AC-34, AC-37, AC-38, AC-39).
/// The admin cookie reads HubClock, so this runs in the HubClock collection.
/// </summary>
[Collection(HubClockCollection.Name)]
public sealed class AdminAuthTests : IClassFixture<HubFactory>, IDisposable
{
    const string DbCode = "SVN0910";
    const string DbPassword = "db-pass-0910";
    const string GoneCode = "SVN0911";     // DB admin no longer active on Viindoo
    const string BothCode = "SVN0912";     // in config and in DB (AC-39)
    const string BothConfigPassword = "config-pass-12";
    const string BothDbPassword = "db-pass-0912";

    readonly HubFactory factory;
    readonly ViindooStub stub = new ViindooStub()
        .Tag(1, DbCode).Tag(2, BothCode).Tag(3, "SVN0001")
        .Employee(1, "Admin DB", [1]).Employee(2, "Vừa config vừa DB", [2]).Employee(3, "NV thường", [3]);
    readonly WebApplicationFactory<Program> app;
    readonly IDisposable clock;
    DateTimeOffset now = DateTimeOffset.UtcNow;

    public AdminAuthTests(HubFactory factory)
    {
        this.factory = factory;
        clock = HubClock.Freeze(() => now);
        app = stub.Use(factory, b =>
        {
            b.UseSetting("Hub:SuperAdmins:1:EmployeeCode", BothCode);
            b.UseSetting("Hub:SuperAdmins:1:Password", BothConfigPassword);
            // T-101 finding 4: an empty entry must never log anyone in
            b.UseSetting("Hub:SuperAdmins:2:EmployeeCode", "");
            b.UseSetting("Hub:SuperAdmins:2:Password", "");
        });
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HubDbContext>();
        db.Admins.RemoveRange(db.Admins);
        db.SaveChanges();
        AddAdmin(db, DbCode, DbPassword);
        AddAdmin(db, GoneCode, "gone-pass-11");
        AddAdmin(db, BothCode, BothDbPassword);
        db.SaveChanges();
    }

    public void Dispose()
    {
        app.Dispose();
        clock.Dispose();
    }

    static void AddAdmin(HubDbContext db, string code, string password)
    {
        var admin = new HubAdmin { EmployeeCode = code, Name = "Admin " + code, CreatedAt = HubClock.Now, CreatedBy = "test", PasswordChangedAt = HubClock.Now };
        admin.PasswordHash = new PasswordHasher<HubAdmin>().HashPassword(admin, password);
        db.Admins.Add(admin);
    }

    HttpClient Client() => app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    static async Task<HttpResponseMessage> PostFormAsync(HttpClient client, string tokenPage, string url, Dictionary<string, string> form)
    {
        string token = HubFactory.Token(await client.GetStringAsync(tokenPage));
        form["__RequestVerificationToken"] = token;
        return await client.PostAsync(url, new FormUrlEncodedContent(form));
    }

    static Task<HttpResponseMessage> LoginAsync(HttpClient client, string code, string password, string? returnUrl = null)
    {
        var form = new Dictionary<string, string> { ["employeeCode"] = code, ["password"] = password };
        if (returnUrl != null)
            form["returnUrl"] = returnUrl;
        return PostFormAsync(client, "/admin/account/login", "/admin/account/login", form);
    }

    static async Task<bool> IsAdminAsync(HttpClient client)
    {
        var res = await client.GetAsync("/admin");
        return res.StatusCode == HttpStatusCode.Redirect && res.Headers.Location?.OriginalString == "/admin/tools";
    }

    static async Task AssertRejectedAsync(HttpResponseMessage res, string? message = null)
    {
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains(message ?? Res.Vi(AccountController.InvalidMessage), await res.Content.ReadAsStringAsync());
    }

    void ClearViindooCache() => ((MemoryCache)app.Services.GetRequiredService<IMemoryCache>()).Compact(1.0);

    // ---- AC-16 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Admin_pages_require_login()
    {
        var res = await Client().GetAsync("/admin");
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.StartsWith("/admin/account/login?ReturnUrl=%2Fadmin", res.Headers.Location?.PathAndQuery);

        var xhr = new HttpRequestMessage(HttpMethod.Get, "/admin/account/password");
        xhr.Headers.Add("X-Requested-With", "XMLHttpRequest");
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client().SendAsync(xhr)).StatusCode);
    }

    // ---- AC-17, AC-18, AC-48 -----------------------------------------------------------------------------------

    [Fact]
    public async Task Super_admin_logs_in_with_config_password()
    {
        var client = Client();
        var res = await LoginAsync(client, HubFactory.SuperCode, HubFactory.SuperPassword);
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal("/admin", res.Headers.Location?.OriginalString);
        Assert.True(await IsAdminAsync(client));
        // Separate from the employee cookie
        Assert.DoesNotContain(res.Headers.GetValues("Set-Cookie"), c => c.StartsWith("HubEmployee="));
    }

    [Fact]
    public async Task Super_admin_logs_in_even_when_viindoo_is_down_or_does_not_know_the_code()
    {
        // SVN0901 is not on the Viindoo stub at all (AC-48)
        Assert.True(await IsAdminAfterLoginAsync(HubFactory.SuperCode, HubFactory.SuperPassword));
        stub.Failing = true;
        ClearViindooCache();
        Assert.True(await IsAdminAfterLoginAsync(HubFactory.SuperCode, HubFactory.SuperPassword));
    }

    [Theory]
    [InlineData(HubFactory.SuperCode, "wrong-password")]
    [InlineData("SVN0999", "whatever-pass")]       // not an admin
    [InlineData(DbCode, "wrong-password")]
    [InlineData("", "")]
    [InlineData("SVN0905", "")]                    // empty config entry / empty password
    public async Task Wrong_code_or_password_gives_one_message(string code, string password)
    {
        var client = Client();
        await AssertRejectedAsync(await LoginAsync(client, code, password));
        Assert.False(await IsAdminAsync(client));
    }

    [Fact]
    public async Task Code_input_accepts_digits_or_lowercase_prefix()
    {
        Assert.True(await IsAdminAfterLoginAsync("0901", HubFactory.SuperPassword));
        Assert.True(await IsAdminAfterLoginAsync("svn 0910", DbPassword));
    }

    // ---- DB admins, G5 -------------------------------------------------------------------------------------------

    [Fact]
    public async Task Db_admin_logs_in_with_hashed_password()
    {
        Assert.True(await IsAdminAfterLoginAsync(DbCode, DbPassword));
        using var scope = app.Services.CreateScope();
        var admin = await scope.ServiceProvider.GetRequiredService<HubDbContext>().Admins.SingleAsync(a => a.EmployeeCode == DbCode);
        Assert.DoesNotContain(DbPassword, admin.PasswordHash);
        Assert.StartsWith("AQAAAA", admin.PasswordHash); // ASP.NET Core Identity v3 format (PBKDF2)
    }

    [Fact]
    public async Task Db_admin_no_longer_on_viindoo_is_rejected_and_kept_in_db()
    {
        var client = Client();
        await AssertRejectedAsync(await LoginAsync(client, GoneCode, "gone-pass-11"));
        using var scope = app.Services.CreateScope();
        Assert.True(await scope.ServiceProvider.GetRequiredService<HubDbContext>().Admins.AnyAsync(a => a.EmployeeCode == GoneCode));
    }

    [Fact]
    public async Task Db_admin_logs_in_when_viindoo_cannot_be_read()
    {
        stub.Failing = true;
        ClearViindooCache();
        Assert.True(await IsAdminAfterLoginAsync(GoneCode, "gone-pass-11"));
    }

    [Fact]
    public async Task Config_password_wins_over_db_for_same_code()
    {
        var client = Client();
        await AssertRejectedAsync(await LoginAsync(client, BothCode, BothDbPassword));
        Assert.True(await IsAdminAfterLoginAsync(BothCode, BothConfigPassword));
    }

    // ---- AC-19 throttle ----------------------------------------------------------------------------------------

    [Fact]
    public async Task Five_wrong_passwords_lock_that_code_for_five_minutes()
    {
        var client = Client();
        for (int i = 0; i < 5; i++)
            await AssertRejectedAsync(await LoginAsync(client, DbCode, "wrong-" + i));

        // Even the right password is refused while locked
        await AssertRejectedAsync(await LoginAsync(client, DbCode, DbPassword), Res.Vi(AccountController.ThrottledMessage));
        // Another code from the same IP is not locked (key is IP + code)
        Assert.True(await IsAdminAfterLoginAsync(HubFactory.SuperCode, HubFactory.SuperPassword));

        now = now.AddMinutes(5).AddSeconds(1);
        Assert.True(await IsAdminAfterLoginAsync(DbCode, DbPassword));
    }

    [Fact]
    public async Task Malformed_codes_share_one_throttle_key_per_ip()
    {
        // Review T-106 finding 5: garbage codes do not each create their own cache entry
        var client = Client();
        for (int i = 0; i < AdminAuth.Policy.MaxFailures; i++)
            await AssertRejectedAsync(await LoginAsync(client, "garbage-" + i, "x"));
        await AssertRejectedAsync(await LoginAsync(client, "other-garbage", "x"), Res.Vi(AccountController.ThrottledMessage));
        // Valid codes keep their own budget
        Assert.True(await IsAdminAfterLoginAsync(DbCode, DbPassword));
    }

    [Fact]
    public async Task Successful_login_resets_the_counter()
    {
        var client = Client();
        for (int i = 0; i < 4; i++)
            await LoginAsync(client, DbCode, "wrong-" + i);
        Assert.True(await IsAdminAfterLoginAsync(DbCode, DbPassword));
        for (int i = 0; i < 4; i++)
            await LoginAsync(Client(), DbCode, "wrong-again-" + i);
        Assert.True(await IsAdminAfterLoginAsync(DbCode, DbPassword));
    }

    // ---- AC-45 logout, session lifetime --------------------------------------------------------------------------

    [Fact]
    public async Task Logout_clears_session()
    {
        var client = Client();
        await LoginAsync(client, DbCode, DbPassword);
        var res = await PostFormAsync(client, "/admin/account/password", "/admin/account/logout", []);
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal("/admin/account/login", res.Headers.Location?.OriginalString);
        Assert.False(await IsAdminAsync(client));
    }

    [Fact]
    public async Task Session_expires_after_eight_idle_hours()
    {
        var client = Client();
        await LoginAsync(client, HubFactory.SuperCode, HubFactory.SuperPassword);
        now = now.AddHours(7);
        Assert.True(await IsAdminAsync(client));
        now = now.AddHours(8).AddMinutes(1);
        Assert.False(await IsAdminAsync(client));
    }

    // ---- AC-34 session invalidation ------------------------------------------------------------------------------

    [Fact]
    public async Task Deleted_db_admin_is_signed_out_on_next_request()
    {
        var client = Client();
        await LoginAsync(client, DbCode, DbPassword);
        Assert.True(await IsAdminAsync(client));
        using (var scope = app.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<HubDbContext>().Admins.Where(a => a.EmployeeCode == DbCode).ExecuteDeleteAsync();
        Assert.False(await IsAdminAsync(client));
        await AssertRejectedAsync(await LoginAsync(Client(), DbCode, DbPassword));
    }

    [Fact]
    public async Task Db_admin_leaving_viindoo_is_signed_out_on_next_request()
    {
        // Review T-106 finding 2
        var client = Client();
        await LoginAsync(client, DbCode, DbPassword);
        Assert.True(await IsAdminAsync(client));
        var removed = stub.Employees.Single(e => e["id"]!.GetValue<int>() == 1);
        stub.Employees.Remove(removed);
        try
        {
            ClearViindooCache();
            Assert.False(await IsAdminAsync(client));
            using var scope = app.Services.CreateScope();
            Assert.True(await scope.ServiceProvider.GetRequiredService<HubDbContext>().Admins.AnyAsync(a => a.EmployeeCode == DbCode));
        }
        finally
        {
            stub.Employees.Add(removed);
            ClearViindooCache();
        }
    }

    [Fact]
    public async Task Db_admin_session_survives_when_viindoo_cannot_be_read()
    {
        var client = Client();
        await LoginAsync(client, DbCode, DbPassword);
        stub.Failing = true;
        ClearViindooCache();
        Assert.True(await IsAdminAsync(client));
        Assert.True(await IsAdminAsync(client));
    }

    [Fact]
    public async Task Super_admin_removed_from_config_is_signed_out_without_restart()
    {
        // Own app instance: this test edits configuration.
        using var own = stub.Use(factory);
        var client = own.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await LoginAsync(client, HubFactory.SuperCode, HubFactory.SuperPassword);
        Assert.True(await IsAdminAsync(client));

        // Simulates editing appsettings on the server: a later source overrides the password and raises a change token,
        // like a reloaded JSON file does. IOptionsMonitor must pick it up without restarting.
        var config = own.Services.GetRequiredService<IConfiguration>();
        ((IConfigurationBuilder)config).AddInMemoryCollection(new Dictionary<string, string?> { ["Hub:SuperAdmins:0:Password"] = "" });
        var monitor = own.Services.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<SuperAdminOptions>>();
        Assert.Equal("", config["Hub:SuperAdmins:0:Password"]);
        Assert.DoesNotContain(HubFactory.SuperCode, monitor.CurrentValue.ValidEntries().Keys);
        Assert.False(await IsAdminAsync(client));
    }

    [Fact]
    public async Task Super_admin_password_changed_in_config_signs_out_old_sessions()
    {
        // Review T-106 finding 1: a leaked super admin password is fixed by editing config; old sessions must die.
        using var own = stub.Use(factory);
        var client = own.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await LoginAsync(client, HubFactory.SuperCode, HubFactory.SuperPassword);
        Assert.True(await IsAdminAsync(client));

        var config = own.Services.GetRequiredService<IConfiguration>();
        ((IConfigurationBuilder)config).AddInMemoryCollection(new Dictionary<string, string?> { ["Hub:SuperAdmins:0:Password"] = "rotated-super-pass" });
        Assert.False(await IsAdminAsync(client));

        var fresh = own.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await AssertRejectedAsync(await LoginAsync(fresh, HubFactory.SuperCode, HubFactory.SuperPassword));
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(fresh, HubFactory.SuperCode, "rotated-super-pass")).StatusCode);
        Assert.True(await IsAdminAsync(fresh));
    }

    [Fact]
    public void Super_stamp_is_a_short_digest_not_the_password()
    {
        string stamp = AdminAuth.SuperStamp(HubFactory.SuperPassword);
        Assert.Equal(16, stamp.Length);
        Assert.DoesNotContain(HubFactory.SuperPassword, stamp);
        Assert.Equal(stamp, AdminAuth.SuperStamp(HubFactory.SuperPassword));
        Assert.NotEqual(stamp, AdminAuth.SuperStamp(HubFactory.SuperPassword + "x"));
    }

    // ---- AC-37, AC-38 password change ----------------------------------------------------------------------------

    static Task<HttpResponseMessage> ChangePasswordAsync(HttpClient client, string current, string next, string? confirm = null) =>
        PostFormAsync(client, "/admin/account/password", "/admin/account/password", new()
        {
            ["currentPassword"] = current,
            ["newPassword"] = next,
            ["confirmPassword"] = confirm ?? next,
        });

    [Fact]
    public async Task Db_admin_changes_password_and_other_sessions_are_signed_out()
    {
        var mine = Client();
        var other = Client();
        await LoginAsync(mine, DbCode, DbPassword);
        await LoginAsync(other, DbCode, DbPassword);

        var res = await ChangePasswordAsync(mine, DbPassword, "new-pass-0910");
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);

        Assert.True(await IsAdminAsync(mine));      // this session got the new stamp
        Assert.False(await IsAdminAsync(other));    // the other one is kicked (stamp changed)
        await AssertRejectedAsync(await LoginAsync(Client(), DbCode, DbPassword));
        Assert.True(await IsAdminAfterLoginAsync(DbCode, "new-pass-0910"));
    }

    [Theory]
    [InlineData("wrong-current", "new-pass-0910", null, "Mật khẩu hiện tại không đúng.")]
    [InlineData(DbPassword, "short", null, "ít nhất 8 ký tự")]
    [InlineData(DbPassword, "new-pass-0910", "different-0910", "không khớp")]
    public async Task Password_change_errors(string current, string next, string? confirm, string message)
    {
        var client = Client();
        await LoginAsync(client, DbCode, DbPassword);
        var res = await ChangePasswordAsync(client, current, next, confirm);
        await AssertRejectedAsync(res, message);
        Assert.True(await IsAdminAfterLoginAsync(DbCode, DbPassword));
    }

    [Fact]
    public async Task Wrong_current_password_is_throttled_on_change_password()
    {
        // Review T-106 finding 3
        var client = Client();
        await LoginAsync(client, DbCode, DbPassword);
        for (int i = 0; i < AdminAuth.Policy.MaxFailures; i++)
            await AssertRejectedAsync(await ChangePasswordAsync(client, "guess-" + i, "new-pass-0910"), "Mật khẩu hiện tại không đúng.");

        // Locked: even the right current password is refused, and the password did not change
        await AssertRejectedAsync(await ChangePasswordAsync(client, DbPassword, "new-pass-0910"), Res.Vi(AccountController.ThrottledMessage));
        // Same (IP, code) budget as the login form
        await AssertRejectedAsync(await LoginAsync(Client(), DbCode, DbPassword), Res.Vi(AccountController.ThrottledMessage));

        now = now.AddMinutes(5).AddSeconds(1);
        Assert.True(await IsAdminAfterLoginAsync(DbCode, DbPassword));
    }

    [Fact]
    public async Task Super_admin_cannot_change_password_in_ui()
    {
        var client = Client();
        await LoginAsync(client, HubFactory.SuperCode, HubFactory.SuperPassword);
        string page = await client.GetStringAsync("/admin/account/password");
        Assert.Contains("id=\"ac-super-note\"", page);
        Assert.DoesNotContain("id=\"ac-password-form\"", page);

        // Posting directly is refused too, and the config password keeps working
        var res = await PostFormAsync(client, "/admin/account/password", "/admin/account/password", new()
        {
            ["currentPassword"] = HubFactory.SuperPassword,
            ["newPassword"] = "new-super-pass",
            ["confirmPassword"] = "new-super-pass",
        });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.True(await IsAdminAfterLoginAsync(HubFactory.SuperCode, HubFactory.SuperPassword));
    }

    // ---- misc --------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("/admin/account/password", "/admin/account/password")]
    [InlineData("https://evil.example/", "/admin")]
    [InlineData("//evil.example/", "/admin")]
    public async Task Return_url_must_be_local(string returnUrl, string expected)
    {
        var res = await LoginAsync(Client(), DbCode, DbPassword, returnUrl);
        Assert.Equal(expected, res.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Login_requires_antiforgery_token()
    {
        var res = await Client().PostAsync("/admin/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["employeeCode"] = HubFactory.SuperCode,
            ["password"] = HubFactory.SuperPassword,
        }));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Layout_shows_admin_name_and_logout_after_login()
    {
        var client = Client();
        await LoginAsync(client, DbCode, DbPassword);
        string html = await client.GetStringAsync("/admin/account/password");
        Assert.Contains("Admin DB", html);
        Assert.Matches(new Regex("action=\"/admin/account/logout\""), html);
        Assert.DoesNotContain(DbPassword, html);
    }

    async Task<bool> IsAdminAfterLoginAsync(string code, string password)
    {
        var client = Client();
        var res = await LoginAsync(client, code, password);
        return res.StatusCode == HttpStatusCode.Redirect && await IsAdminAsync(client);
    }
}
