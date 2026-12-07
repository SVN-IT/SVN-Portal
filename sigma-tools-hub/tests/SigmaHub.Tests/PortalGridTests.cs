using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using SigmaHub.Web.Data;
using SigmaHub.Web.Features.Portal;
using SigmaHub.Web.Features.Tools;

namespace SigmaHub.Tests;

/// <summary>Main page grid rendered end to end (AC-1, AC-2, AC-6, AC-7, AC-10, D2). Signs employees in, so HubClock collection.</summary>
[Collection(HubClockCollection.Name)]
public sealed class PortalGridTests : IClassFixture<HubFactory>, IDisposable
{
    readonly ViindooStub stub = new ViindooStub()
        .Tag(1, "SVN0902").Employee(10, "Nguyễn Văn An", [1], departmentId: 5, departmentName: "Line 1");
    readonly WebApplicationFactory<Program> app;

    public PortalGridTests(HubFactory factory)
    {
        app = stub.Use(factory);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HubDbContext>();
        if (db.Tools.Any())
            return;
        Tool T(string name, string? group, int order, bool isPublic = true, bool active = true, string url = "https://example.test/x",
            string color = "green", string icon = "tabler-barcode") => new()
            {
                Name = name,
                Url = url,
                GroupName = group,
                SortOrder = order,
                IsPublic = isPublic,
                IsActive = active,
                Color = color,
                Icon = icon,
                CreatedAt = HubClock.Now,
                UpdatedAt = HubClock.Now,
            };
        var dept = T("Kế hoạch line", "Sản xuất", 2, isPublic: false);
        dept.Access.Add(new ToolAccess { Kind = ToolAccessKinds.Department, Value = "5", Label = "Line 1", CreatedAt = HubClock.Now, CreatedBy = "t" });
        var mine = T("Bảng lương", "Nhân sự", 1, isPublic: false);
        mine.Access.Add(new ToolAccess { Kind = ToolAccessKinds.Employee, Value = "SVN0902", Label = "An", CreatedAt = HubClock.Now, CreatedBy = "t" });
        var other = T("Của người khác", "Nhân sự", 2, isPublic: false);
        other.Access.Add(new ToolAccess { Kind = ToolAccessKinds.Employee, Value = "SVN0903", Label = "B", CreatedAt = HubClock.Now, CreatedBy = "t" });
        db.Tools.AddRange(
            T("Toast", "Sản xuất", 1, url: "https://toast.example.test/toast"),
            T("Sổ tay", null, 1),
            T("Đã tắt", "Sản xuất", 0, active: false),
            T("Link độc", "Sản xuất", 3, url: "javascript:alert(1)"),
            T("Màu lạ", "Báo cáo", 1, color: "x\" style=\"y", icon: "bad icon"),
            dept, mine, other);
        db.SaveChanges();
    }

    public void Dispose() => app.Dispose();

    HttpClient Client() => app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    static List<string> TileNames(string html) =>
        Regex.Matches(html, "<span class=\"hub-tile-name\">([^<]*)</span>").Select(m => m.Groups[1].Value).ToList();

    static List<string> GroupTitles(string html) =>
        Regex.Matches(html, "<h2 class=\"hub-group-title\">\\s*<span>([^<]*)</span>").Select(m => m.Groups[1].Value).ToList();

    async Task<HttpClient> SignedInAsync()
    {
        var client = Client();
        string token = HubFactory.Token(await client.GetStringAsync("/"));
        await client.PostAsync("/enter", new FormUrlEncodedContent(new Dictionary<string, string> { ["digits"] = "0902", ["__RequestVerificationToken"] = token }));
        return client;
    }

    [Fact]
    public async Task Anonymous_sees_public_tools_grouped_with_other_last()
    {
        string html = await Client().GetStringAsync("/");
        Assert.Equal(["Màu lạ", "Toast", "Sổ tay"], TileNames(html));
        Assert.Equal(["Báo cáo", "Sản xuất", "Khác"], GroupTitles(html));
        Assert.Contains("id=\"pt-enter\"", html);
    }

    [Fact]
    public async Task Employee_sees_department_and_personal_tools_not_others()
    {
        string html = await (await SignedInAsync()).GetStringAsync("/");
        Assert.Contains("Nguyễn Văn An", html);
        Assert.Equal(["Màu lạ", "Bảng lương", "Toast", "Kế hoạch line", "Sổ tay"], TileNames(html));
        Assert.Equal(["Báo cáo", "Nhân sự", "Sản xuất", "Khác"], GroupTitles(html));
        Assert.DoesNotContain("Của người khác", html);
    }

