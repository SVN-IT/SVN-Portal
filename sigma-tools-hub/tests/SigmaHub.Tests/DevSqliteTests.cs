using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SigmaHub.Web.Data;

namespace SigmaHub.Tests;

/// <summary>Short DevSqlite: create on first run, keep the file when the schema is unchanged, back up + recreate when it changes.</summary>
[Collection(HubClockCollection.Name)]
public sealed class DevSqliteTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), $"hub-devsqlite-{Guid.NewGuid():N}");
    string DbFile => Path.Combine(dir, "hub-dev.db");
    string Conn => $"Data Source={DbFile};Pooling=False";

    public DevSqliteTests() => Directory.CreateDirectory(dir);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(dir, recursive: true);
    }

    ServiceProvider Services()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
        services.AddDbContext<HubDbContext>(o => o.UseSqlite(Conn));
        return services.BuildServiceProvider();
    }

    [Fact]
    public void First_run_creates_db_and_schema_marker()
    {
        using var sp = Services();
        Assert.Null(DevSqlite.EnsureSchema(sp, Conn));
        Assert.True(File.Exists(DbFile));
        Assert.True(File.Exists(DbFile + ".schema"));
    }

    [Fact]
    public void Unchanged_schema_keeps_existing_file()
    {
        using var sp = Services();
        DevSqlite.EnsureSchema(sp, Conn);
        CreateTable("Keep");
        Assert.Null(DevSqlite.EnsureSchema(sp, Conn));
        Assert.Empty(Backups());
        Assert.True(HasTable("Keep"));
    }

    [Fact]
    public void Changed_schema_backs_up_and_recreates()
    {
        using var sp = Services();
        DevSqlite.EnsureSchema(sp, Conn);
        CreateTable("Old");
        File.WriteAllText(DbFile + ".schema", "different-hash");

        string? backup;
        using (HubClock.Freeze(new DateTimeOffset(2026, 11, 28, 2, 3, 4, TimeSpan.Zero)))
            backup = DevSqlite.EnsureSchema(sp, Conn);

        Assert.Equal(DbFile + ".bak-20261128-090304", backup);
        Assert.True(File.Exists(backup));
        Assert.False(HasTable("Old"));
        Assert.NotEqual("different-hash", File.ReadAllText(DbFile + ".schema"));
    }

    [Fact]
    public void File_without_schema_marker_is_treated_as_changed()
    {
        using var sp = Services();
        CreateTable("Legacy");
        Assert.NotNull(DevSqlite.EnsureSchema(sp, Conn));
        Assert.Single(Backups());
    }

    [Fact]
    public void Only_newest_backups_are_kept()
    {
        using var sp = Services();
        for (int i = 0; i < DevSqlite.KeepBackups + 2; i++)
            File.WriteAllText($"{DbFile}.bak-20260101-00000{i}", "");
        CreateTable("Legacy");

        DevSqlite.EnsureSchema(sp, Conn);

        var left = Backups();
        Assert.Equal(DevSqlite.KeepBackups, left.Length);
        Assert.DoesNotContain(left, f => f.EndsWith("bak-20260101-000000") || f.EndsWith("bak-20260101-000001"));
    }

    string[] Backups() => Directory.GetFiles(dir, "hub-dev.db.bak-*");

    void CreateTable(string name)
    {
        using var conn = new SqliteConnection(Conn);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"CREATE TABLE \"{name}\" (Id INTEGER PRIMARY KEY)";
        cmd.ExecuteNonQuery();
    }

    bool HasTable(string name)
    {
        using var conn = new SqliteConnection(Conn);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = $n";
        cmd.Parameters.AddWithValue("$n", name);
        return Convert.ToInt64(cmd.ExecuteScalar()) > 0;
    }
}
