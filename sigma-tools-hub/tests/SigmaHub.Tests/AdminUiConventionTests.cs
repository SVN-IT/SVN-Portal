using System.Text.RegularExpressions;

namespace SigmaHub.Tests;

/// <summary>
/// T-115 (D26): every admin confirmation goes through js/shared/confirm.js (one SweetAlert2 setup, toast style), and
/// row action buttons use the toast label-template look with a tooltip and an aria-label.
/// </summary>
public class AdminUiConventionTests
{
    static string WebRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "SigmaHub.sln")))
            dir = dir.Parent;
        return Path.Combine(dir.FullName, "src", "SigmaHub.Web", "wwwroot");
    }

    [Fact]
    public void Swal_is_only_called_from_the_shared_confirm_helper()
    {
        string js = Path.Combine(WebRoot(), "js");
        var offenders = Directory.GetFiles(js, "*.js", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(f) != "confirm.js" && File.ReadAllText(f).Contains("Swal.fire"))
            .ToList();
        Assert.Empty(offenders);
        string helper = File.ReadAllText(Path.Combine(js, "shared", "confirm.js"));
        Assert.Contains("buttonsStyling: false", helper);
        Assert.Contains("focusCancel: true", helper);
        Assert.Contains("titleText", helper);   // plain-text title, never HTML
    }

    [Fact]
    public void Confirm_dialog_title_fix_is_in_site_css()
    {
        string css = File.ReadAllText(Path.Combine(WebRoot(), "css", "site.css"));
        Assert.Matches(new Regex(@"\.swal2-container \.swal2-modal\.swal2-popup \.swal2-title \{[^}]*margin-inline: auto"), css);
    }

    [Fact]
    public void Tool_row_buttons_follow_label_template_style()
    {
        string tools = File.ReadAllText(Path.Combine(WebRoot(), "js", "tools", "tools.js"));
        Assert.Contains("class=\"btn btn-sm btn-icon ' + tone", tools);
        Assert.Contains("' title=\"' + label + '\" aria-label=\"' + label + '\"", tools);
        foreach (string tone in new[] { "btn-label-warning", "btn-label-primary", "btn-label-danger" })
            Assert.Contains(tone, tools);
    }
}