    [Fact]
    public async Task Viindoo_down_with_cookie_shows_public_only()
    {
        var client = await SignedInAsync();
        stub.Failing = true;
        ((MemoryCache)app.Services.GetRequiredService<IMemoryCache>()).Compact(1.0);
        try
        {
            string html = await client.GetStringAsync("/");
            Assert.Equal(["Màu lạ", "Toast", "Sổ tay"], TileNames(html));
            Assert.Contains(Res.Vi(PortalController.ViindooUnavailableMessage), html);
        }
        finally
        {
            stub.Failing = false;
            ((MemoryCache)app.Services.GetRequiredService<IMemoryCache>()).Compact(1.0);
        }
    }

    [Fact]
    public async Task Tiles_open_in_new_tab_with_icon_color_and_search_name()
    {
        string html = await Client().GetStringAsync("/");
        var toast = Regex.Match(html, "<a class=\"hub-tile\"[^>]*data-name=\"Toast\"[^>]*>[\\s\\S]*?</a>").Value;
        Assert.Contains("href=\"https://toast.example.test/toast\"", toast);
        Assert.Contains("target=\"_blank\"", toast);
        Assert.Contains("rel=\"noopener noreferrer\"", toast);
        Assert.Contains("hub-color-green", toast);
        Assert.Contains("ti tabler-barcode", toast);
    }

    [Fact]
    public async Task Unsafe_url_inactive_and_bad_style_values_are_not_rendered()
    {
        string html = await Client().GetStringAsync("/");
        Assert.DoesNotContain("javascript:", html);
        Assert.DoesNotContain("Link độc", html);
        Assert.DoesNotContain("Đã tắt", html);
        var odd = Regex.Match(html, "<a class=\"hub-tile\"[^>]*data-name=\"Màu lạ\"[^>]*>[\\s\\S]*?</a>").Value;
        Assert.Contains("hub-color-blue", odd);
        Assert.Contains("ti tabler-apps", odd);
    }

    static async Task EnglishAsync(HttpClient client)
    {
        string token = HubFactory.Token(await client.GetStringAsync("/"));
        await client.PostAsync("/culture", new FormUrlEncodedContent(new Dictionary<string, string> { ["culture"] = "en", ["__RequestVerificationToken"] = token }));
    }

    [Fact]
    public async Task English_portal_translates_greeting_errors_and_other_group()
    {
        var client = Client();
        await EnglishAsync(client);
        string token = HubFactory.Token(await client.GetStringAsync("/"));
        await client.PostAsync("/enter", new FormUrlEncodedContent(new Dictionary<string, string> { ["digits"] = "9999", ["__RequestVerificationToken"] = token }));
        string failed = await client.GetStringAsync("/");
        Assert.Contains(Res.En("Portal.Err.NotFound"), failed);
        Assert.Contains("Other", GroupTitles(failed));

        token = HubFactory.Token(failed);
        await client.PostAsync("/enter", new FormUrlEncodedContent(new Dictionary<string, string> { ["digits"] = "0902", ["__RequestVerificationToken"] = token }));
        string html = await client.GetStringAsync("/");
        Assert.Contains(Res.En("Portal.Hello"), html);
        Assert.Contains(Res.En("Portal.ChangePerson"), html);
        Assert.Contains("· Line 1", html);
        Assert.Matches("<span class=\"hub-group-count\" data-count=\"\\d+\">\\d+</span>", html);
    }

    [Fact]
    public async Task Footer_shows_version_and_year()
    {
        string html = await Client().GetStringAsync("/");
        Assert.Contains(Res.Vi("Portal.Version", "1.0.0"), html);
        Assert.Contains($"© {HubClock.Now.Year} Sigma", html);
    }

    [Fact]
    public async Task Search_box_empty_state_and_scripts_are_on_the_page()
    {
        var client = Client();
        string html = await client.GetStringAsync("/");
        Assert.Contains("id=\"pt-search\"", html);
        Assert.Matches("<div class=\"hub-empty d-none\" id=\"pt-empty\"[\\s\\S]*?" + Res.Vi("Portal.NoResult"), html);
        Assert.Contains("data-idle-seconds=\"600\"", html);
        Assert.Matches("src=\"/js/portal/portal.js\\?v=", html);
        Assert.Matches("src=\"/js/shared/api.js\\?v=", html);
        Assert.Equal(System.Net.HttpStatusCode.OK, (await client.GetAsync("/js/portal/portal.js")).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.OK, (await client.GetAsync("/js/shared/api.js")).StatusCode);
    }
}
