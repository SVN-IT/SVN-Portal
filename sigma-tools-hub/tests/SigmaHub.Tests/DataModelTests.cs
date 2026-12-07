using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using SigmaHub.Web.Data;
using SigmaHub.Web.Features.Admins;
using SigmaHub.Web.Features.Tools;

namespace SigmaHub.Tests;

/// <summary>Data model of overview section 4: 3 Hub_ tables, constraints, defaults, and the Init migration staying in sync.</summary>
public class DataModelTests(HubFactory factory) : IClassFixture<HubFactory>
{
    HubDbContext Db() => factory.Services.CreateScope().ServiceProvider.GetRequiredService<HubDbContext>();

    static HubDbContext SqlServerDesignContext() => new DesignTimeDbContextFactory().CreateDbContext([]);

    [Fact]
    public void Model_has_the_hub_and_signage_tables_in_dbo()
    {
        using var db = SqlServerDesignContext();
        var tables = db.Model.GetEntityTypes().Select(e => (e.GetSchema(), e.GetTableName())).OrderBy(t => t.Item2, StringComparer.Ordinal).ToList();
        Assert.Equal([("dbo", "Hub_Admin"), ("dbo", "Hub_Media"), ("dbo", "Hub_Playlist"), ("dbo", "Hub_PlaylistItem"), ("dbo", "Hub_Screen"),
            ("dbo", "Hub_Tool"), ("dbo", "Hub_ToolAccess")], tables);
    }

    [Theory]
    [InlineData(typeof(Tool), nameof(Tool.Name), 100, false)]
    [InlineData(typeof(Tool), nameof(Tool.NameEn), 100, true)]
    [InlineData(typeof(Tool), nameof(Tool.GroupNameEn), 100, true)]
    [InlineData(typeof(Tool), nameof(Tool.Url), 500, false)]
    [InlineData(typeof(Tool), nameof(Tool.Icon), 50, false)]
    [InlineData(typeof(Tool), nameof(Tool.Color), 20, false)]
    [InlineData(typeof(Tool), nameof(Tool.GroupName), 100, true)]
    [InlineData(typeof(Tool), nameof(Tool.UpdatedBy), 20, true)]
    [InlineData(typeof(ToolAccess), nameof(ToolAccess.Kind), 20, false)]
    [InlineData(typeof(ToolAccess), nameof(ToolAccess.Value), 20, false)]
    [InlineData(typeof(ToolAccess), nameof(ToolAccess.Label), 200, false)]
    [InlineData(typeof(HubAdmin), nameof(HubAdmin.EmployeeCode), 7, false)]
    [InlineData(typeof(HubAdmin), nameof(HubAdmin.Name), 200, false)]
    [InlineData(typeof(HubAdmin), nameof(HubAdmin.PasswordHash), 200, false)]
    public void String_columns_match_overview(Type entity, string property, int maxLength, bool nullable)
    {
        using var db = SqlServerDesignContext();
        var p = db.Model.FindEntityType(entity)!.FindProperty(property)!;
        Assert.Equal(maxLength, p.GetMaxLength());
        Assert.Equal(nullable, p.IsNullable);
        Assert.Equal($"nvarchar({maxLength})", p.GetColumnType());
    }

    [Fact]
    public void Indexes_match_overview()
    {
        using var db = SqlServerDesignContext();
        var access = db.Model.FindEntityType(typeof(ToolAccess))!;
        Assert.Contains(access.GetIndexes(), i => i.IsUnique && Names(i) == "ToolId,Kind,Value");
        Assert.Contains(access.GetIndexes(), i => !i.IsUnique && Names(i) == "Kind,Value");
        var admin = db.Model.FindEntityType(typeof(HubAdmin))!;
        Assert.Contains(admin.GetIndexes(), i => i.IsUnique && Names(i) == "EmployeeCode");
        var fk = Assert.Single(access.GetForeignKeys());
        Assert.Equal(DeleteBehavior.Cascade, fk.DeleteBehavior);

        static string Names(IReadOnlyIndex i) => string.Join(",", i.Properties.Select(p => p.Name));
    }

