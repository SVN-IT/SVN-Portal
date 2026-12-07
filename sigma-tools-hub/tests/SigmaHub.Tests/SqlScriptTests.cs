using System.Text.RegularExpressions;

namespace SigmaHub.Tests;

/// <summary>db/scripts rules from conventions section 7 (same as toast): USE first, 3-part names, idempotent, Hub_ tables only.</summary>
public class SqlScriptTests
{
    static string ScriptsDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "SigmaHub.sln")))
            dir = dir.Parent;
        return Path.Combine(dir!.FullName, "db", "scripts");
    }

    public static TheoryData<string> Scripts()
    {
        var data = new TheoryData<string>();
        foreach (string file in Directory.GetFiles(ScriptsDir(), "*.sql").Order())
            data.Add(Path.GetFileName(file));
        return data;
    }

    static string Read(string name) => File.ReadAllText(Path.Combine(ScriptsDir(), name));

    [Fact]
    public void Init_script_exists() => Assert.True(File.Exists(Path.Combine(ScriptsDir(), "001_Init.sql")));

    [Theory]
    [MemberData(nameof(Scripts))]
    public void Script_starts_with_use_svn_pentaho(string name)
    {
        string sql = Read(name);
        Assert.False(sql.StartsWith('\uFEFF'), "script must not start with a BOM");
        Assert.StartsWith("USE [svn_pentaho];\nGO\n", sql.Replace("\r\n", "\n"));
    }

    [Theory]
    [MemberData(nameof(Scripts))]
    public void Script_uses_three_part_names_except_references(string name)
    {
        foreach (string line in Read(name).Split('\n'))
        {
            string rest = line.Replace("[svn_pentaho].[dbo].[", "").Replace("REFERENCES [dbo].[", "");
            Assert.DoesNotContain("[dbo].[", rest);
            // Foreign keys stay 2-part (same database), as in toast.
            Assert.DoesNotContain("REFERENCES [svn_pentaho].", line);
        }
    }

    [Theory]
    [MemberData(nameof(Scripts))]
    public void Script_only_touches_hub_tables(string name)
    {
        foreach (Match m in Regex.Matches(Read(name), @"\[dbo\]\.\[([^\]]+)\]"))
            Assert.StartsWith("Hub_", m.Groups[1].Value);
    }

    [Fact]
    public void Script_002_adds_two_nullable_english_columns_idempotently()
    {
        string sql = Read("002_AddToolEnglishNames.sql");
        Assert.Contains("ALTER TABLE [svn_pentaho].[dbo].[Hub_Tool] ADD [NameEn] nvarchar(100) NULL;", sql);
        Assert.Contains("ALTER TABLE [svn_pentaho].[dbo].[Hub_Tool] ADD [GroupNameEn] nvarchar(100) NULL;", sql);
        // Only this migration, every statement guarded by the history table; no backfill, no drop
        Assert.Equal(3, Regex.Matches(sql, @"IF NOT EXISTS \(\s*SELECT \* FROM \[svn_pentaho\]\.\[dbo\]\.\[Hub__EFMigrationsHistory\]").Count);
        Assert.Contains("_AddToolEnglishNames', N'8.0.11'", sql);
        Assert.DoesNotContain("_Init'", sql);
        Assert.DoesNotContain("UPDATE ", sql);
        Assert.DoesNotContain("DROP ", sql);
    }

    [Fact]
    public void Script_003_creates_the_signage_tables_idempotently()
    {
        string sql = Read("003_AddSignage.sql");
        foreach (string table in new[] { "Hub_Media", "Hub_Playlist", "Hub_PlaylistItem", "Hub_Screen" })
            Assert.Contains($"CREATE TABLE [svn_pentaho].[dbo].[{table}] (", sql);
        int creates = Regex.Matches(sql, @"CREATE (UNIQUE )?(TABLE|INDEX) ").Count;
        int guards = Regex.Matches(sql, @"IF NOT EXISTS \(\s*SELECT \* FROM \[svn_pentaho\]\.\[dbo\]\.\[Hub__EFMigrationsHistory\]").Count;
        Assert.Equal(creates + 1, guards);
        Assert.Contains("REFERENCES [dbo].[Hub_Playlist] ([Id]) ON DELETE SET NULL", sql);
        Assert.Contains("_AddSignage', N'8.0.11'", sql);
        Assert.DoesNotContain("_AddToolEnglishNames'", sql);
        Assert.DoesNotContain("DROP ", sql);
        Assert.DoesNotContain("ALTER TABLE [svn_pentaho].[dbo].[Hub_Tool]", sql);
    }

    [Fact]
    public void Scripts_are_numbered_in_order()
    {
        var names = Directory.GetFiles(ScriptsDir(), "*.sql").Select(Path.GetFileName).Order().ToList();
        Assert.Equal(["001_Init.sql", "002_AddToolEnglishNames.sql", "003_AddSignage.sql"], names);
    }

    [Fact]
    public void Init_script_is_idempotent_and_creates_three_tables()
    {
        string sql = Read("001_Init.sql");
        Assert.Contains("IF OBJECT_ID(N'[svn_pentaho].[dbo].[Hub__EFMigrationsHistory]') IS NULL", sql);
        foreach (string table in new[] { "Hub_Tool", "Hub_ToolAccess", "Hub_Admin" })
            Assert.Contains($"CREATE TABLE [svn_pentaho].[dbo].[{table}] (", sql);
        int creates = Regex.Matches(sql, @"CREATE (UNIQUE )?(TABLE|INDEX) ").Count;
        int guards = Regex.Matches(sql, @"IF NOT EXISTS \(\s*SELECT \* FROM \[svn_pentaho\]\.\[dbo\]\.\[Hub__EFMigrationsHistory\]").Count;
        // Every CREATE except the history table itself (guarded by OBJECT_ID) sits behind a migration-history guard; +1 for the history INSERT.
        Assert.Equal(creates - 1 + 1, guards);
        Assert.Contains("REFERENCES [dbo].[Hub_Tool] ([Id]) ON DELETE CASCADE", sql);
        Assert.Contains("_Init', N'8.0.11'", sql);
    }
}
