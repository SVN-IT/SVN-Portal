namespace Toast.Web.Features.Station;

/// <summary>
/// Phiên làm việc của 1 lệnh (backorder) trên màn công nhân (bảng Toast_Session). Mỗi lệnh (theo id Viindoo) chỉ có 1 phiên Open:
/// trạm nào mở lệnh đó cũng vào chung phiên đang mở. Lệnh tách backorder sau mỗi lần nhập KQSX (06230 -> 06230-001 done
/// + 06230-002 mới): lệnh mới = phiên mới (phiên lệnh trước còn mở thì tự kết thúc); box dở đi theo nhóm lệnh (WoGroup) sang phiên mới.
/// Tắt máy / refresh / đổi máy thì phiên vẫn mở, mở lại WO phải xác nhận lại (thêm 1 dòng Toast_SessionConfirm).
/// </summary>
public class Session
{
    public int Id { get; set; }
    // Tên lệnh của phiên (giống Toast_Package.WoName)
    public string WoName { get; set; } = "";
    // Nhóm lệnh = tên gốc (procurement_group_id trên Viindoo, VD NM/MO/06230); WO thử = tên WO
    public string WoGroup { get; set; } = "";
    // id lệnh (mrp.production) trên Viindoo, null = WO thử. Khoá của phiên (1 phiên Open / lệnh); nhập KQSX theo id này (tên lệnh có thể đổi)
    public int? ViindooMoId { get; set; }
    public int ProductId { get; set; }
    public string DefaultCode { get; set; } = "";
    public string Status { get; set; } = SessionStatus.Open;
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public string? EndedBy { get; set; }
    // Ca của phiên (Toast:Shifts, gán lúc mở / mở lại) và giờ tự chốt: tới giờ thì SessionAutoEndService kết thúc phiên.
    // CloseAt null = không tự chốt (ca không có giờ chốt, chưa cấu hình ca, phiên trước khi có ca)
    public string? Shift { get; set; }
    public DateTime? CloseAt { get; set; }
    // Nhập KQSX lên Viindoo lúc kết thúc phiên (ProductionPushService): PushStatus null = chưa kết thúc / chưa xử lý
    public string? PushStatus { get; set; }
    public int? PushQty { get; set; }
    public DateTime? PushedAt { get; set; }
    public string? PushMessage { get; set; }
    // Chi tiết lần nhập gần nhất (JSON ProductionPushTrace: lệnh trước / sau, số lượng, tiêu hao NVL, các bước + lỗi)
    public string? PushDetail { get; set; }
    // Máy đang giữ phiên (mã ngẫu nhiên lưu trong localStorage của trình duyệt trạm). Trạm đếm pcs ở trình duyệt, gửi lên theo lô khi
    // đủ box: server chỉ nhận lô của máy đang giữ phiên; máy khác vào làm (xác nhận) thì giữ phiên, lô cũ của máy trước bị từ chối
    public string? DeviceId { get; set; }
    // Số thứ tự lần quét cuối đã nhận của máy đang giữ phiên: gửi lại cùng lô (mạng chập chờn) không bị cộng đôi
    public long? LastScanSeq { get; set; }
    // SL của lệnh (product_qty Viindoo) đọc lúc vào làm / vào lại (01/12/2026, người dùng chốt): nhóm lệnh quét đủ thì trạm + server chặn quét tiếp
    // (SessionService.LimitAsync). null = phiên cũ chưa có (không chặn, vào lại phiên là có)
    public int? WoQty { get; set; }
}

