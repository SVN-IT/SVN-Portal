namespace Toast.Web.Features.Station;

/// <summary>PIN leader dùng chung (Toast:LeaderPin trong appsettings), cần cho các thao tác chỉnh số / in thủ công.</summary>
public class StationOptions
{
    public const string Section = "Toast";
    // Số bản tem mỗi box ở trạm: 1..10 (Menu → Số bản)
    public const int MaxBoxCopies = 10;
    public static int BoxCopies(int copies) => Math.Clamp(copies, 1, MaxBoxCopies);
    public string LeaderPin { get; set; } = "";
    // Toast:RequireLeaderPin: false = Menu F2 không hỏi PIN, API bỏ kiểm PIN. Mặc định bật. Sửa appsettings: server nhận ngay,
    // màn /toast đang mở phải tải lại trang
    public bool RequireLeaderPin { get; set; } = true;
    // Toast:Shifts: các ca làm việc (ShiftRules). Phiên mở thì gán ca + giờ chốt; đến giờ chốt tự kết thúc + nhập KQSX theo Toast:PushProduction
    // (SessionAutoEndService, kiểm tra mỗi phút). Trống = không tự chốt. Sửa appsettings là app tự nhận, chỉ áp cho phiên mở sau
    public List<ShiftOptions> Shifts { get; set; } = [];
    // Toast:ScanSyncEvery: trạm còn từ N pcs chưa gửi thì gửi lên server (ghi DB), ngoài lúc đủ box. 0 / không khai báo = chỉ gửi khi
    // đủ box. Sửa appsettings: màn /toast tải lại trang mới nhận
    public int ScanSyncEvery { get; set; }
    // Toast:ScanSyncIdleSeconds: còn pcs chưa gửi mà ngừng quét từng ấy giây thì trạm gửi nốt (VD để tab mở rồi về). 0 = tắt.
    // Mặc định 30. Sửa appsettings: màn /toast tải lại trang mới nhận
    public int ScanSyncIdleSeconds { get; set; } = 30;
    // Toast:ClientLogDir: thư mục ghi log lỗi gửi từ trình duyệt trạm (ClientLogService), tương đối = trong thư mục app.
    // Mặc định Windows C:\ProgramData\SigmaToast\logs, máy khác "logs" trong thư mục app
    public string? ClientLogDir { get; set; }
    public TestWoOptions TestWo { get; set; } = new();
    // Toast:PushProduction: chế độ nhập KQSX lên Viindoo (ProductionPushService): "Off" / "Manual" (kết thúc phiên = Chờ đẩy, admin bấm
    // Đẩy KQSX) / "Auto" (kết thúc phiên thì nhập ngay). Bản cũ true = Auto, false = Off; trống / sai = Off. Sửa appsettings là app tự nhận
    public string? PushProduction { get; set; }

    public string PushMode => PushModes.Parse(PushProduction);

    // Lỗi PIN leader, null = đúng hoặc không yêu cầu PIN
    public string? PinError(string? pin)
    {
        if (!RequireLeaderPin) return null;
        string expected = LeaderPin ?? "";
        if (expected.Length == 0) return "Chưa cấu hình PIN leader (Toast:LeaderPin).";
        return string.Equals((pin ?? "").Trim(), expected, StringComparison.Ordinal) ? null : "PIN leader không đúng.";
    }

    // WO thử (Toast:TestWo:Name, hoặc Name + mã trường hợp PO / Lot ở TestWoCases): không tra Viindoo, không ghi log dashboard
    public bool IsTestWo(string? wo) =>
        !string.IsNullOrWhiteSpace(TestWo.Name)
        && (string.Equals((wo ?? "").Trim(), TestWo.Name.Trim(), StringComparison.OrdinalIgnoreCase) || TestWoCases.Find(TestWo, wo) != null);
}

