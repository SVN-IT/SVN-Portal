using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;

namespace SigmaHub.Tests;

/// <summary>
/// Runs the app with its own temp SQLite file and temp Data Protection keys. The app's appsettings*.json files are
/// removed from configuration (the developer's local file must not change test results, e.g. Hub:DevSeed or extra
/// Hub:SuperAdmins entries), and every key the app needs is set through UseSetting.
/// </summary>
public sealed class HubFactory : WebApplicationFactory<Program>
{
    public string DbPath { get; } = Path.Combine(Path.GetTempPath(), $"hub-test-{Guid.NewGuid():N}.db");

    /// <summary>Super admin every test app knows (set in memory, never from a file).</summary>
    public const string SuperCode = "SVN0901";
    public const string SuperPassword = "super-pass-901";

    public string KeysDir { get; } = Path.Combine(Path.GetTempPath(), $"hub-test-keys-{Guid.NewGuid():N}");

    /// <summary>Signage upload folder of this test app (REQ-002); never the web project's own folder.</summary>
    public string MediaDir { get; } = Path.Combine(Path.GetTempPath(), $"hub-test-media-{Guid.NewGuid():N}");

    /// <summary>Extra settings for a variant of the app (e.g. a network allow list), applied after the defaults.</summary>
    public Dictionary<string, string?> Overrides { get; } = [];

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, config) =>
        {
            foreach (var source in config.Sources.OfType<JsonConfigurationSource>()
                         .Where(s => s.Path?.StartsWith("appsettings", StringComparison.OrdinalIgnoreCase) == true).ToList())
                config.Sources.Remove(source);
        });
        builder.UseSetting("Hub:DevSeed", "false");
        builder.UseSetting("ConnectionStrings:HubSqlite", $"Data Source={DbPath};Pooling=False");
        builder.UseSetting("ConnectionStrings:Hub", "");
        builder.UseSetting("Hub:TimeZone", "Asia/Ho_Chi_Minh");
        builder.UseSetting("Hub:DataProtectionKeysDir", KeysDir);
        builder.UseSetting("Hub:SuperAdmins:0:EmployeeCode", SuperCode);
        builder.UseSetting("Hub:SuperAdmins:0:Password", SuperPassword);
        builder.UseSetting("Viindoo:Url", "");
        builder.UseSetting("Viindoo:Db", "");
        builder.UseSetting("Viindoo:Login", "");
        builder.UseSetting("Viindoo:Password", "");
        builder.UseSetting("Signage:StoragePath", MediaDir);
        // TestServer requests carry no client address; the network gate has its own tests.
        builder.UseSetting("Signage:AllowedNetworks:0", "*");
        foreach (var (key, value) in Overrides)
            builder.UseSetting(key, value);
    }

    /// <summary>Antiforgery token from a rendered form.</summary>
    public static string Token(string html) =>
        Regex.Match(html, "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        foreach (string file in Directory.GetFiles(Path.GetDirectoryName(DbPath)!, Path.GetFileName(DbPath) + "*"))
            File.Delete(file);
        if (Directory.Exists(KeysDir))
            Directory.Delete(KeysDir, recursive: true);
        if (Directory.Exists(MediaDir))
            Directory.Delete(MediaDir, recursive: true);
    }
}