public static class PushStatus
{
    public const string Done = "Done";       // đã nhập, lệnh done trên Viindoo
    public const string Error = "Error";     // lỗi, admin bấm Đẩy KQSX để thử lại
    public const string Off = "Off";         // chế độ Tắt lúc kết thúc phiên, admin có thể bấm Đẩy KQSX sau (khi không còn Tắt)
    public const string Pending = "Pending"; // chế độ Tay lúc kết thúc phiên: chờ admin bấm Đẩy KQSX
    public const string Skipped = "Skipped"; // không cần nhập (WO thử, không có box đã đóng)
    public const string Mismatch = "Mismatch"; // lệnh đã được hoàn thành trên Viindoo không phải từ Toast: cần kiểm tra
    public const string Checked = "Checked";   // phiên Lệch admin đã kiểm tra: PushQty = số Viindoo đã sản xuất (tính vào số đã nhập của nhóm)
}

// Chế độ nhập KQSX (Toast:PushProduction). Đổi chế độ không đẩy bù phiên đã kết thúc: phải bấm Đẩy KQSX từng phiên
public static class PushModes
{
    public const string Off = "Off";
    public const string Manual = "Manual";
    public const string Auto = "Auto";

    public static string Parse(string? value) => (value ?? "").Trim().ToLowerInvariant() switch
    {
        "auto" or "true" => Auto,
        "manual" => Manual,
        _ => Off
    };
}

public static class SessionStatus
{
    public const string Open = "Open";
    public const string Ended = "Ended";
}

/// <summary>
/// 1 lần xác nhận thông tin trước khi làm (bảng Toast_SessionConfirm): lần mở phiên và mỗi lần vào lại. Lưu để truy vết
/// ai xác nhận, ở máy in nào, giá trị tem lúc đó (biến lấy từ mẫu / WO / sản phẩm) và các cảnh báo đã thấy.
/// </summary>
public class SessionConfirm
{
    public int Id { get; set; }
    public int SessionId { get; set; }
    // Mã nhân viên dạng SVNxxxx (x là số)
    public string EmployeeCode { get; set; } = "";
    // Tên / điện thoại (work_phone) của nhân viên trên Viindoo lúc xác nhận; null = mã nhập tay không có trong danh sách Viindoo
    public string? EmployeeName { get; set; }
    public string? EmployeePhone { get; set; }
    // Mô tả máy in của trạm lúc xác nhận
    public string? PrintTarget { get; set; }
    public DateTime ConfirmedAt { get; set; }
    // Giá trị biến tem đã xác nhận (KEY -> giá trị), không gồm biến lấy lúc in (số box, ngày giờ)
    public Dictionary<string, string> Values { get; set; } = [];
    // Các cảnh báo hiển thị lúc xác nhận, mỗi dòng 1 cảnh báo
    public string? Warnings { get; set; }
    // Mã quét pcs đã xác nhận (barcode cố định hoặc Lot ID của WO). Lúc quét so với mã của lần xác nhận gần nhất
    public string? ScanCode { get; set; }
    // PO / Lot ID leader sửa ở modal xác nhận (thay giá trị đọc từ đơn bán), null = không sửa. Vào lại phiên thì dùng tiếp
    public string? EditedPo { get; set; }
    public string? EditedLotId { get; set; }
}

public class SessionStartRequest
{
    public string? Wo { get; set; }
    public string? EmployeeCode { get; set; }
    public bool Confirmed { get; set; }
    // Cấu hình máy in của trạm (modal Cấu hình máy in). PrinterId riêng = máy trong danh sách, Server TCP
    public Toast.Web.Features.Printer.PrintTarget? Printer { get; set; }
    public string? PrinterId { get; set; }
    public Toast.Web.Features.Printer.PrintTarget Target => Printer ?? new() { PrinterId = PrinterId };
    // Mã máy của trình duyệt trạm: máy xác nhận vào làm thì giữ phiên (Session.DeviceId)
    public string? DeviceId { get; set; }
    // PO / Lot ID leader sửa (null / trống = dùng giá trị đơn bán). Khác lần xác nhận trước thì cần PIN leader
    public string? EditedPo { get; set; }
    public string? EditedLotId { get; set; }
    public string? Pin { get; set; }
}
