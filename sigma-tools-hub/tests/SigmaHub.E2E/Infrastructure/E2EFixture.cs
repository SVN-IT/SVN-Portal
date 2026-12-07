using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using SigmaHub.Web.Data;
using SigmaHub.Web.Features.Tools;
using Xunit;

namespace SigmaHub.E2E.Infrastructure;

/// <summary>One app host + one headless Chromium per test class. Each test gets a fresh browser context (own cookies, localStorage, clock).</summary>
public sealed class E2EFixture : IAsyncLifetime
{
    public HubE2EHost Host { get; } = new();
    public string BaseUrl { get; private set; } = "";
    IPlaywright? playwright;
    IBrowser? browser;

    public async Task InitializeAsync()
    {
        if (BrowserSupport.SkipReason != null)
            return; // tests are skipped; do not start anything
        TestSuperAdmin.EnsureEnvironment();
        BaseUrl = Host.Start();
        playwright = await Playwright.CreateAsync();
        browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
    }

    public async Task DisposeAsync()
    {
        if (browser != null) await browser.CloseAsync();
        playwright?.Dispose();
        Host.Dispose();
    }

    public async Task<IBrowserContext> NewContextAsync()
    {
        var context = await browser!.NewContextAsync(new BrowserNewContextOptions { Locale = "vi-VN", ViewportSize = new() { Width = 1280, Height = 800 } });
        // Tool URLs point at fake hosts; answer them locally so no test touches the network.
        await context.RouteAsync("**/*.tool.test/**", r => r.FulfillAsync(new RouteFulfillOptions { Status = 200, ContentType = "text/html", Body = "<title>tool</title>ok" }));
        context.SetDefaultTimeout(10_000);
        return context;
    }

    /// <summary>Replaces all tools with <paramref name="tools"/> and resets Viindoo to the standard employees.</summary>
    public void Seed(Action<SeedBuilder> build)
    {
        var seed = new SeedBuilder();
        build(seed);
        using var scope = Host.AppServices.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HubDbContext>();
        db.Tools.RemoveRange(db.Tools.ToList());
        db.SaveChanges();
        db.Tools.AddRange(seed.Tools);
        db.SaveChanges();
    }

    public void ResetViindoo()
    {
        var v = Host.Viindoo;
        v.Failing = false;
        v.Delay = TimeSpan.Zero;
        v.Tags.Clear(); v.Employees.Clear(); v.Departments.Clear();
        v.Tag(1, "SVN0902").Tag(2, "SVN0903").Tag(3, "SVN0905")
            .Employee(10, "Nguyễn Văn An", [1], 10, "Sản xuất")
            .Employee(11, "Trần Thị Bình", [2], 20, "Kho")
            .Employee(12, "Lê Văn Cường", [3], 11, "Sản xuất / Lắp ráp")
            .Department(10, "Sản xuất").Department(20, "Kho").Department(11, "Sản xuất / Lắp ráp");
    }

    public sealed class SeedBuilder
    {
        public List<Tool> Tools { get; } = [];

        public Tool Add(string name, string? group = null, int order = 0, bool isPublic = true, bool active = true, string? url = null,
            string color = "blue", string icon = "tabler-apps")
        {
            var t = new Tool
            {
                Name = name,
                GroupName = group,
                SortOrder = order,
                IsPublic = isPublic,
                IsActive = active,
                Color = color,
                Icon = icon,
                Url = url ?? $"https://{Slug(name)}.tool.test/",
                CreatedAt = HubClock.Now,
                UpdatedAt = HubClock.Now,
            };
            Tools.Add(t);
            return t;
        }

        public Tool Dept(string name, int deptId, string? group = null, int order = 0) => WithAccess(Add(name, group, order, isPublic: false), ToolAccessKinds.Department, deptId.ToString());
        public Tool Person(string name, string code, string? group = null, int order = 0) => WithAccess(Add(name, group, order, isPublic: false), ToolAccessKinds.Employee, code);

        public static Tool WithAccess(Tool tool, string kind, string value)
        {
            tool.Access.Add(new ToolAccess { Kind = kind, Value = value, Label = value, CreatedAt = HubClock.Now, CreatedBy = "e2e" });
            return tool;
        }

        static string Slug(string s) => new string(s.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => char.IsAsciiLetterOrDigit(c)).ToArray());
    }
}