/// <summary>
/// WO thử để chạy thử trên server thật (Toast:TestWo). Mở WO này thì không gọi Viindoo: sản phẩm lấy từ Toast_Product theo
/// ProductId (phải khai báo ở màn Sản phẩm). Quét / in tem như thật nhưng không ghi SVN_ProductionInputLogs. Name trống = tắt.
/// </summary>
public class TestWoOptions
{
    public string Name { get; set; } = "";
    public int ProductId { get; set; }
    public int ProductQty { get; set; }
    // Lot ID giả của WO thử (sản phẩm quét theo Lot ID cần có), trống = không có Lot
    public string LotId { get; set; } = "";
    // PO giả của WO thử, trống = không có PO
    public string Po { get; set; } = "";
}

public class ScanRequest
{
    public string? Wo { get; set; }
    public int ProductId { get; set; }
    public string? Barcode { get; set; }
    // Lô quét từ trình duyệt (trạm đếm trước, gửi khi đủ box / trước thao tác box): Count pcs cùng mã Barcode, số thứ tự FromSeq..ToSeq
    // của máy DeviceId. Không gửi Seq / DeviceId (test, gọi tay) = 1 lần quét như cũ, không kiểm tra máy
    public int Count { get; set; } = 1;
    public string? DeviceId { get; set; }
    public long? FromSeq { get; set; }
    public long? ToSeq { get; set; }
    // Box đủ lúc mất mạng mà trạm đã in qua agent (USB / TCP qua Node, máy in đang chọn): server đóng box theo thông tin này, không in lại
    public List<Package.OfflinePrintedBox>? OfflineBoxes { get; set; }
    // Box chưa đồng bộ do trạm tự giữ khi mất kết nối (có thể đã sửa số / xoá / đóng thiếu ở trạm), theo thứ tự: có Boxes thì server
    // không chia theo quy cách nữa mà đóng từng box đúng Qty (Printed thì không in lại), rồi đặt box đang quét = OpenQty pcs.
    // Gửi lại: box có EndSeq <= số đã nhận bị bỏ, OpenQty là số tuyệt đối nên không cộng đôi
    public List<Package.OfflinePrintedBox>? Boxes { get; set; }
    public int? OpenQty { get; set; }
    // Số bản tem mỗi box đủ (Menu → Số bản, không lưu, vào làm việc là 1)
    public int Copies { get; set; } = 1;
    public int BoxCopies => StationOptions.BoxCopies(Copies);
    // Cấu hình máy in của trạm (modal Cấu hình máy in). PrinterId riêng = máy trong danh sách, Server TCP
    public Toast.Web.Features.Printer.PrintTarget? Printer { get; set; }
    public string? PrinterId { get; set; }
    public Toast.Web.Features.Printer.PrintTarget Target => Printer ?? new() { PrinterId = PrinterId };
}

public class PinRequest
{
    public string? Pin { get; set; }
    // Số bản tem khi đóng box (đủ hàng / đóng thiếu); In lại luôn 1 bản
    public int Copies { get; set; } = 1;
    public int BoxCopies => StationOptions.BoxCopies(Copies);
    public Toast.Web.Features.Printer.PrintTarget? Printer { get; set; }
    public string? PrinterId { get; set; }
    public Toast.Web.Features.Printer.PrintTarget Target => Printer ?? new() { PrinterId = PrinterId };
}

// Kết quả trình duyệt gửi tem tới agent (chế độ TCP / USB qua Node)
public class PrintResultRequest
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
}

public class EndSessionRequest : PinRequest
{
    public bool CloseOpenBox { get; set; }
}

public class BoxQtyRequest : PinRequest
{
    public int Qty { get; set; }
}

// Menu → In tem: giá trị biến (KEY -> giá trị) đã xem / sửa
public class StationLabelPrintRequest : PinRequest
{
    public int TemplateId { get; set; }
    public int Copies { get; set; } = 1;
    public Dictionary<string, string?>? Values { get; set; }
}
