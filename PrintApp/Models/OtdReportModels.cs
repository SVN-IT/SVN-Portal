namespace PrintApp.Models;

// DTO cho trang /admin/api-report (AdminController, Admin-only) — xem OtdRawDataReportService.
public class OtdReportItem
{
    public string UnitSn { get; set; } = "";
    public string PalletNumber { get; set; } = "";
    public string CartonNumber { get; set; } = "";
    public string? WorkOrder { get; set; }

    // Rỗng cho MissingUnits (thiếu hẳn, không có khái niệm "field nào thiếu") — chỉ có giá trị
    // cho IncompleteUnits (có mặt trong OTD_RawData nhưng 1+ field bị rỗng).
    public List<string> MissingFields { get; set; } = new();
}

public class OtdReportResult
{
    public DateTime FromDate { get; set; }
    public DateTime ToDate { get; set; }
    public int TotalExpected { get; set; }
    public int TotalActual { get; set; }
    public List<OtdReportItem> MissingUnits { get; set; } = new();
    public List<OtdReportItem> IncompleteUnits { get; set; } = new();

    // = Sakura:ExtApi:EnableOtdRawDataAppend hiện tại — UI dùng để vô hiệu hoá nút Backfill CHỦ ĐỘNG
    // (thay vì để bấm rồi mới báo lỗi), xem OtdRawDataReportService.BackfillAsync cho chỗ chặn thật.
    public bool BackfillAllowed { get; set; }
}

public class OtdReportBackfillRequest
{
    public DateTime FromDate { get; set; }
    public DateTime ToDate { get; set; }
}
