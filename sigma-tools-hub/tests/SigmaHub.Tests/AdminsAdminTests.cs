using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using SigmaHub.Web.Data;
using SigmaHub.Web.Features.Admins;

namespace SigmaHub.Tests;

/// <summary>Admin management end to end (AC-33..AC-36, AC-39, D11, D12) with the Viindoo stub. Admin cookies read HubClock.</summary>
[Collection(HubClockCollection.Name)]
public sealed class AdminsAdminTests : IClassFixture<HubFactory>, IDisposable
{
    const string Existing = "SVN0920";       // DB admin used to sign in as a non-super admin
    const string ExistingPassword = "existing-pass-20";
    const string Shadowed = "SVN0921";       // in config AND in DB (AC-39)

    readonly ViindooStub stub = new ViindooStub()
        .Tag(1, "SVN0901").Tag(2, Existing).Tag(3, "SVN0922").Tag(4, "SVN0923").Tag(5, Shadowed)
        .Employee(1, "Super Admin", [1]).Employee(2, "Admin Có Sẵn", [2]).Employee(3, "Người Mới", [3])
        .Employee(4, "Người Mới Hai", [4]).Employee(5, "Bóng", [5]);
    readonly WebApplicationFactory<Program> app;

    public AdminsAdminTests(HubFactory factory)
    {
        app = stub.Use(factory, b =>
        {
            b.UseSetting("Hub:SuperAdmins:1:EmployeeCode", Shadowed);
            b.UseSetting("Hub:SuperAdmins:1:Password", "shadow-config-pass");
        });
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HubDbContext>();
        db.Admins.RemoveRange(db.Admins);
        db.SaveChanges();
        foreach (var (code, password) in new[] { (Existing, ExistingPassword), (Shadowed, "shadow-db-pass"), ("SVN0100", "gone-pass-100") })
        {
            var a = new HubAdmin { EmployeeCode = code, Name = "Seed " + code, CreatedAt = HubClock.Now, CreatedBy = "test", PasswordChangedAt = HubClock.Now };
            a.PasswordHash = new PasswordHasher<HubAdmin>().HashPassword(a, password);
            db.Admins.Add(a);
        }
        db.SaveChanges();
    }

    public void Dispose() => app.Dispose();

