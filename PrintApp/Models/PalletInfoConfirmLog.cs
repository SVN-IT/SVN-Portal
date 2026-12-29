using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PrintApp.Models;

// Ghi lại mỗi lần 1 tài khoản bấm "Confirm & Continue" trên modal cảnh báo thiếu PO Number/
// Inbound Reference/Warehouse Reference/Delivery Address (palletInfoConfirmOverlay ở
// CartonSN.cshtml) — hành động này cho phép in tem Carton/Carton Delivery/Pallet dù thiếu dữ
// liệu nên cần audit rõ ai bấm, lúc nào, thiếu đúng những trường nào tại thời điểm đó. Xem
// SakuraController.LogPalletInfoConfirm / SakuraService.LogPalletInfoConfirmAsync.
[Table("SM_Sakura_PalletInfoConfirm_Log")]
public class PalletInfoConfirmLog
{
    [Key]
    public int Id { get; set; }

    [Required]
    [StringLength(50)]
    public string WorkOrder { get; set; } = "";

    // Tên các trường còn thiếu tại thời điểm confirm, nối bằng ", " (VD "PO Number, Delivery
    // Address") — snapshot NGAY LÚC confirm, không suy ngược lại từ dữ liệu hiện tại vì WO có
    // thể được bổ sung/lookup lại sau đó.
    [Required]
    [StringLength(200)]
    public string MissingFields { get; set; } = "";

    [Required]
    [StringLength(50)]
    public string ConfirmedBy { get; set; } = "";

    // Giờ Trung Quốc (UTC+8) — giống các bảng log khác của Sakura (SM_LabelPvidEANLog,
    // SM_Sakura_UserActivityLog...).
    public DateTime ConfirmedAt { get; set; }
}
