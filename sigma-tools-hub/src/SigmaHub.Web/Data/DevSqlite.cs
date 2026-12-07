using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace SigmaHub.Web.Data;

/// <summary>
/// Dev-only SQLite file (<c>ConnectionStrings:HubSqlite</c>). <c>EnsureCreated</c> never alters an existing file, so the
/// model's create script hash is stored next to the DB in <c>&lt;db&gt;.schema</c>. When the model changes, the old file is
/// renamed to <c>&lt;db&gt;.bak-&lt;time&gt;</c> and a fresh DB is created. Unlike toast, no data is copied back
/// (ADR-001: the hub only needs backup + recreate). The 5 newest backups are kept.
/// </summary>
public static class DevSqlite
{
    public const int KeepBackups = 5;

    /// <summary>Creates or recreates the dev DB. Returns the backup path when the old file was replaced, otherwise null.</summary>
    public static string? EnsureSchema(IServiceProvider services, string connectionString)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HubDbContext>().Database;
        var log = scope.ServiceProvider.GetRequiredService<ILogger<HubDbContext>>();

        string dbFile = Path.GetFullPath(new SqliteConnectionStringBuilder(connectionString).DataSource);
        string schemaFile = dbFile + ".schema";
        string hash = SchemaHash(db.GenerateCreateScript());
        string? oldHash = File.Exists(schemaFile) ? File.ReadAllText(schemaFile).Trim() : null;

        string? backup = null;
        // A file without a .schema marker is treated as a different schema too.
        if (oldHash != hash && File.Exists(dbFile) && HasTables(db))
        {
            backup = Backup(db, dbFile);
            log.LogWarning("Cấu trúc bảng đã thay đổi: đã tạo lại DB chạy thử, file cũ sao lưu ở {Backup}.", backup);
            DeleteOldBackups(dbFile);
        }
        db.EnsureCreated();
        File.WriteAllText(schemaFile, hash);
        return backup;
    }

    public static string SchemaHash(string createScript) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(createScript)));

    // Flush WAL into the main file, close every pooled connection, then move the DB (and drop -wal/-shm leftovers).
    static string Backup(DatabaseFacade db, string dbFile)
    {
        db.ExecuteSqlRaw("PRAGMA wal_checkpoint(TRUNCATE);");
        db.CloseConnection();
        SqliteConnection.ClearAllPools();

        string backup = $"{dbFile}.bak-{HubClock.Now:yyyyMMdd-HHmmss}";
        for (int i = 1; File.Exists(backup); i++)
            backup = $"{dbFile}.bak-{HubClock.Now:yyyyMMdd-HHmmss}-{i}";
        File.Move(dbFile, backup);
        foreach (string suffix in new[] { "-wal", "-shm" })
        {
            if (File.Exists(dbFile + suffix))
                File.Delete(dbFile + suffix);
        }
        return backup;
    }

    static void DeleteOldBackups(string dbFile)
    {
        string dir = Path.GetDirectoryName(dbFile)!;
        foreach (string old in Directory.GetFiles(dir, Path.GetFileName(dbFile) + ".bak-*").OrderDescending().Skip(KeepBackups))
            File.Delete(old);
    }

    static bool HasTables(DatabaseFacade db)
    {
        var conn = db.GetDbConnection();
        conn.Open();
        try
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'";
            return Convert.ToInt64(cmd.ExecuteScalar()) > 0;
        }
        finally
        {
            conn.Close();
        }
    }
}
