using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SigmaHub.Web.Data;
using SigmaHub.Web.Features.Portal;
using SigmaHub.Web.Features.Tools;

namespace SigmaHub.Tests;

/// <summary>ADR-003 visibility on a real SQLite DB: every combination, duplicates once (AC-30), no department inheritance (D10).</summary>
public class ToolVisibilityTests(HubFactory factory) : IClassFixture<HubFactory>
{
    static readonly CurrentEmployee An = new("SVN0902", "An", 5, "Line 1");
    static readonly CurrentEmployee NoDepartment = new("SVN0904", "Chi", null, null);

    async Task<HubDbContext> SeedAsync(string prefix)
    {
        var db = factory.Services.CreateScope().ServiceProvider.GetRequiredService<HubDbContext>();
        Tool T(string name, bool isPublic = false, bool active = true, params (string Kind, string Value)[] grants)
        {
            var t = new Tool { Name = prefix + name, Url = "https://example.test/" + name, IsPublic = isPublic, IsActive = active, CreatedAt = HubClock.Now, UpdatedAt = HubClock.Now };
            foreach (var (kind, value) in grants)
                t.Access.Add(new ToolAccess { Kind = kind, Value = value, Label = value, CreatedAt = HubClock.Now, CreatedBy = "t" });
            return t;
        }
        const string D = ToolAccessKinds.Department, E = ToolAccessKinds.Employee;
        db.Tools.AddRange(
            T("public", isPublic: true),
            T("public-off", isPublic: true, active: false),
            T("dept5", grants: (D, "5")),
            T("dept6", grants: (D, "6")),
            T("dept50", grants: (D, "50")),
            T("emp0902", grants: (E, "SVN0902")),
            T("emp0903", grants: (E, "SVN0903")),
            T("emp0902-off", active: false, grants: (E, "SVN0902")),
            T("all-ways", isPublic: true, grants: [(D, "5"), (E, "SVN0902")]),
            T("dept-and-emp", grants: [(D, "5"), (E, "SVN0902")]),
            T("nobody"),
            // An employee code stored as a department value (or vice versa) must not match.
            T("kind-mix", grants: (D, "SVN0902")));
        await db.SaveChangesAsync();
        return db;
    }

    async Task<List<string>> VisibleAsync(HubDbContext db, string prefix, CurrentEmployee? e) =>
        (await ToolVisibility.Query(db, e).Where(t => t.Name.StartsWith(prefix)).Select(t => t.Name).ToListAsync())
            .Select(n => n[prefix.Length..]).Order().ToList();

    [Fact]
    public async Task Anonymous_sees_only_active_public()
    {
        using var db = await SeedAsync("a:");
        Assert.Equal(["all-ways", "public"], await VisibleAsync(db, "a:", null));
    }

    [Fact]
    public async Task Employee_sees_public_department_and_personal_once()
    {
        using var db = await SeedAsync("b:");
        var names = await VisibleAsync(db, "b:", An);
        Assert.Equal(["all-ways", "dept-and-emp", "dept5", "emp0902", "public"], names);
        Assert.Equal(names.Count, names.Distinct().Count());
    }

    [Fact]
    public async Task Employee_without_department_sees_public_and_personal_only()
    {
        using var db = await SeedAsync("c:");
        Assert.Equal(["all-ways", "public"], await VisibleAsync(db, "c:", NoDepartment));
        Assert.Equal(["all-ways", "emp0903", "public"], await VisibleAsync(db, "c:", new("SVN0903", "X", null, null)));
    }

    [Fact]
    public async Task Other_department_and_parent_like_ids_do_not_match()
    {
        using var db = await SeedAsync("d:");
        var names = await VisibleAsync(db, "d:", new("SVN0999", "X", 6, "Line 2"));
        Assert.Equal(["all-ways", "dept6", "public"], names);
    }

