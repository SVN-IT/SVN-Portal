namespace Toast.Web.Features.WalterInbox;

/// <summary>
/// 1 lần in tem tay theo dự án (bảng Toast_LabelPrintLog): màn Walter Inbox (/walter-inbox, tem carton Flex) và POP.
/// Walter Inbox (04/12/2026): mỗi thùng 1 dòng (in nhiều bản thì Copies > 1), thuộc 1 pallet (LabelPalletId). Carton ID duy nhất (unique có điều kiện
/// trên dòng gốc có LabelPalletId), số đã cấp không cấp lại kể cả khi in lỗi / huỷ. In lại = dòng mới có ReprintOfId (cùng Carton ID).
/// BatchId / CartonSeq / PalletSeq: cách đánh số theo lệnh in PO trước 04/12 (bỏ), dòng mới để trống.
/// </summary>
public class LabelPrintLog
{
    public int Id { get; set; }
    // Công đoạn của mẫu tem (VD "Walter Inbox")
    public string Project { get; set; } = "";
    public string? WoName { get; set; }
    public string DefaultCode { get; set; } = "";
    public int TemplateId { get; set; }
    // Id-UpdatedAt của mẫu lúc in (PackageService.TemplateVersion)
    public string TemplateVersion { get; set; } = "";
    // D/C dạng yyMMdd
    public string? DateCode { get; set; }
    // Lệnh in PO (Walter Inbox); null = POP / log cũ
    public int? BatchId { get; set; }
    // Số thứ tự thùng trong PO (1..CartonTotal) / pallet (1..PalletTotal)
    public int? CartonSeq { get; set; }
    public int? PalletSeq { get; set; }
    // Pallet của thùng (Walter Inbox từ 04/12/2026); null = POP / log cũ
    public int? LabelPalletId { get; set; }
    public LabelPallet? LabelPallet { get; set; }
    public string? LotCode { get; set; }
    // In lại: id dòng gốc (cùng Carton ID); Reason = lý do in lại (chưa dùng: màn không hỏi lý do)
    public int? ReprintOfId { get; set; }
    public string? Reason { get; set; }
    public string? CartonId { get; set; }
    public string? PalletId { get; set; }
    public int? Qty { get; set; }
    public string? Po { get; set; }
    public int Copies { get; set; } = 1;
    public string EmployeeCode { get; set; } = "";
    public string? EmployeeName { get; set; }
    public string? PrintTarget { get; set; }
    public string Status { get; set; } = LabelPrintStatus.Pending;
    public string? PrintError { get; set; }
    // Giá trị mọi biến đã in (JSON)
    public Dictionary<string, string> Values { get; set; } = [];
    public DateTime PrintedAt { get; set; }
}

public static class LabelPrintStatus
{
    public const string Printed = "Printed"; // server đã gửi tới máy in / trình duyệt báo đã gửi
    public const string Pending = "Pending"; // trình duyệt đang gửi (agent / HTTP), chưa báo kết quả
    public const string Error = "Error";     // trình duyệt báo gửi lỗi
    public const string Cancelled = "Cancelled"; // huỷ lô đang in (Server TCP). POP: Copies = số tem đã in thật; Walter: thùng chưa in (ID bỏ, không cấp lại)

    // Walter Inbox: dòng gốc ở 2 trạng thái này là thùng có thật trên pallet (Error / Cancelled = chưa in, ID bỏ)
    public static readonly string[] Holding = [Printed, Pending];
}
