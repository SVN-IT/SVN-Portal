using SigmaHub.Web.Features.Portal;

namespace SigmaHub.Tests;

public class EmployeeAuthTests
{
    [Theory]
    [InlineData("0902", "SVN0902")]
    [InlineData(" 0902 ", "SVN0902")]
    [InlineData("svn 0902", "SVN0902")]
    [InlineData("SVN0902", "SVN0902")]
    [InlineData("0000", "SVN0000")]
    [InlineData("902", null)]
    [InlineData("09021", null)]
    [InlineData("09a2", null)]
    [InlineData("０９０２", null)]
    [InlineData("SVX0902", null)]
    [InlineData("SVNSVN0902", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Normalize_code(string? input, string? expected) => Assert.Equal(expected, EmployeeAuth.NormalizeCode(input));

    [Fact]
    public void Only_employee_auth_touches_the_employee_cookie()
    {
        // ADR-005: the HubEmployee scheme / claims are used only in EmployeeAuth (Program.cs just registers it).
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "SigmaHub.sln")))
            dir = dir.Parent;
        string web = Path.Combine(dir.FullName, "src", "SigmaHub.Web");
        var offenders = Directory.GetFiles(web, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs") || f.EndsWith(".cshtml"))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(f => Path.GetFileName(f) is not ("EmployeeAuth.cs" or "Program.cs"))
            .Where(f =>
            {
                string text = File.ReadAllText(f);
                return text.Contains("\"HubEmployee\"") || text.Contains("EmployeeAuth.Scheme") || text.Contains("signin_at");
            })
            .ToList();
        Assert.Empty(offenders);
    }
}
