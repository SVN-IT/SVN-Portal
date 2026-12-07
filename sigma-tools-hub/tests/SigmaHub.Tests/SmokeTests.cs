using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.DependencyInjection;
using SigmaHub.Web.Data;

namespace SigmaHub.Tests;

/// <summary>App boots, both layouts render, Vuexy assets are served, links are resolved.</summary>
public class SmokeTests(HubFactory factory) : IClassFixture<HubFactory>
{
    HttpClient Client() => factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    [Fact]
    public async Task Root_renders_portal_layout_without_sidebar()
    {
        var res = await Client().GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        string html = await res.Content.ReadAsStringAsync();
        Assert.Contains("data-layout=\"portal\"", html);
        Assert.Contains("Sigma Hub", html);
        Assert.DoesNotContain("layout-menu", html);
    }

    [Fact]
    public async Task Admin_login_renders_admin_layout_without_menu()
    {
        var res = await Client().GetAsync("/admin/account/login");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        string html = await res.Content.ReadAsStringAsync();
        Assert.Contains("data-layout=\"admin\"", html);
        Assert.Contains("Đăng nhập quản trị", html);
        Assert.DoesNotContain("id=\"layout-menu\"", html);
        Assert.Contains("name=\"__RequestVerificationToken\"", html);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/admin/account/login")]
    public async Task Layout_links_are_resolved(string page)
    {
        string html = await Client().GetStringAsync(page);
        Assert.DoesNotContain("\"~/", html);
        Assert.Contains("href=\"/themes/vuexy/vendor/css/core.css\"", html);
        Assert.Contains("data-base=\"/\"", html);
    }

    [Theory]
    [InlineData("/themes/vuexy/vendor/css/core.css")]
    [InlineData("/themes/vuexy/vendor/js/menu.js")]
    [InlineData("/themes/vuexy/js/main.js")]
    [InlineData("/css/site.css")]
    public async Task Static_assets_are_served(string path)
    {
        var res = await Client().GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    [Theory]
    [InlineData("/hub/")]
    [InlineData("/hub/admin/account/login")]
    public async Task Links_follow_path_base_under_sub_path(string page)
    {
        // IIS sub-path deployments set PathBase; every generated link must carry it (conventions section 3).
        using var app = factory.WithWebHostBuilder(b =>
            b.ConfigureServices(s => s.AddSingleton<IStartupFilter>(new PathBaseFilter("/hub"))));
        string html = await app.CreateClient().GetStringAsync(page);
        Assert.Contains("href=\"/hub/themes/vuexy/vendor/css/core.css\"", html);
        Assert.Contains("data-base=\"/hub/\"", html);
        Assert.DoesNotContain("href=\"/themes/", html);
    }

    sealed class PathBaseFilter(string pathBase) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.UsePathBase(pathBase);
            next(app);
        };
    }

    [Fact]
    public void Machine_appsettings_files_are_not_loaded()
    {
        var root = (IConfigurationRoot)factory.Services.GetRequiredService<IConfiguration>();
        Assert.DoesNotContain(root.Providers.OfType<JsonConfigurationProvider>(),
            p => p.Source.Path?.StartsWith("appsettings", StringComparison.OrdinalIgnoreCase) == true);
        Assert.False(root.GetValue<bool>(DevSeed.ConfigKey));
        // Only the in-memory super admin from HubFactory, nothing from a developer file
        Assert.Equal(HubFactory.SuperCode, root["Hub:SuperAdmins:0:EmployeeCode"]);
        Assert.Null(root["Hub:SuperAdmins:1:EmployeeCode"]);
    }

    [Fact]
    public void Tests_use_temp_sqlite_not_machine_config()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HubDbContext>();
        Assert.True(db.Database.IsSqlite());
        Assert.Contains(factory.DbPath, db.Database.GetConnectionString());
        Assert.True(File.Exists(factory.DbPath + ".schema"));
    }
}
