using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PrintApp.Models;

// 1 đơn "Create Shipment" ở /sakura/pmc (giống Sale Order Odoo) — được tạo lúc bấm Confirm trên
// form (xem PmcService.CreateShipmentAsync). OrderNumber sinh tự động dạng "S00001" ngay lúc lưu.
// Xem PrintApp/Sql/SM_Sakura_Shipment_CreateTable.sql cho DDL.
[Table("SM_Sakura_Shipment")]
public class SakuraShipment
{
    [Key]
    public int Id { get; set; }

    [Required]
    [StringLength(20)]
    public string OrderNumber { get; set; } = "";

    public int? CustomerId { get; set; }

    [Required]
    [StringLength(255)]
    public string CustomerName { get; set; } = "";

    [StringLength(500)]
    public string? InvoiceAddress { get; set; }

    [StringLength(500)]
    public string? DeliveryAddress { get; set; }

    // Địa chỉ THẬT của Customer lấy từ Odoo (res.partner) — hiện dưới dạng "text phụ" dưới ô
    // Customer lúc nhập liệu (khác với InvoiceAddress/DeliveryAddress ở trên, vốn lưu TÊN Customer
    // theo yêu cầu vận hành). Lưu lại để Detail view hiện lại đúng y như lúc tạo.
    [StringLength(500)]
    public string? CustomerAddress { get; set; }

    [StringLength(100)]
    public string? PoErp { get; set; }

    // LUÔN = thời điểm bấm Confirm — server tự set (VietnamNow()), không nhận từ client.
    [Required]
    public DateTime OrderDate { get; set; }

    public DateTime? ExpirationDate { get; set; }

    [StringLength(20)]
    public string? PaymentTerms { get; set; }

    public DateTime? DeadlineErp { get; set; }

    public string? Notes { get; set; }

    // draft/confirmed/loading/shipped/cancelled — statusbar trên UI. Confirm hiện tại luôn tạo với
    // status "confirmed" (chưa có API chuyển trạng thái thật, xem ghi chú ở Pmc.cshtml).
    [Required]
    [StringLength(20)]
    public string Status { get; set; } = "confirmed";

    [Required]
    public DateTime CreatedAt { get; set; }

    [StringLength(100)]
    public string? CreatedBy { get; set; }

    // Audit lần bấm "Mark Shipped" thật (PmcWhService.MarkShippedAsync) — khác CreatedAt/CreatedBy
    // (lúc PMC Confirm tạo phiếu).
    public DateTime? ShippedAt { get; set; }

    [StringLength(100)]
    public string? ShippedBy { get; set; }

    // Audit Sửa (PmcService.UpdateShipmentAsync)/Huỷ (CancelShipmentAsync) — cùng nguyên tắc với
    // ShippedAt/ShippedBy ở trên, chỉ ghi lần gần nhất (không phải lịch sử đầy đủ từng lần sửa).
    public DateTime? UpdatedAt { get; set; }

    [StringLength(100)]
    public string? UpdatedBy { get; set; }

    public DateTime? CancelledAt { get; set; }

    [StringLength(100)]
    public string? CancelledBy { get; set; }

    // Soft-delete (đúng quy ước sẵn có của hệ thống, xem CartonSnScanLog.IsDeleted) — Delete ở PMC
    // List giờ CHỈ đánh dấu, không xoá thật, để còn tra cứu/khôi phục thủ công qua DB khi cần.
    public bool IsDeleted { get; set; }

    public DateTime? DeletedAt { get; set; }

    [StringLength(100)]
    public string? DeletedBy { get; set; }

    public List<SakuraShipmentLine> Lines { get; set; } = new();
}

// 1 dòng Order Lines (Product/Description/Quantity/Unit) thuộc 1 SakuraShipment.
[Table("SM_Sakura_Shipment_Line")]
public class SakuraShipmentLine
{
    [Key]
    public int Id { get; set; }

    public int ShipmentId { get; set; }

    public int LineIndex { get; set; }

    public int? ProductId { get; set; }

    [Required]
    [StringLength(255)]
    public string ProductName { get; set; } = "";

    [StringLength(500)]
    public string? Description { get; set; }

    [Column(TypeName = "decimal(18,3)")]
    public decimal Quantity { get; set; }

    [StringLength(50)]
    public string? Unit { get; set; }

    // Tự tách từ ProductName ("[default_code] name") ngay lúc PMC bấm Confirm — xem
    // PmcService.ExtractProductCode. Dùng để WH đối chiếu Pallet <-> Order Line theo mã sản phẩm
    // (KHÔNG theo WO, vì PMC không khai WO ở dòng nào cả — xem PmcWhService.ScanPalletAsync).
    [StringLength(50)]
    public string? ProductCode { get; set; }

    // CHỈ được cộng dồn qua WH quét Pallet (PmcWhService.ScanPalletAsync), không nhận trực tiếp từ
    // client. DeliveredQty == Quantity mới coi là dòng này đã giao đủ.
    [Column(TypeName = "decimal(18,3)")]
    public decimal DeliveredQty { get; set; }

    public List<SakuraShipmentLineScan> Scans { get; set; } = new();
}

// Audit trail 1 lần WH quét 1 Pallet Number vào 1 SakuraShipmentLine — cho phép gỡ (undo) ĐÚNG lần
// quét nhầm mà không đụng tới các lần quét đúng khác của cùng dòng (xem PmcWhService.UndoScanAsync).
[Table("SM_Sakura_Shipment_Line_Scan")]
public class SakuraShipmentLineScan
{
    [Key]
    public int Id { get; set; }

    public int ShipmentLineId { get; set; }

    [Required]
    [StringLength(30)]
    public string PalletNumber { get; set; } = "";

    [StringLength(50)]
    public string? WorkOrder { get; set; }

    [Column(TypeName = "decimal(18,3)")]
    public decimal QuantityScanned { get; set; }

    [Required]
    public DateTime ScannedAt { get; set; }

    [StringLength(100)]
    public string? ScannedBy { get; set; }
}
