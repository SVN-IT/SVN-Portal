using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PrintApp.Models;

// Nguồn DUY NHẤT cho mapping Variant Code <-> Color <-> SKU/PV ID <-> Description <-> EAN — thay
// cho hardcode rải rác trước đây ở SakuraService.Variants/VariantColorMap, ZplTemplates.
// CartonColorMeta, ViidooService.ValidColors (xem SerialConfigService — nơi DUY NHẤT đọc bảng này).
// Đổi Description/EAN, hay thêm màu mới -> chỉ INSERT/UPDATE bảng này, KHÔNG cần build lại code.
//
// Cấu trúc SERIAL (Model prefix "RM15A", độ dài từng đoạn Variant/Year/Day/Line/Running) CỐ TÌNH
// KHÔNG đưa vào đây — đó là logic parse chuỗi cố định trong SakuraService (Substring theo vị trí),
// đổi cấu trúc đó luôn cần sửa code dù có "config" hay không, đưa xuống DB chỉ tạo ảo giác
// configurable trong khi thực chất vẫn phải sửa code mới hoạt động đúng.
[Table("SM_Sakura_ProductVariant")]
public class ProductVariant
{
    [Key]
    public int Id { get; set; }

    // Model gắn ở đầu Serial Number (SakuraService.Model) — để riêng cột phòng sau này có nhiều
    // Model khác nhau, hiện tại luôn là "RM15A".
    [Required]
    [StringLength(10)]
    public string ModelPrefix { get; set; } = "RM15A";

    // 2 ký tự ngay sau ModelPrefix trong Serial Number, VD "00".
    [Required]
    [StringLength(2)]
    public string VariantCode { get; set; } = "";

    // Tên màu hiển thị/lưu DB xuyên suốt hệ thống, VD "Blue", "Shibo Leather".
    [Required]
    [StringLength(50)]
    public string ColorName { get; set; } = "";

    // In lên tem Carton Label/Pallet Label/Carton Delivery.
    [Required]
    [StringLength(50)]
    public string SkuPvId { get; set; } = "";

    [Required]
    [StringLength(100)]
    public string Description { get; set; } = "";

    // GTIN-13 — in lên tem Pallet Label/Carton Delivery. Có thể null nếu chưa có (VD màu mới
    // chưa bổ sung xong dữ liệu).
    [StringLength(20)]
    public string? Ean { get; set; }

    // Production Line mặc định khi chọn màu này — "0" cho đa số, "1" cho Shibo Leather.
    // Frontend đọc qua /api/sakura/config/variants để tự set default, không hardcode variant code.
    [Required]
    [StringLength(2)]
    public string DefaultProductionLine { get; set; } = "0";

    // false = ngừng dùng — KHÔNG xoá dòng (giữ nguyên vẹn dữ liệu lịch sử/FK), chỉ ẩn khỏi các
    // danh sách/lookup đang active.
    public bool IsActive { get; set; } = true;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    [StringLength(100)]
    public string? UpdatedBy { get; set; }
}
