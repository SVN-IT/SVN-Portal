using System.Text;
using SigmaHub.Web.Features.Tools;

namespace SigmaHub.Tests;

/// <summary>Server-side tool validation (AC-21, AC-22, AC-23) and palette lists (D7).</summary>
public class ToolRequestTests
{
    static ToolRequest Valid() => new() { Name = "Toast", Url = "https://toast.example.test/toast", Icon = "tabler-barcode", Color = "orange" };

    [Fact]
    public void Valid_request_is_accepted_with_defaults()
    {
        var (v, error) = new ToolRequest { Name = " Toast ", Url = " https://example.test " }.Validate();
        Assert.Null(error);
        Assert.Equal(new ToolRequest.Values("Toast", null, "https://example.test", Tool.DefaultIcon, Tool.DefaultColor, null, null, 0, true), v);
    }

    [Theory]
    [InlineData(null, "Vui lòng nhập tên tool.")]
    [InlineData("", "Vui lòng nhập tên tool.")]
    [InlineData("   \t ", "Vui lòng nhập tên tool.")]
    public void Name_is_required(string? name, string message)
    {
        var req = Valid();
        req.Name = name;
        Assert.Equal(message, Res.Vi(req.Validate().Error!));
    }

    [Fact]
    public void Name_longer_than_100_is_rejected()
    {
        var req = Valid();
        req.Name = new string('a', 101);
        Assert.Contains("tối đa 100", Res.Vi(req.Validate().Error!));
        req.Name = new string('a', 100);
        Assert.Null(req.Validate().Error);
    }

    [Theory]
    [InlineData("https://example.test/a?b=1", true)]
    [InlineData("http://10.0.0.5:8080/report", true)]
    [InlineData("HTTPS://EXAMPLE.TEST", true)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("JavaScript:alert(1)", false)]
    [InlineData("data:text/html,<b>x</b>", false)]
    [InlineData("ftp://example.test", false)]
    [InlineData("/relative/path", false)]
    [InlineData("example.test", false)]
    [InlineData("http://", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Url_must_be_absolute_http(string? url, bool ok)
    {
        var req = Valid();
        req.Url = url;
        Assert.Equal(ok, req.Validate().Error == null);
    }

    [Fact]
    public void Url_longer_than_500_is_rejected()
    {
        var req = Valid();
        req.Url = "https://example.test/" + new string('a', 480);
        Assert.Contains("tối đa 500", Res.Vi(req.Validate().Error!));
    }

    [Theory]
    [InlineData("tabler-barcode", true)]
    [InlineData("tabler-alien", false)]          // a real Tabler icon, but not in the curated list
    [InlineData("tabler-x\" onclick=\"a", false)]
    [InlineData("fa-home", false)]
    public void Icon_must_be_in_curated_list(string icon, bool ok)
    {
        var req = Valid();
        req.Icon = icon;
        Assert.Equal(ok, req.Validate().Error == null);
    }

    [Theory]
    [InlineData("green", true)]
    [InlineData("chartreuse", false)]
    [InlineData("#ff0000", false)]
    public void Color_must_be_in_palette(string color, bool ok)
    {
        var req = Valid();
        req.Color = color;
        Assert.Equal(ok, req.Validate().Error == null);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("  Sản   xuất ", "Sản xuất")]
    [InlineData("Báo\tcáo\n", "Báo cáo")]
    public void Group_is_trimmed_and_empty_means_other(string? group, string? expected)
    {
        var req = Valid();
        req.GroupName = group;
        Assert.Equal(expected, req.Validate().Values!.GroupName);
    }

    [Fact]
    public void Name_and_group_are_normalized_to_nfc()
    {
        // T-105 review finding 4: decomposed text (NFD, e.g. pasted from macOS) must equal what is typed normally
        string nfd = "Sản xuất".Normalize(NormalizationForm.FormD);
        Assert.NotEqual("Sản xuất", nfd);
        var req = Valid();
        req.Name = nfd;
        req.GroupName = nfd;
        var v = req.Validate().Values!;
        Assert.Equal("Sản xuất", v.Name);
        Assert.Equal("Sản xuất", v.GroupName);
        Assert.True(v.GroupName!.IsNormalized(NormalizationForm.FormC));
    }

    [Theory]
    [InlineData("Kho\u200B", "Kho")]            // zero-width space
    [InlineData("\u202EKho", "Kho")]            // right-to-left override
    [InlineData("K\u200Dho\uFEFF", "Kho")]     // zero-width joiner, BOM
    public void Invisible_format_characters_are_removed(string group, string expected)
    {
        // Review T-107 #2
        var req = Valid();
        req.GroupName = group;
        req.Name = group;
        var v = req.Validate().Values!;
        Assert.Equal(expected, v.GroupName);
        Assert.Equal(expected, v.Name);
    }

    [Theory]
    [InlineData(100000, false)]
    [InlineData(-100000, false)]
    [InlineData(99999, true)]
    [InlineData(-5, true)]
    public void Sort_order_range(int order, bool ok)
    {
        var req = Valid();
        req.SortOrder = order;
        Assert.Equal(ok, req.Validate().Error == null);
    }

    [Fact]
    public void Every_palette_icon_exists_in_vuexy_font_and_is_unique()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "SigmaHub.sln")))
            dir = dir.Parent;
        string css = File.ReadAllText(Path.Combine(dir.FullName, "src", "SigmaHub.Web", "wwwroot", "themes", "vuexy", "vendor", "fonts", "iconify-icons.css"));
        Assert.InRange(ToolPalette.Icons.Count, 80, 200);
        Assert.Equal(ToolPalette.Icons.Count, ToolPalette.Icons.Distinct().Count());
        Assert.Contains(Tool.DefaultIcon, ToolPalette.Icons);
        foreach (string icon in ToolPalette.Icons)
            Assert.True(css.Contains("." + icon + " {"), $"{icon} is not in iconify-icons.css");
    }
}
