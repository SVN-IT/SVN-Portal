using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PrintApp.Models;

// Bảng dùng chung cho CẢ 3 trạm FQC (FQC02, FQC04, FQCBP) — trạm nào được ghi trong
// cột Station, không phải 3 bảng riêng. Bảng đã tồn tại sẵn trong SQL Server (không
// migrate từ đây).
[Table("SM_FQCBP_H")]
public class FqcCheckLog
{
    [Key]
    public int Id { get; set; }

    [StringLength(50)]
    public string WorkOrder { get; set; } = "";

    [StringLength(20)]
    public string SerialNumber { get; set; } = "";

    [StringLength(20)]
    public string? Color { get; set; }

    [StringLength(10)]
    public string Status { get; set; } = "";

    public DateTime Timeline { get; set; }

    [StringLength(50)]
    public string? NgCode { get; set; }

    [StringLength(200)]
    public string? NgReason { get; set; }

    [StringLength(500)]
    public string? NgDescription { get; set; }

    [Column("Item_code")]
    [StringLength(50)]
    public string? ItemCode { get; set; }

    [StringLength(20)]
    public string Station { get; set; } = "";
}
