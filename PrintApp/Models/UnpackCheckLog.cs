using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PrintApp.Models;

// Lịch sử Customer Unpack Check (/sakura/unpackcheck) — audit trail INSERT-ONLY, giống pattern
// SM_SNLabelScanLog: MỖI lần quét/check (kể cả FAIL) ghi 1 dòng MỚI, không sửa đè. Dùng chung 1
// bảng cho cả 3 tab, phân biệt bằng cột Tab:
//   - "Reprint"     — tab "Check & Reprint Giftbox": quét Carton Number + Serial Number, kiểm tra
//                     SN thuộc đúng Carton rồi mới cho reprint tem SnLabel.
//   - "CartonCheck" — tab "Check Cartonbox & SN Giftbox": quét Carton Number rồi lần lượt quét
//                     từng Serial Number đối chiếu với carton đó; có tuỳ chọn reprint tem Carton
//                     khi quét đủ.
//   - "PalletUnbox" — tab "Unbox Pallet": quét Pallet Number + Carton Number → lưu cặp vào DB.
//                     PalletNumber chỉ có giá trị cho tab này. CheckResult = "RECORDED".
// Mỗi lần "kết thúc 1 lần thử" (check fail, hoặc check pass) ghi 1 dòng; nếu có in kèm (Reprint),
// dòng riêng ghi kết quả in (DidPrint=true, PrintResult) SAU khi trình duyệt đã gửi ZPL tới bridge
// cục bộ xong — server không biết máy in vật lý có in thành công hay không, phải đợi FE báo lại
// (đúng kiến trúc "server never talks directly to a printer", xem CLAUDE.md).
[Table("SM_CustomerUnpackCheck_Log")]
public class UnpackCheckLog
{
    [Key]
    public int Id { get; set; }

    // "Reprint" (tab 1) | "CartonCheck" (tab 2) | "PalletUnbox" (tab 3).
    [Required]
    [StringLength(20)]
    public string Tab { get; set; } = "";

    [Required]
    [StringLength(30)]
    public string CartonNumber { get; set; } = "";

    // Rỗng cho phép — dòng "reprint tem Carton" ở tab 2 không gắn với 1 Serial cụ thể.
    // Tab PalletUnbox cũng không có Serial.
    [StringLength(20)]
    public string? SerialNumber { get; set; }

    // PASS (SN thuộc đúng Carton) / FAIL (không thuộc, hoặc không tìm thấy Carton) / RECORDED (PalletUnbox).
    [Required]
    [StringLength(10)]
    public string CheckResult { get; set; } = "";

    [StringLength(200)]
    public string? FailReason { get; set; }

    // true nếu dòng này là kết quả 1 lần thử IN (không phải chỉ check) — xem ghi chú ở trên class.
    public bool DidPrint { get; set; }

    // PASS / FAIL / SKIPPED — chỉ có giá trị khi DidPrint = true.
    [StringLength(10)]
    public string? PrintResult { get; set; }

    [StringLength(100)]
    public string? PerformedBy { get; set; }

    // Chỉ có giá trị cho Tab = "PalletUnbox" — số hiệu pallet vật lý chứa carton này.
    [StringLength(30)]
    public string? PalletNumber { get; set; }

    // Serial mới — chỉ có giá trị khi Tab = "Replace" (swap SN). SerialNumber = SN cũ, NewSerialNumber = SN mới.
    [StringLength(20)]
    public string? NewSerialNumber { get; set; }

    public DateTime Timeline { get; set; }
}

// ── Request / response DTOs ──────────────────────────────────────────────────

public class UnpackCheckCartonDto
{
    public string CartonNumber { get; set; } = "";
    public string WorkOrder { get; set; } = "";
    public string? Color { get; set; }
    public List<string> Serials { get; set; } = new();
}

public class UnpackCheckVerifyRequest
{
    // "Reprint" | "CartonCheck" — quyết định giá trị cột Tab khi ghi log.
    public string Tab { get; set; } = "";
    public string CartonNumber { get; set; } = "";
    public string SerialNumber { get; set; } = "";
}

public class UnpackCheckVerifyResultDto
{
    public bool Matched { get; set; }
    public string CartonNumber { get; set; } = "";
    public string SerialNumber { get; set; } = "";
}

public class UnpackCheckReprintRequest
{
    public string CartonNumber { get; set; } = "";
    public string SerialNumber { get; set; } = "";
}

public class UnpackCheckCartonReprintRequest
{
    public string CartonNumber { get; set; } = "";
}

public class UnpackCheckLogPrintRequest
{
    public string Tab { get; set; } = "";
    public string CartonNumber { get; set; } = "";
    public string? SerialNumber { get; set; }

    // PASS | FAIL | SKIPPED
    public string PrintResult { get; set; } = "";
}

public class UnpackCheckHistoryItemDto
{
    public int Id { get; set; }
    public string Tab { get; set; } = "";
    public string CartonNumber { get; set; } = "";
    public string? SerialNumber { get; set; }
    public string? NewSerialNumber { get; set; }
    public string CheckResult { get; set; } = "";
    public string? FailReason { get; set; }
    public bool DidPrint { get; set; }
    public string? PrintResult { get; set; }
    public string? PerformedBy { get; set; }
    public string? PalletNumber { get; set; }
    public DateTime Timeline { get; set; }
}

public class UnpackCheckHistoryPageDto
{
    public List<UnpackCheckHistoryItemDto> Items { get; set; } = new();
    public int TotalCount { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}

public class PalletUnboxRecordRequest
{
    public string PalletNumber { get; set; } = "";
    public string CartonNumber { get; set; } = "";
}

public class UnpackCheckReplaceRequest
{
    public string CartonNumber { get; set; } = "";
    public string OldSerialNumber { get; set; } = "";
    public string NewSerialNumber { get; set; } = "";
}

public class PalletUnboxCartonDto
{
    public string CartonNumber { get; set; } = "";
    public string WorkOrder { get; set; } = "";
    public string? Color { get; set; }
    public DateTime RecordedAt { get; set; }
    public bool IsChecked { get; set; }
    public string? CheckedTab { get; set; }
}

public class PalletUnboxSessionDto
{
    public string PalletNumber { get; set; } = "";
    public List<PalletUnboxCartonDto> Cartons { get; set; } = new();
}