    [Fact]
    public void Migration_snapshot_matches_model()
    {
        // Fails when someone changes the model without adding a migration.
        using var db = SqlServerDesignContext();
        var snapshot = db.GetService<IMigrationsAssembly>().ModelSnapshot!.Model;
        var initialized = db.GetService<IModelRuntimeInitializer>().Initialize(((IMutableModel)snapshot).FinalizeModel());
        var current = db.GetService<IDesignTimeModel>().Model;
        Assert.False(db.GetService<IMigrationsModelDiffer>().HasDifferences(initialized.GetRelationalModel(), current.GetRelationalModel()));
        Assert.Single(db.GetService<IMigrationsAssembly>().Migrations.Keys, k => k.EndsWith("_Init"));
        Assert.Single(db.GetService<IMigrationsAssembly>().Migrations.Keys, k => k.EndsWith("_AddToolEnglishNames"));
        Assert.Single(db.GetService<IMigrationsAssembly>().Migrations.Keys, k => k.EndsWith("_AddSignage"));
    }

    [Fact]
    public async Task Sqlite_dev_db_creates_tables_and_applies_defaults()
    {
        using var db = Db();
        var tool = new Tool { Name = "Toast", Url = "https://example.test/toast", CreatedAt = HubClock.Now, UpdatedAt = HubClock.Now };
        db.Tools.Add(tool);
        await db.SaveChangesAsync();

        var saved = await db.Tools.AsNoTracking().SingleAsync(t => t.Id == tool.Id);
        Assert.True(saved.IsActive);
        Assert.False(saved.IsPublic);
        Assert.Equal(0, saved.SortOrder);
        Assert.Equal(Tool.DefaultIcon, saved.Icon);
        Assert.Null(saved.GroupName);
    }

    [Fact]
    public async Task Explicit_inactive_tool_is_saved_as_inactive()
    {
        // Guards the IsActive sentinel: a DB default of 1 must not swallow an explicit false.
        using var db = Db();
        var tool = new Tool { Name = "Off", Url = "https://example.test/off", IsActive = false, CreatedAt = HubClock.Now, UpdatedAt = HubClock.Now };
        db.Tools.Add(tool);
        await db.SaveChangesAsync();
        Assert.False(await db.Tools.Where(t => t.Id == tool.Id).Select(t => t.IsActive).SingleAsync());
    }

    [Fact]
    public async Task Duplicate_access_for_same_tool_is_rejected()
    {
        using var db = Db();
        var tool = NewTool("Dup");
        tool.Access.Add(Grant(ToolAccessKinds.Employee, "SVN0001"));
        tool.Access.Add(Grant(ToolAccessKinds.Employee, "SVN0001"));
        db.Tools.Add(tool);
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.IsType<SqliteException>(ex.InnerException);
    }

    [Fact]
    public async Task Deleting_tool_deletes_its_access()
    {
        using var db = Db();
        var tool = NewTool("Cascade");
        tool.Access.Add(Grant(ToolAccessKinds.Department, "12"));
        tool.Access.Add(Grant(ToolAccessKinds.Employee, "SVN0002"));
        db.Tools.Add(tool);
        await db.SaveChangesAsync();

        await db.Tools.Where(t => t.Id == tool.Id).ExecuteDeleteAsync();
        Assert.Equal(0, await db.ToolAccess.CountAsync(a => a.ToolId == tool.Id));
    }

    [Fact]
    public async Task Admin_employee_code_is_unique()
    {
        using var db = Db();
        db.Admins.Add(NewAdmin("SVN0903"));
        db.Admins.Add(NewAdmin("SVN0903"));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    static Tool NewTool(string name) =>
        new() { Name = name, Url = "https://example.test/" + name, CreatedAt = HubClock.Now, UpdatedAt = HubClock.Now };

    static ToolAccess Grant(string kind, string value) =>
        new() { Kind = kind, Value = value, Label = value, CreatedAt = HubClock.Now, CreatedBy = "SVN0001" };

    static HubAdmin NewAdmin(string code) => new()
    {
        EmployeeCode = code,
        Name = "Test",
        PasswordHash = "hash",
        PasswordChangedAt = HubClock.Now,
        CreatedAt = HubClock.Now,
        CreatedBy = "SVN0001",
    };
}
