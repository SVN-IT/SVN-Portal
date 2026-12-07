using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using SigmaHub.Web.Data;
using SigmaHub.Web.Features.Tools;

namespace SigmaHub.Tests;

/// <summary>
/// Permission editor end to end (AC-27..AC-32, AC-40..AC-44) against the Viindoo stub, plus the portal effect.
/// Signs in admins and employees, so HubClock collection.
/// </summary>
[Collection(HubClockCollection.Name)]
public sealed class ToolAccessAdminTests : IClassFixture<HubFactory>, IDisposable
{
    readonly ViindooStub stub = new ViindooStub()
        .Tag(1, "SVN0902").Tag(2, "SVN0903").Tag(3, "SVN0904")
        .Employee(10, "Nguyễn Văn An", [1], departmentId: 5, departmentName: "Sản xuất")
        .Employee(11, "Trần Bình", [2], departmentId: 6, departmentName: "Sản xuất / Line 1")
        .Employee(12, "Lê Chi", [3])
        .Department(5, "Sản xuất").Department(6, "Sản xuất / Line 1").Department(7, "Kho");
    readonly WebApplicationFactory<Program> app;
    readonly string prefix = "a" + Guid.NewGuid().ToString("N")[..6] + "-";

    public ToolAccessAdminTests(HubFactory factory) => app = stub.Use(factory);

    public void Dispose() => app.Dispose();

    HttpClient Client() => app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    void ClearViindooCache() => ((MemoryCache)app.Services.GetRequiredService<IMemoryCache>()).Compact(1.0);

    HubDbContext Db() => app.Services.CreateScope().ServiceProvider.GetRequiredService<HubDbContext>();

