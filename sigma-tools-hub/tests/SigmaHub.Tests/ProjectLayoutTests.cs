using Microsoft.Extensions.Configuration;

namespace SigmaHub.Tests;

/// <summary>Guards the feature-folder layout (no Controllers/, Views/, Areas/) and the gitignore rules from the conventions.</summary>
public class ProjectLayoutTests
{
    static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "SigmaHub.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("SigmaHub.sln not found above the test output folder.");
    }

    static string WebRoot => Path.Combine(RepoRoot(), "src", "SigmaHub.Web");

    [Theory]
    [InlineData("Controllers")]
    [InlineData("Views")]
    [InlineData("Areas")]
    public void Web_project_has_no_mvc_default_folders(string folder) =>
        Assert.False(Directory.Exists(Path.Combine(WebRoot, folder)));

    [Fact]
    public void Feature_views_sit_next_to_controllers()
    {
        Assert.True(File.Exists(Path.Combine(WebRoot, "Features", "Portal", "Index.cshtml")));
        Assert.True(File.Exists(Path.Combine(WebRoot, "Features", "Account", "Login.cshtml")));
        Assert.True(File.Exists(Path.Combine(WebRoot, "Shared", "_Layout.cshtml")));
        Assert.True(File.Exists(Path.Combine(WebRoot, "Shared", "_PortalLayout.cshtml")));
    }

    [Theory]
    [InlineData("publish/")]
    [InlineData("*.zip")]
    [InlineData("src/SigmaHub.Web/appsettings.json")]
    [InlineData("appsettings.Production.json")]
    [InlineData("keys/")]
    public void Gitignore_has_required_rules(string rule)
    {
        var lines = File.ReadAllLines(Path.Combine(RepoRoot(), ".gitignore")).Select(l => l.Trim());
        Assert.Contains(rule, lines);
    }

    [Fact]
    public void Example_config_has_every_key_with_empty_secrets()
    {
        string text = File.ReadAllText(Path.Combine(WebRoot, "appsettings.example.json"));
        var config = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(WebRoot, "appsettings.example.json"))
            .Build();
        foreach (string key in new[] { "ConnectionStrings:Hub", "Viindoo:Url", "Viindoo:Db", "Viindoo:Login", "Viindoo:Password",
                     "Hub:SuperAdmins:0:EmployeeCode", "Hub:SuperAdmins:0:Password", "Hub:DataProtectionKeysDir" })
        {
            Assert.True(config.GetSection(key).Exists(), $"missing key {key}");
            Assert.Equal("", config[key]);
        }
        Assert.Equal("Asia/Ho_Chi_Minh", config["Hub:TimeZone"]);
        Assert.False(string.IsNullOrEmpty(config["ConnectionStrings:HubSqlite"]));
        Assert.DoesNotContain("Password=", text);
    }
}
