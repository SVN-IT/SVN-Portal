using Microsoft.EntityFrameworkCore;
using SigmaHub.Web.Features.Admins;
using SigmaHub.Web.Features.Signage;
using SigmaHub.Web.Features.Tools;

namespace SigmaHub.Web.Data;

/// <summary>
/// Single DbContext of the hub. Tables live in <c>svn_pentaho.dbo</c> with the <c>Hub_</c> prefix (D13): 3 hub tables + 4 signage tables (REQ-002).
/// </summary>
public sealed class HubDbContext(DbContextOptions<HubDbContext> options) : DbContext(options)
{
    public const string MigrationsHistoryTable = "Hub__EFMigrationsHistory";
    public const string Schema = "dbo";
    public const string TablePrefix = "Hub_";

    public DbSet<Tool> Tools => Set<Tool>();
    public DbSet<ToolAccess> ToolAccess => Set<ToolAccess>();
    public DbSet<HubAdmin> Admins => Set<HubAdmin>();
    public DbSet<SignageMedia> Media => Set<SignageMedia>();
    public DbSet<Playlist> Playlists => Set<Playlist>();
    public DbSet<PlaylistItem> PlaylistItems => Set<PlaylistItem>();
    public DbSet<SignageScreen> Screens => Set<SignageScreen>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema(Schema);

        b.Entity<Tool>(e =>
        {
            e.ToTable(TablePrefix + "Tool");
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.NameEn).HasMaxLength(100);
            e.Property(x => x.Url).HasMaxLength(500);
            e.Property(x => x.Icon).HasMaxLength(50).HasDefaultValue(Tool.DefaultIcon);
            e.Property(x => x.Color).HasMaxLength(20).HasDefaultValue(Tool.DefaultColor);
            e.Property(x => x.GroupName).HasMaxLength(100);
            e.Property(x => x.GroupNameEn).HasMaxLength(100);
            e.Property(x => x.SortOrder).HasDefaultValue(0);
            // Sentinel = true: EF omits the column only when the value is true, so an explicit false is still written.
            e.Property(x => x.IsActive).HasDefaultValue(true).HasSentinel(true);
            e.Property(x => x.IsPublic).HasDefaultValue(false);
            e.Property(x => x.UpdatedBy).HasMaxLength(20);
        });

        b.Entity<ToolAccess>(e =>
        {
            e.ToTable(TablePrefix + "ToolAccess");
            e.Property(x => x.Kind).HasMaxLength(20);
            e.Property(x => x.Value).HasMaxLength(20);
            e.Property(x => x.Label).HasMaxLength(200);
            e.Property(x => x.CreatedBy).HasMaxLength(20);
            e.HasOne(x => x.Tool).WithMany(t => t.Access).HasForeignKey(x => x.ToolId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.ToolId, x.Kind, x.Value }).IsUnique();
            // Portal query filters by (Kind, Value) for the current employee and department.
            e.HasIndex(x => new { x.Kind, x.Value });
        });

        b.Entity<HubAdmin>(e =>
        {
            e.ToTable(TablePrefix + "Admin");
            e.Property(x => x.EmployeeCode).HasMaxLength(7);
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.PasswordHash).HasMaxLength(200);
            e.Property(x => x.CreatedBy).HasMaxLength(20);
            e.HasIndex(x => x.EmployeeCode).IsUnique();
        });

        // Signage (REQ-002). Deleting a media or a playlist removes its items; deleting a playlist frees its screens.
        b.Entity<SignageMedia>(e =>
        {
            e.ToTable(TablePrefix + "Media");
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Kind).HasMaxLength(10);
            e.Property(x => x.StoredFile).HasMaxLength(60);
            e.Property(x => x.ContentType).HasMaxLength(100);
            e.Property(x => x.Tags).HasMaxLength(300);
            e.Property(x => x.CreatedBy).HasMaxLength(20);
            e.HasIndex(x => x.StoredFile).IsUnique();
        });

        b.Entity<Playlist>(e =>
        {
            e.ToTable(TablePrefix + "Playlist");
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Transition).HasMaxLength(10);
            e.Property(x => x.Background).HasMaxLength(20);
            e.Property(x => x.UpdatedBy).HasMaxLength(20);
        });

        b.Entity<PlaylistItem>(e =>
        {
            e.ToTable(TablePrefix + "PlaylistItem");
            e.Property(x => x.Fit).HasMaxLength(10);
            e.HasOne(x => x.Playlist).WithMany(p => p.Items).HasForeignKey(x => x.PlaylistId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Media).WithMany(m => m.Items).HasForeignKey(x => x.MediaId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.PlaylistId, x.SortOrder });
        });

        b.Entity<SignageScreen>(e =>
        {
            e.ToTable(TablePrefix + "Screen");
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Location).HasMaxLength(100);
            e.Property(x => x.TokenHash).HasMaxLength(64);
            e.Property(x => x.NowPlaying).HasMaxLength(200);
            e.Property(x => x.UserAgent).HasMaxLength(300);
            e.Property(x => x.CreatedBy).HasMaxLength(20);
            e.HasOne(x => x.Playlist).WithMany().HasForeignKey(x => x.PlaylistId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.TokenHash).IsUnique();
        });
    }
}
