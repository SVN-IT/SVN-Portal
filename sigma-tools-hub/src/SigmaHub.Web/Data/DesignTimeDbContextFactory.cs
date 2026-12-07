using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace SigmaHub.Web.Data;

/// <summary>
/// Used only by the <c>dotnet ef</c> CLI: migrations and scripts are always generated for SQL Server (the real server),
/// even when the dev machine runs SQLite. Never opens a connection.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<HubDbContext>
{
    public HubDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<HubDbContext>()
            .UseSqlServer("Server=.;Database=design_time_only",
                sql => sql.MigrationsHistoryTable(HubDbContext.MigrationsHistoryTable, HubDbContext.Schema))
            .Options);
}
