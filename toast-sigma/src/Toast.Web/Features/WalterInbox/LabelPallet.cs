namespace Toast.Web.Features.WalterInbox;

/// <summary>
/// 1 pallet của Walter Inbox (bảng Toast_LabelPallet, 04/12/2026, người dùng chốt). Pallet ID duy nhất toàn dự án (unique Project + PalletId),
/// dạng P-{D/C thùng đầu tiên}-{số trong ngày}. Mỗi PO + mã sản phẩm có tối đa 1 pallet đang mở (ClosedAt null, unique có điều kiện):
/// thùng in ra vào pallet đang mở tới khi đủ Capacity thì tự sang pallet mới; bấm "Pallet mới" thì chốt sớm. Thùng = dòng Toast_LabelPrintLog
/// có LabelPalletId.
/// </summary>
public class LabelPallet
{
    // ClosedBy khi pallet tự chốt vì đủ thùng / bị bỏ vì không còn thùng nào (in lỗi / huỷ ngay khi vừa tạo)
    public const string ClosedFull = "Tự động: đủ thùng";
    public const string ClosedEmpty = "Tự động: trống (in lỗi / huỷ)";

    public int Id { get; set; }
    // Công đoạn của mẫu tem (VD "Walter Inbox")
    public string Project { get; set; } = "";
    public string PalletId { get; set; } = "";
    public string Po { get; set; } = "";
    public string DefaultCode { get; set; } = "";
    // Số thùng / pallet (sức chứa)
    public int Capacity { get; set; }
    // Số thùng đang nằm trên pallet (dòng gốc Printed / Pending); thùng in lỗi / huỷ thì trừ ra
    public int Cartons { get; set; }
    // D/C (yyMMdd) của thùng đầu tiên, nằm trong Pallet ID
    public string DateCode { get; set; } = "";
    public string? WoName { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public string? ClosedBy { get; set; }
    // Tăng mỗi lần sửa: 2 máy cùng in vào 1 pallet thì máy sau lưu lỗi và thử lại (không vượt sức chứa)
    public int Version { get; set; }
}

/// <summary>
/// Bộ đếm số thứ tự trong ID (bảng Toast_LabelCounter): mỗi tiền tố đã điền ngày 1 dòng, VD "C-261204-{SEQ}" Last = 37 → đã cấp tới C-261204-00037.
/// Sang ngày mới (D/C khác) là tiền tố khác → đếm lại từ 1. Last là concurrency token: 2 máy cùng lấy số thì máy sau thử lại.
/// </summary>
public class LabelCounter
{
    public string Project { get; set; } = "";
    public string Prefix { get; set; } = "";
    public int Last { get; set; }
    public DateTime UpdatedAt { get; set; }
}
