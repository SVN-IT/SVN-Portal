using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SigmaHub.Tests;
using SigmaHub.Web.Data;
using SigmaHub.Web.Features.Viindoo;

namespace SigmaHub.E2E.Infrastructure;

/// <summary>
/// The real app on a real Kestrel port (a browser cannot talk to TestServer), with its own temp SQLite file and temp Data
/// Protection keys, and Viindoo replaced by <see cref="ViindooStub"/>. The developer's appsettings*.json never takes part
/// and nothing is written to any config file: every key is set through UseSetting, except the super admin, which is
/// passed only through environment variables (see <see cref="TestSuperAdmin"/>).
/// </summary>
public sealed class HubE2EHost : WebApplicationFactory<Program>
{
    IHost? kestrel;

    public ViindooStub Viindoo { get; } = new();
    /// <summary>SQLite file of the Kestrel host (the one the browser talks to and that tests seed).</summary>
    public string DbPath { get; } = Path.Combine(Path.GetTempPath(), $"hub-e2e-{Guid.NewGuid():N}.db");

    /// <summary>The TestServer host WebApplicationFactory insists on gets its own file: two hosts creating the same tables at startup collide.</summary>
    string TestServerDbPath { get; } = Path.Combine(Path.GetTempPath(), $"hub-e2e-ts-{Guid.NewGuid():N}.db");
    public string KeysDir { get; } = Path.Combine(Path.GetTempPath(), $"hub-e2e-keys-{Guid.NewGuid():N}");
    /// <summary>Signage uploads of the test app (REQ-002).</summary>
    public string MediaDir { get; } = Path.Combine(Path.GetTempPath(), $"hub-e2e-media-{Guid.NewGuid():N}");
    public string BaseUrl { get; private set; } = "";

    /// <summary>Services of the Kestrel host (seed data through these, not through <c>Services</c>).</summary>
    public IServiceProvider AppServices => kestrel?.Services ?? throw new InvalidOperationException("Call Start() first.");

    /// <summary>Starts the host (once) and returns its base address, e.g. http://127.0.0.1:5001.</summary>
    public string Start()
    {
        TestSuperAdmin.EnsureEnvironment(); // app config reads the test super admin only from environment variables
        _ = Server; // builds both hosts
        return BaseUrl;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, config) =>
        {
            foreach (var source in config.Sources.OfType<JsonConfigurationSource>()
                         .Where(s => s.Path?.StartsWith("appsettings", StringComparison.OrdinalIgnoreCase) == true).ToList())
                config.Sources.Remove(source);
        });
        builder.UseSetting("Hub:DevSeed", "false");
        builder.UseSetting("ConnectionStrings:HubSqlite", $"Data Source={TestServerDbPath};Pooling=False");
        builder.UseSetting("ConnectionStrings:Hub", "");
        builder.UseSetting("Hub:TimeZone", "Asia/Ho_Chi_Minh");
        builder.UseSetting("Hub:DataProtectionKeysDir", KeysDir);
        builder.UseSetting("Viindoo:Url", "http://viindoo.test");
        builder.UseSetting("Viindoo:Db", "db");
        builder.UseSetting("Viindoo:Login", "u");
        builder.UseSetting("Viindoo:Password", "p");
        builder.UseSetting("Signage:StoragePath", MediaDir);
        builder.ConfigureTestServices(s =>
            s.AddHttpClient(ViindooRpc.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Viindoo));
    }

    /// <summary>
    /// WebApplicationFactory only builds a TestServer host. Build the same host once more on Kestrel (loopback, free port)
    /// so a browser can reach it, then return the TestServer one for <c>Services</c> access (seeding).
    /// </summary>
    protected override IHost CreateHost(IHostBuilder builder)
    {
        var testHost = builder.Build();
        builder.ConfigureWebHost(w =>
        {
            w.UseKestrel(o => o.Listen(IPAddress.Loopback, 0));
            w.UseSetting("ConnectionStrings:HubSqlite", $"Data Source={DbPath};Pooling=False");
        });
        kestrel = builder.Build();
        kestrel.Start();
        BaseUrl = kestrel.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First()
            .Replace("[::]", "127.0.0.1");
        testHost.Start();
        return testHost;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            kestrel?.StopAsync().GetAwaiter().GetResult();
            kestrel?.Dispose();
        }
        base.Dispose(disposing);
        foreach (string db in new[] { DbPath, TestServerDbPath })
            foreach (string file in Directory.GetFiles(Path.GetDirectoryName(db)!, Path.GetFileName(db) + "*"))
                File.Delete(file);
        if (Directory.Exists(KeysDir))
            Directory.Delete(KeysDir, recursive: true);
        if (Directory.Exists(MediaDir))
            Directory.Delete(MediaDir, recursive: true);
    }
}
