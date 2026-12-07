using System.Text;
using SigmaHub.Web.Features.Portal;
using SigmaHub.Web.Features.Tools;

namespace SigmaHub.Tests;

/// <summary>ADR-006 data rules: name / group fallback, grouping stays on the Vietnamese group, English fields validation.</summary>
public class ToolLanguageTests
{
    static ToolTile T(int id, string name, string? nameEn, string? group, string? groupEn, int order = 0) =>
        new(id, name, nameEn, "https://example.test", "tabler-apps", "blue", group, groupEn, order);

    [Theory]
    [InlineData(false, "Sổ tay", "Handbook", "Sổ tay")]
    [InlineData(true, "Sổ tay", "Handbook", "Handbook")]
    [InlineData(true, "Sổ tay", null, "Sổ tay")]
    [InlineData(true, "Sổ tay", "  ", "Sổ tay")]
    public void Name_falls_back_to_vietnamese(bool english, string vi, string? en, string expected) =>
        Assert.Equal(expected, ToolText.Pick(english, vi, en));

    [Fact]
    public void Alternate_name_is_the_other_language_for_cross_search()
    {
        var withEn = T(1, "Sổ tay", "Handbook", null, null);
        Assert.Equal("Handbook", withEn.AlternateName(english: false));
        Assert.Equal("Sổ tay", withEn.AlternateName(english: true));
        var viOnly = T(2, "Góp ý", null, null, null);
        Assert.Equal("", viOnly.AlternateName(english: false));
        Assert.Equal("", viOnly.AlternateName(english: true));
    }

    [Fact]
    public void Same_vietnamese_group_stays_one_group_and_takes_the_first_english_label()
    {
        var tiles = new[]
        {
            T(1, "A", null, "Sản xuất", null, order: 1),
            T(2, "B", null, "sản xuất", "Production", order: 2),
            T(3, "C", null, "Sản xuất", "Manufacturing", order: 3),
        };
        var vi = Assert.Single(ToolVisibility.Group(tiles, english: false, otherLabel: "Khác"));
        Assert.Equal("Sản xuất", vi.Name);
        var en = Assert.Single(ToolVisibility.Group(tiles, english: true, otherLabel: "Other"));
        Assert.Equal("Production", en.Name);
        Assert.Equal(3, en.Tools.Count);
    }

    [Fact]
    public void Other_block_uses_the_given_label_and_stays_last_in_both_languages()
    {
        var tiles = new[] { T(1, "A", null, null, null), T(2, "B", null, "khác", null), T(3, "C", null, "Zeta", "Alpha") };
        var en = ToolVisibility.Group(tiles, english: true, otherLabel: "Other");
        Assert.Equal(["Alpha", "Other"], en.Select(g => g.Name));
        Assert.True(en[^1].IsOther);
        Assert.Equal(2, en[^1].Tools.Count);
        Assert.Equal(["Zeta", "Khác"], ToolVisibility.Group(tiles, english: false, otherLabel: "Khác").Select(g => g.Name));
    }

    [Fact]
    public void Groups_and_tiles_sort_by_displayed_names()
    {
        var tiles = new[]
        {
            T(1, "Ăn ca", "Zz lunch", "Bếp", "Kitchen"),
            T(2, "Bảng lương", "Payroll", "Nhân sự", "HR"),
            T(3, "Chấm công", "Attendance", "Nhân sự", "HR"),
        };
        var en = ToolVisibility.Group(tiles, english: true, otherLabel: "Other");
        Assert.Equal(["HR", "Kitchen"], en.Select(g => g.Name));
        Assert.Equal(["Attendance", "Payroll"], en[0].Tools.Select(t => t.DisplayName(true)));
        var vi = ToolVisibility.Group(tiles, english: false, otherLabel: "Khác");
        Assert.Equal(["Bếp", "Nhân sự"], vi.Select(g => g.Name));
        Assert.Equal(["Bảng lương", "Chấm công"], vi[1].Tools.Select(t => t.DisplayName(false)));
    }

    // ---- ToolRequest English fields ----------------------------------------------------------------------------

    static ToolRequest Valid() => new() { Name = "Sổ tay", Url = "https://example.test", GroupName = "Tài liệu" };

    [Fact]
    public void English_fields_are_cleaned_and_empty_means_null()
    {
        var req = Valid();
        req.NameEn = "  Hand\tbook ".Normalize(NormalizationForm.FormD);
        req.GroupNameEn = "   ";
        var v = req.Validate().Values!;
        Assert.Equal("Hand book", v.NameEn);
        Assert.Null(v.GroupNameEn);

        req.NameEn = "";
        req.GroupNameEn = " Documents ";
        v = req.Validate().Values!;
        Assert.Null(v.NameEn);
        Assert.Equal("Documents", v.GroupNameEn);
    }

    [Fact]
    public void English_fields_have_length_limits()
    {
        var req = Valid();
        req.NameEn = new string('a', 101);
        Assert.Equal("Tools.Err.NameEnTooLong", req.Validate().Error!.Key);
        req.NameEn = null;
        req.GroupNameEn = new string('a', 101);
        Assert.Equal("Tools.Err.GroupEnTooLong", req.Validate().Error!.Key);
    }

    [Fact]
    public void English_group_without_vietnamese_group_is_refused_in_both_languages()
    {
        var req = Valid();
        req.GroupName = " ";
        req.GroupNameEn = "Documents";
        var error = req.Validate().Error!;
        Assert.Equal("Tools.Err.GroupEnWithoutGroup", error.Key);
        Assert.Contains("nhóm tiếng Việt", Res.Vi(error));
        Assert.Contains("Vietnamese group", Res.En(error));
    }
}