    [Fact]
    public async Task Grouped_result_lists_each_tool_once()
    {
        using var db = await SeedAsync("e:");
        var groups = await ToolVisibility.GetGroupsAsync(db, An, english: false, otherLabel: "Khác");
        var ids = groups.SelectMany(g => g.Tools).Select(t => t.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }
}

/// <summary>Pure grouping rules: AC-6, D8, PM-5.</summary>
public class ToolGroupingTests
{
    static ToolTile Tile(int id, string name, string? group, int order = 0) =>
        new(id, name, null, "https://example.test", "tabler-apps", "blue", group, null, order);

    [Fact]
    public void Groups_sorted_by_name_with_other_last()
    {
        var groups = ToolVisibility.Group([Tile(1, "A", "Sản xuất"), Tile(2, "B", null), Tile(3, "C", "Báo cáo"), Tile(4, "D", "Nhân sự")]);
        Assert.Equal(["Báo cáo", "Nhân sự", "Sản xuất", "Khác"], groups.Select(g => g.Name));
        Assert.True(groups[^1].IsOther);
    }

    [Fact]
    public void Same_group_ignores_case_and_outer_spaces_but_not_diacritics()
    {
        var groups = ToolVisibility.Group([Tile(1, "A", "Sản xuất", 2), Tile(2, "B", " sản xuất ", 1), Tile(3, "C", "San xuat")]);
        Assert.Equal(2, groups.Count);
        var merged = groups.Single(g => g.Tools.Count == 2);
        // Display name comes from the tile with the smallest SortOrder
        Assert.Equal("sản xuất", merged.Name);
        Assert.Contains(groups, g => g.Name == "San xuat");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Khác")]
    [InlineData("khác")]
    [InlineData(" KHÁC ")]
    public void Empty_or_khac_goes_to_other_block(string? group)
    {
        var groups = ToolVisibility.Group([Tile(1, "A", group), Tile(2, "B", null)]);
        var other = Assert.Single(groups);
        Assert.True(other.IsOther);
        Assert.Equal("Khác", other.Name);
        Assert.Equal(2, other.Tools.Count);
    }

    [Fact]
    public void Tiles_ordered_by_sort_order_then_name()
    {
        var groups = ToolVisibility.Group([Tile(1, "Zeta", "G", 1), Tile(2, "Beta", "G", 2), Tile(3, "Alpha", "G", 2), Tile(4, "Đăng ký", "G", 2)]);
        Assert.Equal(["Zeta", "Alpha", "Beta", "Đăng ký"], groups.Single().Tools.Select(t => t.Name));
    }

    [Theory]
    [InlineData("https://example.com/a", true)]
    [InlineData("http://10.0.0.5:8080/x", true)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("data:text/html,hi", false)]
    [InlineData("/relative", false)]
    [InlineData("ftp://example.com", false)]
    [InlineData("", false)]
    public void Only_http_urls_are_rendered(string url, bool safe) => Assert.Equal(safe, ToolVisibility.IsSafeUrl(url));

    [Theory]
    [InlineData("tabler-barcode", "tabler-barcode")]
    [InlineData("tabler-x\" onclick=\"a", "tabler-apps")]
    [InlineData("fa-home", "tabler-apps")]
    [InlineData(null, "tabler-apps")]
    public void Icon_falls_back_to_default(string? icon, string expected) => Assert.Equal(expected, ToolPalette.SafeIcon(icon));

    [Theory]
    [InlineData("green", "green")]
    [InlineData("chartreuse", "blue")]
    [InlineData(null, "blue")]
    public void Color_falls_back_to_default(string? color, string expected) => Assert.Equal(expected, ToolPalette.SafeColor(color));

    [Fact]
    public void Every_palette_color_has_a_css_class()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "SigmaHub.sln")))
            dir = dir.Parent;
        string css = File.ReadAllText(Path.Combine(dir.FullName, "src", "SigmaHub.Web", "wwwroot", "css", "site.css"));
        Assert.Equal(12, ToolPalette.Colors.Count);
        foreach (string key in ToolPalette.Colors)
            Assert.Contains($".hub-color-{key} {{", css);
        Assert.True(ToolPalette.IsColor(Tool.DefaultColor));
    }
}
