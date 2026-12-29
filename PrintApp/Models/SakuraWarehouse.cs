using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PrintApp.Models;

// Nhập kho / Xuất kho ở /sakura/whlabel — HOÀN TOÀN độc lập với SM_Sakura_Shipment* (PMC Create
// Shipment giữ nguyên, không dùng chung gì). Xem PmcWarehouseService + PrintApp/Sql/
// SM_Sakura_Warehouse_CreateTable.sql cho DDL.
//
// 1 phiếu Nhập kho (InboundCode tự sinh "IN00001") = chọn 1 Product + quét nhiều Pallet vào cùng
// phiếu. Mỗi Pallet lưu SNAPSHOT WorkOrder/Color/Quantity đúng lúc quét — SM_Sakura_CartonLabel_Data
// có thể đổi sau, snapshot mới là nguồn thật để Xuất kho đối chiếu lại.
[Table("SM_Sakura_Warehouse_Inbound")]
public class SakuraWarehouseInbound
{
    [Key]
    public int Id { get; set; }

    [Required]
    [StringLength(20)]
    public string InboundCode { get; set; } = "";

    public int? ProductId { get; set; }

    [Required]
    [StringLength(255)]
    public string ProductName { get; set; } = "";

    [StringLength(50)]
    public string? ProductCode { get; set; }

    // LUÔN = thời điểm bấm Confirm — server tự set (SakuraService.ChinaNow()), không nhận từ client.
    [Required]
    public DateTime CreatedAt { get; set; }

    [StringLength(100)]
    public string? CreatedBy { get; set; }

    public List<SakuraWarehouseInboundPallet> Pallets { get; set; } = new();
}

[Table("SM_Sakura_Warehouse_Inbound_Pallet")]
public class SakuraWarehouseInboundPallet
{
    [Key]
    public int Id { get; set; }

    public int InboundId { get; set; }

    [Required]
    [StringLength(30)]
    public string PalletNumber { get; set; } = "";

    [StringLength(50)]
    public string? WorkOrder { get; set; }

    [StringLength(20)]
    public string? Color { get; set; }

    [Column(TypeName = "decimal(18,3)")]
    public decimal Quantity { get; set; }

    [Required]
    public DateTime ScannedAt { get; set; }

    [StringLength(100)]
    public string? ScannedBy { get; set; }

    // "in_stock" (đang trong kho) / "shipped" (đã xuất kho) — vòng đời của pallet, CHỈ được đổi qua
    // PmcWarehouseService.ConfirmOutboundAsync (-> shipped), không nhận trực tiếp từ client. Một khi
    // đã "shipped" thì KHÔNG có đường quay lại "in_stock" nữa (Xuất kho khoá hoàn toàn sau Confirm —
    // sửa lỗi quét nhầm thì xoá cả phiếu Xuất kho bằng bulk delete rồi quét lại từ đầu, không có Undo
    // từng Pallet). Denormalize để List/Detail Nhập kho hiện trạng thái ngay, khỏi phải JOIN dò bảng
    // Outbound mỗi lần.
    [Required]
    [StringLength(20)]
    public string Status { get; set; } = "in_stock";
}

// 1 phiếu Xuất kho (OutboundCode tự sinh "OUT00001") = quét nhiều Pallet ra (lên xe), KHÔNG cần
// chọn Product trước — mỗi Pallet phải: có thật, đã từng Nhập kho, chưa từng Xuất kho, và dữ liệu
// hiện tại khớp đúng với snapshot lúc Nhập kho (xem PmcWarehouseService.CheckOutboundPalletAsync).
[Table("SM_Sakura_Warehouse_Outbound")]
public class SakuraWarehouseOutbound
{
    [Key]
    public int Id { get; set; }

    [Required]
    [StringLength(20)]
    public string OutboundCode { get; set; } = "";

    // LUÔN = thời điểm bấm Confirm (= lúc pallet chính thức rời kho lên xe) — server tự set.
    [Required]
    public DateTime CreatedAt { get; set; }

    [StringLength(100)]
    public string? CreatedBy { get; set; }

    public List<SakuraWarehouseOutboundPallet> Pallets { get; set; } = new();
}

[Table("SM_Sakura_Warehouse_Outbound_Pallet")]
public class SakuraWarehouseOutboundPallet
{
    [Key]
    public int Id { get; set; }

    public int OutboundId { get; set; }

    // Trỏ ngược về đúng dòng Nhập kho tương ứng — cho phép truy vết "pallet này nhập lúc nào, xuất
    // lúc nào" mà không cần JOIN theo chuỗi PalletNumber.
    public int InboundPalletId { get; set; }

    [Required]
    [StringLength(30)]
    public string PalletNumber { get; set; } = "";

    [StringLength(50)]
    public string? WorkOrder { get; set; }

    [StringLength(20)]
    public string? Color { get; set; }

    [Column(TypeName = "decimal(18,3)")]
    public decimal Quantity { get; set; }

    [Required]
    public DateTime ScannedAt { get; set; }

    [StringLength(100)]
    public string? ScannedBy { get; set; }
}

// Ghi vết mọi lần Undo 1 Pallet Nhập kho / bulk-delete phiếu Nhập kho / bulk-delete phiếu Xuất kho —
// append-only, KHÔNG bao giờ bị xoá/sửa lại (khác với chính bản ghi Inbound/Outbound bị hard-delete),
// để truy vết "ai đã xoá gì, lúc nào" khi cần — xem PmcWarehouseService.LogAuditAsync.
[Table("SM_Sakura_Warehouse_AuditLog")]
public class SakuraWarehouseAuditLog
{
    [Key]
    public int Id { get; set; }

    // "UndoInboundPallet" / "DeleteInbound" / "DeleteOutbound".
    [Required]
    [StringLength(50)]
    public string Action { get; set; } = "";

    [StringLength(20)]
    public string? RecordCode { get; set; }

    [StringLength(30)]
    public string? PalletNumber { get; set; }

    [Required]
    public DateTime PerformedAt { get; set; }

    [StringLength(100)]
    public string? PerformedBy { get; set; }
}
