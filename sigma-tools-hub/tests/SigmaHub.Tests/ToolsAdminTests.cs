using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SigmaHub.Web.Data;
using SigmaHub.Web.Features.Tools;

namespace SigmaHub.Tests;

/// <summary>Admin tool CRUD end to end (AC-20, AC-22, AC-24, AC-25, AC-26) plus portal effect and XSS (T-105 finding 1).</summary>
[Collection(HubClockCollection.Name)]
public sealed class ToolsAdminTests : IClassFixture<HubFactory>, IDisposable
{
    readonly HubFactory factory;
    readonly string prefix = "t" + Guid.NewGuid().ToString("N")[..6] + "-";

    public ToolsAdminTests(HubFactory factory) => this.factory = factory;

    public void Dispose() { }

    HttpClient Client() => factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    async Task<(HttpClient Client, string Token)> AdminAsync()
    {
        var client = Client();
        string loginPage = await client.GetStringAsync("/admin/account/login");
        var res = await client.PostAsync("/admin/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["employeeCode"] = HubFactory.SuperCode,
            ["password"] = HubFactory.SuperPassword,
            ["__RequestVerificationToken"] = HubFactory.Token(loginPage),
        }));
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        return (client, HubFactory.Token(await client.GetStringAsync("/admin/tools")));
    }

    static async Task<JsonElement> PostJsonAsync(HttpClient client, string token, string url, object? body = null)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body ?? new { }) };
        req.Headers.Add("RequestVerificationToken", token);
        req.Headers.Add("X-Requested-With", "XMLHttpRequest");
        var res = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    static async Task<JsonElement> GetJsonAsync(HttpClient client, string url)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Add("X-Requested-With", "XMLHttpRequest");
        var res = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    // isPublic is not part of the tool form (review T-108 #1); CreateAsync turns it on through the permission API.
    object Body(string name, string? group = "Sản xuất", int order = 0, bool active = true, bool isPublic = true,
        string url = "https://example.test/x", string icon = "tabler-barcode", string color = "orange") =>
        new { name = prefix + name, url, icon, color, groupName = group, sortOrder = order, isActive = active, isPublic };

    async Task<int> CreateAsync(HttpClient client, string token, object body)
    {
        var res = await PostJsonAsync(client, token, "/admin/tools/api", body);
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());
        int id = res.GetProperty("id").GetInt32();
        if (body.GetType().GetProperty("isPublic")?.GetValue(body) is true)
            await MakePublicAsync(client, token, id);
        return id;
    }

    static async Task MakePublicAsync(HttpClient client, string token, int id)
    {
        var res = await PostJsonAsync(client, token, $"/admin/tools/api/{id}/access", new { isPublic = true });
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());
    }

    HubDbContext Db() => factory.Services.CreateScope().ServiceProvider.GetRequiredService<HubDbContext>();

    List<string> PortalNames(string html) =>
        Regex.Matches(html, "<span class=\"hub-tile-name\">([^<]*)</span>").Select(m => m.Groups[1].Value)
            .Where(n => n.StartsWith(prefix)).Select(n => n[prefix.Length..]).ToList();

    // ---- access ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Api_requires_admin()
    {
        var get = new HttpRequestMessage(HttpMethod.Get, "/admin/tools/api");
        get.Headers.Add("X-Requested-With", "XMLHttpRequest");
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client().SendAsync(get)).StatusCode);
        var page = await Client().GetAsync("/admin/tools");
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.StartsWith("/admin/account/login", page.Headers.Location?.PathAndQuery);
    }

    [Fact]
    public async Task Post_without_antiforgery_header_is_rejected()
    {
        var (client, _) = await AdminAsync();
        var res = await client.PostAsync("/admin/tools/api", JsonContent.Create(Body("no-token")));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Page_renders_palette_picker_and_d14_note()
    {
        var (client, _) = await AdminAsync();
        string html = await client.GetStringAsync("/admin/tools");
        Assert.Equal(ToolPalette.Icons.Count, Regex.Matches(html, "class=\"hub-icon-pick\"").Count);
        Assert.Equal(ToolPalette.Colors.Count, Regex.Matches(html, "class=\"hub-swatch hub-color-").Count);
        Assert.DoesNotContain("không chặn truy cập trực tiếp vào trang của tool", html);
        Assert.DoesNotContain(">Cập nhật</th>", html);
        Assert.Contains("sweetalert2.js", html);
        Assert.Matches("src=\"/js/shared/confirm.js\\?v=", html);
        Assert.Matches("src=\"/js/tools/tools.js\\?v=", html);
        Assert.Contains("id=\"layout-menu\"", html);
    }

    // ---- create / read -----------------------------------------------------------------------------------------

    [Fact]
    public async Task Create_saves_tool_with_audit_and_shows_on_portal()
    {
        var (client, token) = await AdminAsync();
        int id = await CreateAsync(client, token, Body("Toast", url: "https://toast.example.test/toast"));

        var one = (await GetJsonAsync(client, $"/admin/tools/api/{id}")).GetProperty("data");
        Assert.Equal(prefix + "Toast", one.GetProperty("name").GetString());
        Assert.Equal("Sản xuất", one.GetProperty("groupName").GetString());
        Assert.Equal(HubFactory.SuperCode, one.GetProperty("updatedBy").GetString());

        using var db = Db();
        var tool = await db.Tools.SingleAsync(t => t.Id == id);
        Assert.InRange((tool.CreatedAt - HubClock.Now).Duration(), TimeSpan.Zero, TimeSpan.FromMinutes(1));
        // Making it public afterwards (permission API) moves UpdatedAt
        Assert.True(tool.CreatedAt <= tool.UpdatedAt);

        var all = await GetJsonAsync(client, "/admin/tools/api");
        Assert.Contains(all.GetProperty("data").EnumerateArray(), t => t.GetProperty("id").GetInt32() == id);

        string portal = await Client().GetStringAsync("/");
        Assert.Contains("Toast", PortalNames(portal));
        Assert.Contains("href=\"https://toast.example.test/toast\"", portal);
    }

    [Theory]
    [InlineData("", "https://example.test", "tabler-apps", "blue", "Vui lòng nhập tên tool.")]
    [InlineData("x", "javascript:alert(1)", "tabler-apps", "blue", "http://")]
    [InlineData("x", "https://example.test", "tabler-alien", "blue", "Icon không thuộc")]
    [InlineData("x", "https://example.test", "tabler-apps", "neon", "Màu không thuộc")]
    public async Task Invalid_create_is_refused_and_not_saved(string name, string url, string icon, string color, string message)
    {
        var (client, token) = await AdminAsync();
        string full = name.Length == 0 ? "" : prefix + name;
        var res = await PostJsonAsync(client, token, "/admin/tools/api", new { name = full, url, icon, color });
        Assert.False(res.GetProperty("success").GetBoolean());
        Assert.Contains(message, res.GetProperty("error").GetString());
        using var db = Db();
        Assert.False(await db.Tools.AnyAsync(t => t.Name == full && full != ""));
    }

    [Fact]
    public async Task Missing_or_null_body_is_a_validation_error()
    {
        var (client, token) = await AdminAsync();
        using var req = new HttpRequestMessage(HttpMethod.Post, "/admin/tools/api") { Content = new StringContent("null", System.Text.Encoding.UTF8, "application/json") };
        req.Headers.Add("RequestVerificationToken", token);
        var res = await (await client.SendAsync(req)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(res.GetProperty("success").GetBoolean());
    }

    [Theory]
    [InlineData("{\"name\":\"x\",\"url\":\"https://example.test\",\"sortOrder\":\"abc\"}")]
    [InlineData("{\"name\":\"x\",\"url\":\"https://example.test\",\"sortOrder\":1e10}")]
    [InlineData("{not json")]
    public async Task Wrong_json_types_get_a_clear_error(string json)
    {
        // Review T-107 #1: not "Vui lòng nhập tên tool."
        var (client, token) = await AdminAsync();
        foreach (string url in new[] { "/admin/tools/api", "/admin/tools/api/999999" })
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
            req.Headers.Add("RequestVerificationToken", token);
            var res = await (await client.SendAsync(req)).Content.ReadFromJsonAsync<JsonElement>();
            Assert.False(res.GetProperty("success").GetBoolean());
            Assert.Equal("Dữ liệu gửi lên không hợp lệ.", res.GetProperty("error").GetString());
        }
    }

    [Fact]
    public async Task Tool_form_cannot_change_the_public_flag()
    {
        // Review T-108 #1: only the permission editor changes IsPublic, a stale tool form must not overwrite it
        var (client, token) = await AdminAsync();
        var created = await PostJsonAsync(client, token, "/admin/tools/api", new { name = prefix + "Flag", url = "https://example.test/flag", isPublic = true });
        int id = created.GetProperty("id").GetInt32();
        using (var db = Db())
            Assert.False((await db.Tools.SingleAsync(t => t.Id == id)).IsPublic);   // new tools start not public

        await MakePublicAsync(client, token, id);
        await PostJsonAsync(client, token, $"/admin/tools/api/{id}", new { name = prefix + "Flag", url = "https://example.test/flag", isPublic = false });
        using (var db = Db())
            Assert.True((await db.Tools.SingleAsync(t => t.Id == id)).IsPublic);

        string page = await client.GetStringAsync("/admin/tools");
        Assert.DoesNotContain("id=\"tl-public\"", page);
        Assert.Contains("id=\"tl-access-public\"", page);
    }

    // ---- update ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Update_changes_fields_and_unknown_id_is_reported()
    {
        var (client, token) = await AdminAsync();
        int id = await CreateAsync(client, token, Body("Before"));
        var res = await PostJsonAsync(client, token, $"/admin/tools/api/{id}", Body("After", group: null, color: "teal", icon: "tabler-report"));
        Assert.True(res.GetProperty("success").GetBoolean());

        using (var db = Db())
        {
            var tool = await db.Tools.SingleAsync(t => t.Id == id);
            Assert.Equal(prefix + "After", tool.Name);
            Assert.Null(tool.GroupName);
            Assert.Equal("teal", tool.Color);
            Assert.Equal("tabler-report", tool.Icon);
        }

        var missing = await PostJsonAsync(client, token, "/admin/tools/api/999999", Body("Ghost"));
        Assert.False(missing.GetProperty("success").GetBoolean());
        Assert.False((await GetJsonAsync(client, "/admin/tools/api/999999")).GetProperty("success").GetBoolean());
    }

    [Fact]
    public async Task Turning_off_hides_from_portal_and_keeps_permissions()
    {
        var (client, token) = await AdminAsync();
        int id = await CreateAsync(client, token, Body("Toggle"));
        using (var db = Db())
        {
            db.ToolAccess.Add(new ToolAccess { ToolId = id, Kind = ToolAccessKinds.Employee, Value = "SVN0902", Label = "An", CreatedAt = HubClock.Now, CreatedBy = "t" });
            await db.SaveChangesAsync();
        }
        Assert.Contains("Toggle", PortalNames(await Client().GetStringAsync("/")));

        await PostJsonAsync(client, token, $"/admin/tools/api/{id}", Body("Toggle", active: false));
        Assert.DoesNotContain("Toggle", PortalNames(await Client().GetStringAsync("/")));
        using var check = Db();
        Assert.Equal(1, await check.ToolAccess.CountAsync(a => a.ToolId == id));
        Assert.False((await check.Tools.SingleAsync(t => t.Id == id)).IsActive);
    }

    [Fact]
    public async Task Changing_sort_order_reorders_portal()
    {
        var (client, token) = await AdminAsync();
        string group = prefix + "Order";
        int a = await CreateAsync(client, token, Body("A", group, order: 1));
        await CreateAsync(client, token, Body("B", group, order: 2));
        Assert.Equal(["A", "B"], PortalNames(await Client().GetStringAsync("/")).Where(n => n is "A" or "B"));

        await PostJsonAsync(client, token, $"/admin/tools/api/{a}", Body("A", group, order: 3));
        Assert.Equal(["B", "A"], PortalNames(await Client().GetStringAsync("/")).Where(n => n is "A" or "B"));
    }

    // ---- delete ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Delete_removes_tool_and_its_permissions()
    {
        var (client, token) = await AdminAsync();
        int id = await CreateAsync(client, token, Body("Gone"));
        using (var db = Db())
        {
            db.ToolAccess.Add(new ToolAccess { ToolId = id, Kind = ToolAccessKinds.Department, Value = "5", Label = "L1", CreatedAt = HubClock.Now, CreatedBy = "t" });
            await db.SaveChangesAsync();
        }
        var res = await PostJsonAsync(client, token, $"/admin/tools/api/{id}/delete");
        Assert.True(res.GetProperty("success").GetBoolean());
        using var check = Db();
        Assert.False(await check.Tools.AnyAsync(t => t.Id == id));
        Assert.False(await check.ToolAccess.AnyAsync(t => t.ToolId == id));
        Assert.False((await PostJsonAsync(client, token, $"/admin/tools/api/{id}/delete")).GetProperty("success").GetBoolean());
    }

    // ---- English names (ADR-006) --------------------------------------------------------------------------------

    static async Task SwitchLanguageAsync(HttpClient client, string culture)
    {
        string token = HubFactory.Token(await client.GetStringAsync("/"));
        await client.PostAsync("/culture", new FormUrlEncodedContent(new Dictionary<string, string> { ["culture"] = culture, ["__RequestVerificationToken"] = token }));
    }

    [Fact]
    public async Task English_names_are_saved_returned_cleared_and_shown_on_portal()
    {
        var (client, token) = await AdminAsync();
        string group = prefix + "Tài liệu";
        int id = await CreateAsync(client, token, new { name = prefix + "Sổ tay", nameEn = prefix + "Handbook", url = "https://example.test/hb", groupName = group, groupNameEn = prefix + "Documents", isPublic = true });
        int viOnly = await CreateAsync(client, token, new { name = prefix + "Góp ý", url = "https://example.test/fb", groupName = group, isPublic = true });

        var data = (await GetJsonAsync(client, $"/admin/tools/api/{id}")).GetProperty("data");
        Assert.Equal(prefix + "Handbook", data.GetProperty("nameEn").GetString());
        Assert.Equal(prefix + "Documents", data.GetProperty("groupNameEn").GetString());
        // The list (admin table) carries them too
        var row = (await GetJsonAsync(client, "/admin/tools/api")).GetProperty("data").EnumerateArray().Single(t => t.GetProperty("id").GetInt32() == id);
        Assert.Equal(prefix + "Handbook", row.GetProperty("nameEn").GetString());
        Assert.Equal(prefix + "Documents", row.GetProperty("groupNameEn").GetString());

        // Portal: Vietnamese by default, English after switching; a tool without NameEn keeps its Vietnamese name
        var visitor = Client();
        Assert.Equal(["Góp ý", "Sổ tay"], PortalNames(await visitor.GetStringAsync("/")).Where(n => n is "Góp ý" or "Sổ tay").Order());
        await SwitchLanguageAsync(visitor, "en");
        string en = await visitor.GetStringAsync("/");
        Assert.Contains("Handbook", PortalNames(en));
        Assert.Contains("Góp ý", PortalNames(en));
        Assert.Contains($"<span>{prefix}Documents</span>", en);
        Assert.Contains($"data-name=\"{prefix}Handbook\" data-name-alt=\"{prefix}Sổ tay\"", en);

        // Clearing the English values stores null again
        await PostJsonAsync(client, token, $"/admin/tools/api/{id}", new { name = prefix + "Sổ tay", nameEn = " ", url = "https://example.test/hb", groupName = group, groupNameEn = "", isPublic = true });
        using var db = Db();
        var tool = await db.Tools.SingleAsync(t => t.Id == id);
        Assert.Null(tool.NameEn);
        Assert.Null(tool.GroupNameEn);
        Assert.Null((await db.Tools.SingleAsync(t => t.Id == viOnly)).NameEn);
    }

    [Fact]
    public async Task Api_errors_follow_the_admin_language()
    {
        var (client, token) = await AdminAsync();
        var vi = await PostJsonAsync(client, token, "/admin/tools/api", new { name = "", url = "https://example.test" });
        Assert.Equal(Res.Vi("Tools.Err.NameRequired"), vi.GetProperty("error").GetString());

        await SwitchLanguageAsync(client, "en");
        token = HubFactory.Token(await client.GetStringAsync("/admin/tools"));
        var en = await PostJsonAsync(client, token, "/admin/tools/api", new { name = "x", url = "https://example.test", groupNameEn = "Docs" });
        Assert.Equal(Res.En("Tools.Err.GroupEnWithoutGroup"), en.GetProperty("error").GetString());
        string page = await client.GetStringAsync("/admin/tools");
        Assert.Contains(Res.En("Tools.Field.NameEn"), page);
        Assert.Contains(Res.En("Color.blue"), page);
        Assert.Contains(Res.En("Menu.Tools"), page);
    }

    [Fact]
    public async Task Html_in_english_name_is_encoded_on_portal()
    {
        var (client, token) = await AdminAsync();
        await CreateAsync(client, token, new { name = prefix + "Thử XSS", nameEn = prefix + "<img src=x onerror=alert(1)>", url = "https://example.test/x2", isPublic = true });
        var visitor = Client();
        await SwitchLanguageAsync(visitor, "en");
        string html = await visitor.GetStringAsync("/");
        Assert.DoesNotContain("<img src=x", html);
        Assert.Contains("&lt;img src=x onerror=alert(1)&gt;", html);
    }

    // ---- XSS (T-105 review finding 1) --------------------------------------------------------------------------

    [Fact]
    public async Task Html_in_name_and_group_is_encoded_on_portal_and_in_api()
    {
        var (client, token) = await AdminAsync();
        string name = prefix + "<script>alert(1)</script>";
        string group = prefix + "\"><b>x</b>";
        await CreateAsync(client, token, new { name, url = "https://example.test/xss", groupName = group, isActive = true, isPublic = true });

        string portal = await Client().GetStringAsync("/");
        Assert.DoesNotContain("<script>alert(1)</script>", portal);
        Assert.DoesNotContain("\"><b>x</b>", portal);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", portal);
        Assert.Contains("&quot;&gt;&lt;b&gt;x&lt;/b&gt;", portal);

        // JSON for the admin list escapes HTML-significant characters too; the page builds rows with esc()
        var raw = await client.GetStringAsync("/admin/tools/api");
        Assert.DoesNotContain("<script>", raw);
    }
}
