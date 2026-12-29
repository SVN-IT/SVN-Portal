using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PrintApp.Models;

// Ma trận Role x Chức năng — Admin chỉnh qua /admin/permissions (AdminController), thực thi bởi
// RequireFeatureAttribute (xem Filters/RequireFeatureAttribute.cs) trên từng action của
// SakuraController thay cho [Authorize(Roles = "...")] cứng như trước. Role "Admin" KHÔNG có
// dòng nào trong bảng này — luôn được phép mọi FeatureKey (hardcode trong filter), tránh Admin
// tự khoá quyền của chính mình.
[Table("SM_Sakura_RolePermission")]
public class SakuraRolePermission
{
    [Key]
    public int Id { get; set; }

    [Required]
    [StringLength(20)]
    public string Role { get; set; } = "";

    [Required]
    [StringLength(50)]
    public string FeatureKey { get; set; } = "";

    public bool IsAllowed { get; set; }

    public DateTime UpdatedAt { get; set; }

    [StringLength(100)]
    public string? UpdatedBy { get; set; }
}

// Danh sách FeatureKey hợp lệ + tên hiển thị cho UI /admin/permissions — thêm chức năng Sakura
// mới cần role gate: thêm 1 hằng số ở đây, gắn [RequireFeature(SakuraFeatures.XXX)] vào action,
// rồi thêm dòng seed mặc định trong SM_Sakura_RolePermission_CreateTable.sql.
public static class SakuraFeatures
{
    public const string Lookup = "Lookup";
    public const string WhLabel = "WhLabel";
    public const string SnLabel = "SnLabel";
    public const string SnLabelReprint = "SnLabelReprint";
    public const string CartonSn = "CartonSn";
    public const string CartonSnReprint = "CartonSnReprint";
    public const string Rework = "Rework";
    public const string ReworkHistory = "ReworkHistory";
    public const string General = "General";

    // Trang PMC (/sakura/pmc) — hiển thị lại (READ-ONLY) PO Number/Inbound Reference/Warehouse
    // Reference/Delivery theo Work Order, đọc thẳng từ Odoo (xem PmcService). Không có quyền Edit
    // riêng — trang này không sửa/lưu gì cả.
    public const string PmcPalletInfo = "PmcPalletInfo";

    // Trang Customer Unpack Check (/sakura/unpackcheck) — 2 tab: "Check & Reprint Giftbox" (quét
    // Serial Number, reprint tem SnLabel) và "Check Cartonbox & SN Giftbox" (quét Carton Number rồi
    // đối chiếu từng Serial Number thuộc carton đó, có tuỳ chọn reprint).
    public const string CustomerUnpackCheck = "CustomerUnpackCheck";
    public const string QrSn = "QrSn";

    public static readonly (string Key, string Label)[] All =
    {
        (Lookup, "Universal Lookup"),
        (WhLabel, "Print Label WH"),
        (SnLabel, "SN Label — Print & History"),
        (SnLabelReprint, "SN Label — Reprint / Rework-reprint"),
        (CartonSn, "Carton SN & Pallet — Print & History"),
        (CartonSnReprint, "Carton SN & Pallet — Reprint / Manage Pallet"),
        (Rework, "Rework — Unpack / Repack"),
        (ReworkHistory, "Rework — History"),
        (PmcPalletInfo, "PMC — View Pallet Info (PO/Inbound/Warehouse/Delivery)"),
        (CustomerUnpackCheck, "Customer Unpack Check — Verify SN & Reprint Giftbox"),
        (QrSn, "Print QR Code SN — Auto / Manual / Reprint"),
        (General, "Other shared APIs (printers list, ZPL templates)"),
    };
}