    HttpClient Client() => app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    async Task<(HttpClient Client, string Token)> LoginAsync(string code, string password)
    {
        var client = Client();
        string page = await client.GetStringAsync("/admin/account/login");
        var res = await client.PostAsync("/admin/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["employeeCode"] = code,
            ["password"] = password,
            ["__RequestVerificationToken"] = HubFactory.Token(page),
        }));
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        return (client, HubFactory.Token(await client.GetStringAsync("/admin/accounts")));
    }

    Task<(HttpClient Client, string Token)> SuperAsync() => LoginAsync(HubFactory.SuperCode, HubFactory.SuperPassword);

    static async Task<JsonElement> PostAsync(HttpClient client, string token, string url, object? body = null)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body ?? new { }) };
        req.Headers.Add("RequestVerificationToken", token);
        var res = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    static async Task<JsonElement> ListAsync(HttpClient client)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "/admin/accounts/api");
        req.Headers.Add("X-Requested-With", "XMLHttpRequest");
        return await (await client.SendAsync(req)).Content.ReadFromJsonAsync<JsonElement>();
    }

    static JsonElement Row(JsonElement list, string code) =>
        list.GetProperty("data").EnumerateArray().Single(r => r.GetProperty("employeeCode").GetString() == code);

    int IdOf(string code)
    {
        using var scope = app.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<HubDbContext>().Admins.Single(a => a.EmployeeCode == code).Id;
    }

    async Task<bool> CanLoginAsync(string code, string password)
    {
        var client = Client();
        string page = await client.GetStringAsync("/admin/account/login");
        var res = await client.PostAsync("/admin/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["employeeCode"] = code,
            ["password"] = password,
            ["__RequestVerificationToken"] = HubFactory.Token(page),
        }));
        return res.StatusCode == HttpStatusCode.Redirect;
    }

    static async Task<bool> IsAdminAsync(HttpClient client)
    {
        var res = await client.GetAsync("/admin/accounts");
        return res.StatusCode == HttpStatusCode.OK;
    }

    // ---- list ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task List_shows_super_admins_read_only_one_row_per_code_and_marks()
    {
        var (client, _) = await SuperAsync();
        var list = await ListAsync(client);
        Assert.True(list.GetProperty("viindooAvailable").GetBoolean());
        var codes = list.GetProperty("data").EnumerateArray().Select(r => r.GetProperty("employeeCode").GetString()).ToList();
        Assert.Equal(codes.Count, codes.Distinct().Count());
        Assert.Single(codes, c => c == Shadowed);                                          // AC-39

        var shadow = Row(list, Shadowed);
        Assert.True(shadow.GetProperty("isSuper").GetBoolean());
        Assert.False(shadow.GetProperty("canDelete").GetBoolean());                        // AC-36
        Assert.True(Row(list, HubFactory.SuperCode).GetProperty("isSelf").GetBoolean());
        Assert.True(Row(list, "SVN0100").GetProperty("orphan").GetBoolean());               // D11
        Assert.False(Row(list, Existing).GetProperty("orphan").GetBoolean());
        Assert.Equal("Admin Có Sẵn", Row(list, Existing).GetProperty("name").GetString());

        string page = await client.GetStringAsync("/admin/accounts");
        Assert.Contains("js/admins/admins.js", page);
        Assert.Contains("js/shared/confirm.js", page);
        Assert.DoesNotContain("Mọi admin đều thêm hoặc xoá được admin khác", page);
    }

    [Fact]
    public async Task Viindoo_down_gives_no_marks_and_blocks_adding()
    {
        var (client, token) = await SuperAsync();
        stub.Failing = true;
        ((MemoryCache)app.Services.GetRequiredService<IMemoryCache>()).Compact(1.0);
        var list = await ListAsync(client);
        Assert.False(list.GetProperty("viindooAvailable").GetBoolean());
        Assert.Equal(JsonValueKind.Null, Row(list, "SVN0100").GetProperty("orphan").ValueKind);

        var res = await PostAsync(client, token, "/admin/accounts/api", new { employeeCode = "SVN0922", password = "new-admin-22" });
        Assert.Equal(Res.Vi("Viindoo.Err.Unavailable"), res.GetProperty("error").GetString());
    }

    // ---- add (AC-33) ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Any_admin_adds_an_active_employee_who_can_then_sign_in()
    {
        var (client, token) = await LoginAsync(Existing, ExistingPassword);       // not a super admin (D12)
        var res = await PostAsync(client, token, "/admin/accounts/api", new { employeeCode = "0922", password = "new-admin-22" });
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());

        using (var scope = app.Services.CreateScope())
        {
            var admin = await scope.ServiceProvider.GetRequiredService<HubDbContext>().Admins.SingleAsync(a => a.EmployeeCode == "SVN0922");
            Assert.Equal("Người Mới", admin.Name);
            Assert.Equal(Existing, admin.CreatedBy);
            Assert.StartsWith("AQAAAA", admin.PasswordHash);
            Assert.DoesNotContain("new-admin-22", admin.PasswordHash);
        }
        Assert.True(await CanLoginAsync("SVN0922", "new-admin-22"));
    }

    [Theory]
    [InlineData("SVN0199", "valid-pass-1", "Access.Err.CodeUnknown")]      // not on Viindoo (and not an admin yet)
    [InlineData("SVN0920", "valid-pass-1", "Admins.Err.Exists")]           // already a DB admin
    [InlineData("SVN0901", "valid-pass-1", "Admins.Err.IsSuper")]          // super admin
    [InlineData("SVN09", "valid-pass-1", "Admins.Err.CodeFormat")]
    [InlineData("SVN0923", "short", "Admins.Err.PasswordTooShort")]
    public async Task Invalid_add_is_refused(string code, string password, string errorKey)
    {
        var (client, token) = await SuperAsync();
        var res = await PostAsync(client, token, "/admin/accounts/api", new { employeeCode = code, password });
        Assert.False(res.GetProperty("success").GetBoolean());
        string expected = errorKey switch
        {
            "Admins.Err.PasswordTooShort" => Res.Vi(errorKey, 8),
            "Admins.Err.CodeFormat" => Res.Vi(errorKey),
            _ => Res.Vi(errorKey, code),
        };
        Assert.Equal(expected, res.GetProperty("error").GetString());
        using var scope = app.Services.CreateScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<HubDbContext>().Admins.AnyAsync(a => a.EmployeeCode == "SVN0923"));
    }

    // ---- delete (AC-34..36) --------------------------------------------------------------------------------------

    [Fact]
    public async Task Deleting_an_admin_ends_their_open_session_and_login()
    {
        var (victim, _) = await LoginAsync(Existing, ExistingPassword);
        Assert.True(await IsAdminAsync(victim));

        var (client, token) = await SuperAsync();
        var res = await PostAsync(client, token, $"/admin/accounts/api/{IdOf(Existing)}/delete");
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());

        Assert.False(await IsAdminAsync(victim));                                 // AC-34
        Assert.False(await CanLoginAsync(Existing, ExistingPassword));
    }

    [Fact]
    public async Task Nobody_deletes_themselves()
    {
        var (client, token) = await LoginAsync(Existing, ExistingPassword);
        var res = await PostAsync(client, token, $"/admin/accounts/api/{IdOf(Existing)}/delete");
        Assert.Equal(Res.Vi("Admins.Err.DeleteSelf"), res.GetProperty("error").GetString());   // AC-35
        Assert.False(Row(await ListAsync(client), Existing).GetProperty("canDelete").GetBoolean());
    }

    [Fact]
    public async Task Super_admin_db_shadow_cannot_be_deleted_or_reset()
    {
        var (client, token) = await LoginAsync(Existing, ExistingPassword);
        var del = await PostAsync(client, token, $"/admin/accounts/api/{IdOf(Shadowed)}/delete");
        Assert.Equal(Res.Vi("Admins.Err.SuperReadOnly"), del.GetProperty("error").GetString());  // AC-36
        var reset = await PostAsync(client, token, $"/admin/accounts/api/{IdOf(Shadowed)}/password", new { password = "whatever-123" });
        Assert.Equal(Res.Vi("Admins.Err.SuperReadOnly"), reset.GetProperty("error").GetString());
        Assert.True(await CanLoginAsync(Shadowed, "shadow-config-pass"));
    }

    [Fact]
    public async Task Unknown_id_is_reported()
    {
        var (client, token) = await SuperAsync();
        Assert.Equal(Res.Vi("Admins.Err.NotFound"), (await PostAsync(client, token, "/admin/accounts/api/999999/delete")).GetProperty("error").GetString());
    }

    // ---- reset password ------------------------------------------------------------------------------------------

    [Fact]
    public async Task Reset_password_signs_out_the_admin_and_the_new_password_works()
    {
        var (victim, _) = await LoginAsync(Existing, ExistingPassword);
        var (client, token) = await SuperAsync();

        var tooShort = await PostAsync(client, token, $"/admin/accounts/api/{IdOf(Existing)}/password", new { password = "short" });
        Assert.Equal(Res.Vi("Admins.Err.PasswordTooShort", 8), tooShort.GetProperty("error").GetString());

        var res = await PostAsync(client, token, $"/admin/accounts/api/{IdOf(Existing)}/password", new { password = "reset-pass-20" });
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());
        Assert.False(await IsAdminAsync(victim));
        Assert.False(await CanLoginAsync(Existing, ExistingPassword));
        Assert.True(await CanLoginAsync(Existing, "reset-pass-20"));
    }

    [Fact]
    public async Task Own_password_is_not_reset_here()
    {
        var (client, token) = await LoginAsync(Existing, ExistingPassword);
        var res = await PostAsync(client, token, $"/admin/accounts/api/{IdOf(Existing)}/password", new { password = "another-pass-1" });
        Assert.Equal(Res.Vi("Admins.Err.ResetSelf"), res.GetProperty("error").GetString());
        Assert.True(await IsAdminAsync(client));
    }

    // ---- security, language --------------------------------------------------------------------------------------

    [Theory]
    [InlineData("/admin/accounts/api")]
    public async Task Api_requires_admin(string url)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Add("X-Requested-With", "XMLHttpRequest");
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client().SendAsync(req)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Client().GetAsync("/admin/accounts")).StatusCode);
    }

    [Fact]
    public async Task Posts_need_antiforgery_and_valid_json()
    {
        var (client, token) = await SuperAsync();
        var noToken = await client.PostAsync("/admin/accounts/api", JsonContent.Create(new { employeeCode = "SVN0923", password = "valid-pass-1" }));
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        using var bad = new HttpRequestMessage(HttpMethod.Post, "/admin/accounts/api") { Content = new StringContent("{not json", System.Text.Encoding.UTF8, "application/json") };
        bad.Headers.Add("RequestVerificationToken", token);
        var res = await (await client.SendAsync(bad)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(Res.Vi("Common.Err.BadBody"), res.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Page_and_messages_follow_english()
    {
        var (client, token) = await SuperAsync();
        string switchToken = HubFactory.Token(await client.GetStringAsync("/"));
        await client.PostAsync("/culture", new FormUrlEncodedContent(new Dictionary<string, string> { ["culture"] = "en", ["__RequestVerificationToken"] = switchToken }));
        token = HubFactory.Token(await client.GetStringAsync("/admin/accounts"));
        string page = await client.GetStringAsync("/admin/accounts");
                Assert.Contains(Res.En("Admins.AddTitle"), page);
        var res = await PostAsync(client, token, "/admin/accounts/api", new { employeeCode = "SVN0920", password = "valid-pass-1" });
        Assert.Equal(Res.En("Admins.Err.Exists", "SVN0920"), res.GetProperty("error").GetString());
    }
}