    async Task<(HttpClient Client, string Token)> AdminAsync()
    {
        var client = Client();
        string loginPage = await client.GetStringAsync("/admin/account/login");
        await client.PostAsync("/admin/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["employeeCode"] = HubFactory.SuperCode,
            ["password"] = HubFactory.SuperPassword,
            ["__RequestVerificationToken"] = HubFactory.Token(loginPage),
        }));
        return (client, HubFactory.Token(await client.GetStringAsync("/admin/tools")));
    }

    static async Task<JsonElement> PostAsync(HttpClient client, string token, string url, object body)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        req.Headers.Add("RequestVerificationToken", token);
        var res = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    static async Task<JsonElement> GetAsync(HttpClient client, string url)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Add("X-Requested-With", "XMLHttpRequest");
        var res = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    async Task<int> NewToolAsync(string name, bool isPublic = false, params (string Kind, string Value, string Label)[] grants)
    {
        using var db = Db();
        var tool = new Tool { Name = prefix + name, Url = "https://example.test/" + name, IsPublic = isPublic, CreatedAt = HubClock.Now, UpdatedAt = HubClock.Now };
        foreach (var (kind, value, label) in grants)
            tool.Access.Add(new ToolAccess { Kind = kind, Value = value, Label = label, CreatedAt = HubClock.Now, CreatedBy = "seed" });
        db.Tools.Add(tool);
        await db.SaveChangesAsync();
        return tool.Id;
    }

    JsonElement Row(JsonElement list, int id) => list.GetProperty("data").EnumerateArray().Single(t => t.GetProperty("id").GetInt32() == id);

    async Task<List<string>> PortalAsync(string? digits)
    {
        var client = Client();
        if (digits != null)
        {
            string token = HubFactory.Token(await client.GetStringAsync("/"));
            await client.PostAsync("/enter", new FormUrlEncodedContent(new Dictionary<string, string> { ["digits"] = digits, ["__RequestVerificationToken"] = token }));
        }
        string html = await client.GetStringAsync("/");
        return Regex.Matches(html, "<span class=\"hub-tile-name\">([^<]*)</span>").Select(m => m.Groups[1].Value)
            .Where(n => n.StartsWith(prefix)).Select(n => n[prefix.Length..]).ToList();
    }

    // ---- save + portal effect -----------------------------------------------------------------------------------

    [Fact]
    public async Task Saving_departments_and_codes_replaces_the_set_and_portal_follows()
    {
        var (client, token) = await AdminAsync();
        int id = await NewToolAsync("Line", grants: (ToolAccessKinds.Department, "7", "Kho"));

        var res = await PostAsync(client, token, $"/admin/tools/api/{id}/access", new { isPublic = false, departments = new[] { 5 }, employees = new[] { "0903" } });
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());

        using (var db = Db())
        {
            var rows = await db.ToolAccess.Where(a => a.ToolId == id).OrderBy(a => a.Kind).ToListAsync();
            Assert.Equal([("department", "5", "Sản xuất"), ("employee", "SVN0903", "Trần Bình")], rows.Select(r => (r.Kind, r.Value, r.Label)));
            Assert.All(rows, r => Assert.Equal(HubFactory.SuperCode, r.CreatedBy));
            Assert.Equal(HubFactory.SuperCode, (await db.Tools.SingleAsync(t => t.Id == id)).UpdatedBy);
        }

        // AC-28: department 5 sees it, its child department 6 does not (D10) ... except SVN0903 who is granted personally (AC-29)
        Assert.Contains("Line", await PortalAsync("0902"));
        Assert.Contains("Line", await PortalAsync("0903"));
        Assert.DoesNotContain("Line", await PortalAsync("0904"));
        Assert.DoesNotContain("Line", await PortalAsync(null));
    }

    [Fact]
    public async Task Public_flag_shows_tool_to_everyone()
    {
        var (client, token) = await AdminAsync();
        int id = await NewToolAsync("Pub");
        Assert.DoesNotContain("Pub", await PortalAsync(null));
        await PostAsync(client, token, $"/admin/tools/api/{id}/access", new { isPublic = true });
        Assert.Contains("Pub", await PortalAsync(null));                     // AC-27
        Assert.Single((await PortalAsync("0902")).Where(n => n == "Pub"));
    }

    [Fact]
    public async Task Department_and_personal_grant_shows_once()
    {
        var (client, token) = await AdminAsync();
        int id = await NewToolAsync("Both");
        await PostAsync(client, token, $"/admin/tools/api/{id}/access", new { isPublic = true, departments = new[] { 5 }, employees = new[] { "SVN0902" } });
        Assert.Single((await PortalAsync("0902")).Where(n => n == "Both")); // AC-30
    }

    [Theory]
    [InlineData("0100", "không tồn tại hoặc không còn làm việc")]   // AC-32: not on Viindoo / not active
    [InlineData("abc", "không đúng dạng")]
    public async Task Invalid_new_code_is_refused_and_nothing_changes(string code, string message)
    {
        var (client, token) = await AdminAsync();
        int id = await NewToolAsync("Bad", grants: (ToolAccessKinds.Department, "7", "Kho"));
        var res = await PostAsync(client, token, $"/admin/tools/api/{id}/access", new { isPublic = true, departments = new[] { 5 }, employees = new[] { code } });
        Assert.False(res.GetProperty("success").GetBoolean());
        Assert.Contains(message, res.GetProperty("error").GetString());

        using var db = Db();
        Assert.Equal(["7"], await db.ToolAccess.Where(a => a.ToolId == id).Select(a => a.Value).ToListAsync());
        Assert.False((await db.Tools.SingleAsync(t => t.Id == id)).IsPublic);
    }

    // ---- D11 marks -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task List_flags_unassigned_and_counts_orphans()
    {
        var (client, token) = await AdminAsync();
        int unassigned = await NewToolAsync("Nobody");
        int inactiveUnassigned;
        using (var db = Db())
        {
            var off = new Tool { Name = prefix + "Off", Url = "https://example.test/off", IsActive = false, CreatedAt = HubClock.Now, UpdatedAt = HubClock.Now };
            db.Tools.Add(off);
            await db.SaveChangesAsync();
            inactiveUnassigned = off.Id;
        }
        int orphans = await NewToolAsync("Old",
            grants: [(ToolAccessKinds.Employee, "SVN0100", "Người đã nghỉ"), (ToolAccessKinds.Department, "99", "Phòng cũ"), (ToolAccessKinds.Employee, "SVN0902", "An")]);
        int pub = await NewToolAsync("Open", isPublic: true);

        var list = await GetAsync(client, "/admin/tools/api");
        Assert.True(list.GetProperty("viindooAvailable").GetBoolean());
        Assert.True(Row(list, unassigned).GetProperty("unassigned").GetBoolean());                 // AC-31
        Assert.True(Row(list, inactiveUnassigned).GetProperty("unassigned").GetBoolean());         // REQ Q8: even when off
        Assert.False(Row(list, pub).GetProperty("unassigned").GetBoolean());
        Assert.Equal(2, Row(list, orphans).GetProperty("orphanCount").GetInt32());                 // D11
        Assert.Equal(1, Row(list, orphans).GetProperty("departmentCount").GetInt32());
        Assert.Equal(2, Row(list, orphans).GetProperty("employeeCount").GetInt32());

        var detail = (await GetAsync(client, $"/admin/tools/api/{orphans}/access")).GetProperty("data").GetProperty("items");
        var marks = detail.EnumerateArray().ToDictionary(i => i.GetProperty("value").GetString()!, i => i.GetProperty("orphan").GetBoolean());
        Assert.Equal(new Dictionary<string, bool> { ["99"] = true, ["SVN0100"] = true, ["SVN0902"] = false }, marks);   // AC-40
    }

    [Fact]
    public async Task Orphans_are_never_removed_automatically_but_can_be_removed_by_admin()
    {
        var (client, token) = await AdminAsync();
        int id = await NewToolAsync("Keep", grants: [(ToolAccessKinds.Employee, "SVN0100", "Người đã nghỉ"), (ToolAccessKinds.Employee, "SVN0902", "An")]);

        // AC-41: the orphan code cannot identify, so its grant has no effect, but the row stays
        Assert.DoesNotContain("Keep", await PortalAsync("0100"));
        await GetAsync(client, "/admin/tools/api");
        using (var db = Db())
            Assert.Equal(2, await db.ToolAccess.CountAsync(a => a.ToolId == id));

        // REQ Q9: saving again with the orphan kept is allowed
        Assert.True((await PostAsync(client, token, $"/admin/tools/api/{id}/access", new { employees = new[] { "SVN0100", "SVN0902" } })).GetProperty("success").GetBoolean());
        // AC-42: admin removes it
        Assert.True((await PostAsync(client, token, $"/admin/tools/api/{id}/access", new { employees = new[] { "SVN0902" } })).GetProperty("success").GetBoolean());
        using var check = Db();
        Assert.Equal(["SVN0902"], await check.ToolAccess.Where(a => a.ToolId == id).Select(a => a.Value).ToListAsync());
    }

    [Fact]
    public async Task Viindoo_down_gives_warning_and_no_marks()
    {
        var (client, token) = await AdminAsync();
        int id = await NewToolAsync("Down", grants: [(ToolAccessKinds.Employee, "SVN0100", "Người đã nghỉ"), (ToolAccessKinds.Department, "5", "Sản xuất")]);
        stub.Failing = true;
        ClearViindooCache();

        var list = await GetAsync(client, "/admin/tools/api");
        Assert.False(list.GetProperty("viindooAvailable").GetBoolean());                           // AC-43
        Assert.Equal(JsonValueKind.Null, Row(list, id).GetProperty("orphanCount").ValueKind);
        var items = (await GetAsync(client, $"/admin/tools/api/{id}/access")).GetProperty("data").GetProperty("items");
        Assert.All(items.EnumerateArray(), i => Assert.Equal(JsonValueKind.Null, i.GetProperty("orphan").ValueKind));

        // Removing still works; adding new is refused
        Assert.True((await PostAsync(client, token, $"/admin/tools/api/{id}/access", new { departments = new[] { 5 } })).GetProperty("success").GetBoolean());
        Assert.False((await PostAsync(client, token, $"/admin/tools/api/{id}/access", new { departments = new[] { 5, 7 } })).GetProperty("success").GetBoolean());

        var depts = await GetAsync(client, "/admin/viindoo/departments");
        Assert.False(depts.GetProperty("available").GetBoolean());
        var emp = await GetAsync(client, "/admin/viindoo/employees/0902");
        Assert.False(emp.GetProperty("available").GetBoolean());
    }

    // ---- lookups, page, security ---------------------------------------------------------------------------------

    [Fact]
    public async Task Viindoo_lookups_for_admin()
    {
        var (client, _) = await AdminAsync();
        var depts = await GetAsync(client, "/admin/viindoo/departments");
        Assert.True(depts.GetProperty("available").GetBoolean());
        Assert.Equal(["Kho", "Sản xuất", "Sản xuất / Line 1"], depts.GetProperty("data").EnumerateArray().Select(d => d.GetProperty("name").GetString()));

        var found = await GetAsync(client, "/admin/viindoo/employees/0902");
        Assert.Equal("Nguyễn Văn An", found.GetProperty("data").GetProperty("name").GetString());
        Assert.False((await GetAsync(client, "/admin/viindoo/employees/0100")).GetProperty("success").GetBoolean());
        Assert.False((await GetAsync(client, "/admin/viindoo/employees/xyz")).GetProperty("success").GetBoolean());
        stub.AssertReadOnly();
    }

    [Theory]
    [InlineData("/admin/viindoo/departments")]
    [InlineData("/admin/viindoo/employees/0902")]
    [InlineData("/admin/tools/api/1/access")]
    public async Task Lookups_and_access_api_require_admin(string url)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Add("X-Requested-With", "XMLHttpRequest");
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client().SendAsync(req)).StatusCode);
    }

    [Fact]
    public async Task Save_access_needs_antiforgery_and_valid_body()
    {
        var (client, token) = await AdminAsync();
        int id = await NewToolAsync("Sec");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"/admin/tools/api/{id}/access", JsonContent.Create(new { isPublic = true }))).StatusCode);

        using var req = new HttpRequestMessage(HttpMethod.Post, $"/admin/tools/api/{id}/access")
        { Content = new StringContent("{\"departments\":\"x\"}", System.Text.Encoding.UTF8, "application/json") };
        req.Headers.Add("RequestVerificationToken", token);
        var res = await (await client.SendAsync(req)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Dữ liệu gửi lên không hợp lệ.", res.GetProperty("error").GetString());
        Assert.False((await PostAsync(client, token, "/admin/tools/api/999999/access", new { isPublic = true })).GetProperty("success").GetBoolean());
    }

    [Fact]
    public async Task Page_has_permission_modal_select2_and_d14_note()
    {
        var (client, _) = await AdminAsync();
        string html = await client.GetStringAsync("/admin/tools");
        Assert.Contains("id=\"tl-access-modal\"", html);
        Assert.Contains("select2.js", html);
        Assert.Contains("id=\"tl-viindoo-warning\"", html);
        // The D14 note was removed from both the list and the permission modal at the user's request
        Assert.DoesNotContain("không chặn truy cập trực tiếp vào trang của tool", html);
    }
    // ---- duplicate (copyFrom) -------------------------------------------------------------------------------------

    [Fact]
    public async Task Duplicate_creates_a_new_tool_with_the_source_permissions()
    {
        var (client, token) = await AdminAsync();
        int src = await NewToolAsync("Src", isPublic: true, (ToolAccessKinds.Department, "5", "Sản xuất"), (ToolAccessKinds.Employee, "SVN0903", "Trần Bình"));

        var res = await PostAsync(client, token, $"/admin/tools/api?copyFrom={src}", new { name = prefix + "Src copy", url = "https://example.test/copy", icon = "tabler-apps", color = "blue" });
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());
        int id = res.GetProperty("id").GetInt32();
        Assert.NotEqual(src, id);

        using var db = Db();
        var copy = await db.Tools.Include(t => t.Access).SingleAsync(t => t.Id == id);
        Assert.True(copy.IsPublic);
        Assert.Equal([("department", "5", "Sản xuất"), ("employee", "SVN0903", "Trần Bình")], copy.Access.OrderBy(a => a.Kind).Select(a => (a.Kind, a.Value, a.Label)));
        Assert.All(copy.Access, a => Assert.Equal(HubFactory.SuperCode, a.CreatedBy));
        Assert.Equal(2, await db.ToolAccess.CountAsync(a => a.ToolId == src)); // source untouched
    }

    [Fact]
    public async Task Duplicate_of_a_missing_tool_creates_nothing()
    {
        var (client, token) = await AdminAsync();
        using (var db = Db()) Assert.False(await db.Tools.AnyAsync(t => t.Name == prefix + "Ghost copy"));
        var res = await PostAsync(client, token, "/admin/tools/api?copyFrom=999999", new { name = prefix + "Ghost copy", url = "https://example.test/g", icon = "tabler-apps", color = "blue" });
        Assert.False(res.GetProperty("success").GetBoolean());
        using (var db = Db()) Assert.False(await db.Tools.AnyAsync(t => t.Name == prefix + "Ghost copy"));
    }

    [Fact]
    public async Task Create_without_copyFrom_stays_private_and_ungranted()
    {
        var (client, token) = await AdminAsync();
        var res = await PostAsync(client, token, "/admin/tools/api", new { name = prefix + "Plain", url = "https://example.test/p", icon = "tabler-apps", color = "blue" });
        int id = res.GetProperty("id").GetInt32();
        using var db = Db();
        Assert.False((await db.Tools.SingleAsync(t => t.Id == id)).IsPublic);
        Assert.False(await db.ToolAccess.AnyAsync(a => a.ToolId == id));
    }
}

