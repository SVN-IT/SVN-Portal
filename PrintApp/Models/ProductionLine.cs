using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PrintApp.Models;

// Nguồn DUY NHẤT cho danh sách Production Line hợp lệ + tên hiển thị — thay cho check hardcode
// "line != '0' && line != '1'" trước đây ở SakuraService.GenerateNextSerialsAsync (xem
// SerialConfigService.IsValidProductionLineAsync). Thêm/bớt line vật lý -> chỉ INSERT/UPDATE
// bảng này, KHÔNG cần build lại code.
[Table("SM_Sakura_ProductionLine")]
public class ProductionLine
{
    [Key]
    public int Id { get; set; }

    // Ký tự lưu trong Serial Number (vị trí "line", 1 ký tự) — VD "0", "1".
    [Required]
    [StringLength(2)]
    public string LineIdentifier { get; set; } = "";

    // Tên hiển thị — hiện tại "0" và "1" đều thuộc CÙNG 1 line vật lý "Golden line".
    [Required]
    [StringLength(50)]
    public string LineName { get; set; } = "";

    public bool IsActive { get; set; } = true;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    [StringLength(100)]
    public string? UpdatedBy { get; set; }
}
