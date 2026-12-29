using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PrintApp.Models;

[Table("SM_QrSNPrintLog")]
public class QrSnPrintLog
{
    [Key]
    public int Id { get; set; }

    [Required]
    [StringLength(20)]
    public string SerialNumber { get; set; } = "";

    [Required]
    [StringLength(10)]
    public string Model { get; set; } = "";

    [Required]
    [StringLength(2)]
    public string Variant { get; set; } = "";

    [Required]
    [StringLength(20)]
    public string Color { get; set; } = "";

    [Required]
    [StringLength(1)]
    public string ProductionLine { get; set; } = "";

    [Column(TypeName = "date")]
    public DateTime ProductionDate { get; set; }

    [Required]
    [StringLength(3)]
    public string RunningNumber { get; set; } = "";

    public int RunningNumberInt { get; set; }

    public DateTime PrintedAt { get; set; }

    [StringLength(100)]
    public string? PrintedBy { get; set; }

    public Guid BatchId { get; set; }

    [StringLength(50)]
    public string? WorkOrder { get; set; }

    // "Auto" | "Manual"
    [StringLength(10)]
    public string Source { get; set; } = "Manual";

    // "sn" = Full SN (15 ký tự, vd RM15A01624000J4)
    // "snmiddle" = Middle SN (11 ký tự, vd A01624000J4)
    [Required]
    [StringLength(10)]
    public string Type { get; set; } = "sn";

    // Full 15-char serial — giống SerialNumber với row "sn", là parent serial với row "snmiddle".
    // Dùng để tái tạo ZPL khi reprint bằng Middle SN mà không cần reconstruct từ string.
    [Required]
    [StringLength(20)]
    public string FullSerial { get; set; } = "";

    public int ReprintCount { get; set; }

    public DateTime? LastReprintedAt { get; set; }

    [StringLength(100)]
    public string? LastReprintedBy { get; set; }

    // "printed" = đã xác nhận in xong | "pending" = đã generate nhưng chưa confirm (WO prints)
    [StringLength(10)]
    public string PrintStatus { get; set; } = "printed";
}

// ── Request / response DTOs ──────────────────────────────────────────────────

public class QrSnPrintRequest
{
    public DateTime Date { get; set; }
    public string Variant { get; set; } = "";
    public string Line { get; set; } = "";
    public int Quantity { get; set; } = 1;
    public string? PrintedBy { get; set; }
    public string? WorkOrder { get; set; }
    public string Source { get; set; } = "Manual";
    public int? WorkOrderTotalQuantity { get; set; }
    // "full" = Full SN only | "both" = Full + Middle | "middle" = Middle SN only
    public string LabelMode { get; set; } = "both";
}

public class QrSnReprintRequest
{
    public string SerialNumber { get; set; } = "";
    public string? ReprintedBy { get; set; }
    public string LabelMode { get; set; } = "both";
}

public class QrSnConfirmBatchRequest
{
    public List<string> Serials { get; set; } = new();
    // "sn" | "snmiddle" | "both"
    public string Type { get; set; } = "sn";
}

public class QrSnPrintMiddleRequest
{
    public string WorkOrder { get; set; } = "";
    public int Quantity { get; set; } = 1;
    public string? ReprintedBy { get; set; }
}

public class QrSnHistoryItemDto
{
    public int Id { get; set; }
    public string SerialNumber { get; set; } = "";
    public string Variant { get; set; } = "";
    public string Color { get; set; } = "";
    public string ProductionLine { get; set; } = "";
    public DateTime ProductionDate { get; set; }
    public DateTime PrintedAt { get; set; }
    public string? PrintedBy { get; set; }
    public Guid BatchId { get; set; }
    public string? WorkOrder { get; set; }
    public string Source { get; set; } = "";
    public string Type { get; set; } = "";
    public string FullSerial { get; set; } = "";
    public int ReprintCount { get; set; }
    public DateTime? LastReprintedAt { get; set; }
}

public class QrSnHistoryPageDto
{
    public List<QrSnHistoryItemDto> Items { get; set; } = new();
    public int TotalCount { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}
