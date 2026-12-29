using Microsoft.EntityFrameworkCore;
using PrintApp.Models;

namespace PrintApp.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<AstroLabelData> AstroLabelDatas { get; set; }
    public DbSet<PrinterInfo> PrinterInfos { get; set; }
    public DbSet<SVNToastSerialInfo> SVNToastSerialInfos { get; set; }
    public DbSet<SnLabelPrint> SnLabelPrints { get; set; }
    public DbSet<SnLabelScanLog> SnLabelScanLogs { get; set; }
    public DbSet<SakuraZplTemplate> SakuraZplTemplates { get; set; }
    public DbSet<SvnDefectCookie> SvnDefectCookies { get; set; }
    public DbSet<BackPanelLaserLog> BackPanelLaserLogs { get; set; }
    public DbSet<MiddleDimensionCheckResult> MiddleDimensionCheckResults { get; set; }
    public DbSet<ProductionInputLog> ProductionInputLogs { get; set; }
    public DbSet<MiddleLog> MiddleLogs { get; set; }
    public DbSet<FqcCheckLog> FqcCheckLogs { get; set; }
    public DbSet<OtdRawData> OtdRawDatas { get; set; }
    public DbSet<CartonSnScanLog> CartonSnScanLogs { get; set; }
    public DbSet<SmPrinterInfo> SmPrinterInfos { get; set; }
    public DbSet<ExternalPrintQueueItem> ExternalPrintQueueItems { get; set; }
    public DbSet<UserPermission> UserPermissions { get; set; }
    public DbSet<LabelPvidEanLog> LabelPvidEanLogs { get; set; }
    public DbSet<CartonUnpackLog> CartonUnpackLogs { get; set; }
    public DbSet<SerialNumberRework> SerialNumberReworks { get; set; }
    public DbSet<UserActivityLog> UserActivityLogs { get; set; }
    public DbSet<SakuraRolePermission> SakuraRolePermissions { get; set; }
    public DbSet<ProductVariant> ProductVariants { get; set; }
    public DbSet<ProductionLine> ProductionLines { get; set; }
    public DbSet<SakuraShipment> SakuraShipments { get; set; }
    public DbSet<SakuraShipmentLine> SakuraShipmentLines { get; set; }
    public DbSet<SakuraShipmentLineScan> SakuraShipmentLineScans { get; set; }
    public DbSet<SakuraWarehouseInbound> SakuraWarehouseInbounds { get; set; }
    public DbSet<SakuraWarehouseInboundPallet> SakuraWarehouseInboundPallets { get; set; }
    public DbSet<SakuraWarehouseOutbound> SakuraWarehouseOutbounds { get; set; }
    public DbSet<SakuraWarehouseOutboundPallet> SakuraWarehouseOutboundPallets { get; set; }
    public DbSet<SakuraWarehouseAuditLog> SakuraWarehouseAuditLogs { get; set; }
    public DbSet<UnpackCheckLog> UnpackCheckLogs { get; set; }
    public DbSet<PalletInfoConfirmLog> PalletInfoConfirmLogs { get; set; }
    public DbSet<QrSnPrintLog> QrSnPrintLogs { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SVNToastSerialInfo>()
            .HasKey(x => x.SerialNumber);

        modelBuilder.Entity<SnLabelPrint>(e =>
        {
            e.HasIndex(x => x.SerialNumber).IsUnique();
            e.HasIndex(x => new { x.ProductionDate, x.ProductionLine, x.Variant, x.RunningNumberInt })
                .HasDatabaseName("IX_SM_SNLabelPrint_Counter");
        });

        modelBuilder.Entity<CartonSnScanLog>(e =>
        {
            // Serial giờ là chuỗi CSV nhiều serial/carton trong 1 dòng -> không unique theo cột
            // này nữa (kiểm tra trùng serial dùng LIKE, xem SakuraService.IsCartonSerialAlreadyUsedAsync).
            e.HasIndex(x => x.WorkOrder);
        });

        modelBuilder.Entity<SakuraZplTemplate>(e =>
        {
            e.HasIndex(x => x.TemplateKey).IsUnique();
        });

        modelBuilder.Entity<UserPermission>(e =>
        {
            e.HasIndex(x => x.Username).IsUnique();
        });

        modelBuilder.Entity<CartonUnpackLog>(e =>
        {
            e.HasIndex(x => x.CartonNumber);
            e.HasIndex(x => x.SerialNumber);
        });

        modelBuilder.Entity<SerialNumberRework>(e =>
        {
            e.HasIndex(x => x.SerialNumber);
        });

        modelBuilder.Entity<FqcCheckLog>(e =>
        {
            e.HasIndex(x => x.SerialNumber);
        });

        modelBuilder.Entity<OtdRawData>(e =>
        {
            e.HasIndex(x => x.SyncTargetDate);
        });

        modelBuilder.Entity<SakuraRolePermission>(e =>
        {
            e.HasIndex(x => new { x.Role, x.FeatureKey }).IsUnique();
        });

        modelBuilder.Entity<ProductVariant>(e =>
        {
            e.HasIndex(x => new { x.ModelPrefix, x.VariantCode }).IsUnique();
            e.HasIndex(x => new { x.ModelPrefix, x.ColorName }).IsUnique();
        });

        modelBuilder.Entity<ProductionLine>(e =>
        {
            e.HasIndex(x => x.LineIdentifier).IsUnique();
        });

        modelBuilder.Entity<SakuraShipment>(e =>
        {
            e.HasIndex(x => x.OrderNumber).IsUnique();
            e.HasIndex(x => x.CreatedAt);
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.ShipmentId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SakuraShipmentLine>(e =>
        {
            e.HasIndex(x => x.ShipmentId);
            e.HasMany(x => x.Scans).WithOne().HasForeignKey(s => s.ShipmentLineId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SakuraShipmentLineScan>(e =>
        {
            e.HasIndex(x => x.ShipmentLineId);
            e.HasIndex(x => x.PalletNumber);
        });

        modelBuilder.Entity<SakuraWarehouseInbound>(e =>
        {
            e.HasIndex(x => x.InboundCode).IsUnique();
            e.HasIndex(x => x.CreatedAt);
            e.HasMany(x => x.Pallets).WithOne().HasForeignKey(p => p.InboundId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SakuraWarehouseInboundPallet>(e =>
        {
            e.HasIndex(x => x.InboundId);
            // UNIQUE — 1 Pallet vật lý chỉ được Nhập kho đúng 1 lần, ở bất kỳ phiếu nào (lớp chặn
            // cuối cùng ở tầng DB, phòng race ngoài check ở PmcWarehouseService.CheckInboundPalletAsync).
            e.HasIndex(x => x.PalletNumber).IsUnique();
            e.HasIndex(x => x.Status);
        });

        modelBuilder.Entity<SakuraWarehouseOutbound>(e =>
        {
            e.HasIndex(x => x.OutboundCode).IsUnique();
            e.HasIndex(x => x.CreatedAt);
            e.HasMany(x => x.Pallets).WithOne().HasForeignKey(p => p.OutboundId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SakuraWarehouseOutboundPallet>(e =>
        {
            e.HasIndex(x => x.OutboundId);
            e.HasIndex(x => x.PalletNumber);
            e.HasIndex(x => x.InboundPalletId);
        });

        modelBuilder.Entity<SakuraWarehouseAuditLog>(e =>
        {
            e.HasIndex(x => x.PerformedAt);
            e.HasIndex(x => x.RecordCode);
        });

        modelBuilder.Entity<QrSnPrintLog>(e =>
        {
            e.HasIndex(x => x.SerialNumber).IsUnique();
            e.HasIndex(x => new { x.ProductionDate, x.ProductionLine, x.Variant, x.RunningNumberInt })
                .HasDatabaseName("IX_SM_QrSNPrintLog_Counter");
            e.HasIndex(x => x.WorkOrder);
        });
    }
}