/// <summary>Review T-108 #2: a unique-index clash while saving permissions (two admins at once) is a clean error, not a 500.</summary>
[Collection(HubClockCollection.Name)]
public sealed class ToolAccessConcurrencyTests(HubFactory factory) : IClassFixture<HubFactory>
{
    /// <summary>Simulates the other admin's insert landing first: the next save fails like the unique index would.</summary>
    sealed class FailOnceInterceptor : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
    {
        public bool Armed;

        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> SavingChangesAsync(
            Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Armed)
            {
                Armed = false;
                throw new DbUpdateException("UNIQUE constraint failed: Hub_ToolAccess.ToolId, Hub_ToolAccess.Kind, Hub_ToolAccess.Value");
            }
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    [Fact]
    public async Task Duplicate_grant_race_returns_a_clear_error_and_changes_nothing()
    {
        var interceptor = new FailOnceInterceptor();
        var stub = new ViindooStub().Tag(1, "SVN0902").Employee(10, "An", [1], departmentId: 5, departmentName: "L1").Department(5, "L1");
        using var app = stub.Use(factory, b => b.ConfigureServices(s =>
        {
            var old = s.Single(d => d.ServiceType == typeof(DbContextOptions<HubDbContext>));
            s.Remove(old);
            s.AddDbContext<HubDbContext>(o => o.UseSqlite($"Data Source={factory.DbPath};Pooling=False").AddInterceptors(interceptor));
        }));
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        string loginPage = await client.GetStringAsync("/admin/account/login");
        await client.PostAsync("/admin/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["employeeCode"] = HubFactory.SuperCode,
            ["password"] = HubFactory.SuperPassword,
            ["__RequestVerificationToken"] = HubFactory.Token(loginPage),
        }));
        string token = HubFactory.Token(await client.GetStringAsync("/admin/tools"));

        int id;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HubDbContext>();
            var tool = new Tool { Name = "race-" + Guid.NewGuid().ToString("N")[..6], Url = "https://example.test/r", CreatedAt = HubClock.Now, UpdatedAt = HubClock.Now };
            db.Tools.Add(tool);
            await db.SaveChangesAsync();
            id = tool.Id;
        }

        interceptor.Armed = true;
        using var req = new HttpRequestMessage(HttpMethod.Post, $"/admin/tools/api/{id}/access") { Content = JsonContent.Create(new { isPublic = true, employees = new[] { "SVN0902" } }) };
        req.Headers.Add("RequestVerificationToken", token);
        var res = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(body.GetProperty("success").GetBoolean());
        Assert.Equal(Res.Vi(SigmaHub.Web.Features.Tools.ToolsController.ConcurrentAccessMessage), body.GetProperty("error").GetString());

        using var check = app.Services.CreateScope();
        var verify = check.ServiceProvider.GetRequiredService<HubDbContext>();
        Assert.False((await verify.Tools.SingleAsync(t => t.Id == id)).IsPublic);
        Assert.Equal(0, await verify.ToolAccess.CountAsync(a => a.ToolId == id));
    }

}
