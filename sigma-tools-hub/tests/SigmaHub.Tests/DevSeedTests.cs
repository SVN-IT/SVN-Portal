using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SigmaHub.Web.Data;

namespace SigmaHub.Tests;

/// <summary>DevSeed: sample tools for the SQLite dev DB only, flag-controlled, never twice, never on SQL Server.</summary>
public sealed class DevSeedTests : IDisposable
{
    readonly string file = Path.Combine(Path.GetTempPath(), $"hub-seed-{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (string f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(file) + "*"))
            File.Delete(f);
    }

    static ServiceProvider Services(Action<DbContextOptionsBuilder> configure)
    {
        var s = new ServiceCollection();
        s.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        s.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
        s.AddDbContext<HubDbContext>(configure);
        return s.BuildServiceProvider();
    }

    [Fact]
    public void Seeds_empty_sqlite_once()
    {
        string conn = $"Data Source={file};Pooling=False";
        using var sp = Services(o => o.UseSqlite(conn));
        DevSqlite.EnsureSchema(sp, conn);

        int inserted = DevSeed.Run(sp);
        Assert.True(inserted > 5);
        Assert.Equal(0, DevSeed.Run(sp));

        using var db = sp.CreateScope().ServiceProvider.GetRequiredService<HubDbContext>();
        Assert.Equal(inserted, db.Tools.Count());
        Assert.All(db.Tools.ToList(), t => Assert.StartsWith("https://example.com/", t.Url));
        Assert.Contains(db.Tools, t => !t.IsActive);
        Assert.Contains(db.Tools, t => !t.IsPublic);
    }

    [Fact]
    public void Refuses_to_run_on_sql_server()
    {
        using var sp = Services(o => o.UseSqlServer("Server=.;Database=never_opened"));
        Assert.Throws<InvalidOperationException>(() => DevSeed.Run(sp));
    }

    [Fact]
    public void Example_config_ships_with_seed_off()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "SigmaHub.sln")))
            dir = dir.Parent;
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder();
        Microsoft.Extensions.Configuration.JsonConfigurationExtensions.AddJsonFile(config,
            Path.Combine(dir.FullName, "src", "SigmaHub.Web", "appsettings.example.json"));
        Assert.Equal("False", config.Build()[DevSeed.ConfigKey], ignoreCase: true);
    }
}
