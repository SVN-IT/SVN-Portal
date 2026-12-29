using Microsoft.EntityFrameworkCore;
using PrintApp.Data;
using PrintApp.Models;

namespace PrintApp.Services;

// Đọc lại OTD_RawData (đã được OtdRawDataAppendService ghi thật lúc Confirm Xuất kho, xem
// PmcWarehouseService.ConfirmOutboundAsync) để soát completeness TRƯỚC khi bật config
// Sakura:ExtApi:EnableOtdRawDataAppend cho khách hàng thật — CHỈ đọc + (khi cần) backfill đúng
// phần thiếu hẳn, KHÔNG đụng vào luồng ghi chính lúc Confirm Xuất kho. Dùng bởi /admin/api-report
// (AdminController, Admin-only).
//
// "Ngày" ở đây LUÔN là SyncTargetDate = ngày Confirm Xuất kho thật diễn ra (ngày OtdRawDataAppendService
// dùng SakuraService.ChinaNow().Date TẠI THỜI ĐIỂM APPEND làm khoá) — KHÔNG phải PACKAGE_DATE của
// từng carton (2 mốc này thường trùng nhau trong vận hành thật nhưng không đảm bảo luôn trùng).
// "Expected" ở dưới vì vậy phải soi theo đúng cùng trục thời gian đó
// (SakuraWarehouseOutboundPallet.ScannedAt.Date — chính là giá trị "now" đã truyền vào lúc append
// thật), không phải theo PackageDate.
public class OtdRawDataReportService
{
    private readonly AppDbContext _db;
    private readonly SigmaProductDataService _sigmaProductData;
    private readonly OtdRawDataAppendService _otdRawDataAppend;
    private readonly IConfiguration _config;

    public OtdRawDataReportService(AppDbContext db, SigmaProductDataService sigmaProductData, OtdRawDataAppendService otdRawDataAppend, IConfiguration config)
    {
        _db = db;
        _sigmaProductData = sigmaProductData;
        _otdRawDataAppend = otdRawDataAppend;
        _config = config;
    }

    // Chỉ 6 field dưới đây phụ thuộc dữ liệu/cấu hình NGOÀI carton (WarehouseReference/
    // InboundReference/PoNumber người nhập tay, EAN theo cấu hình màu, ProductionInputLog theo
    // serial) nên mới thật sự có khả năng bị thiếu do lỗi/thiếu cấu hình — coi là "đáng soát".
    // KHÔNG check MAGNET_MIDDLE_PANEL_2 (luôn "" cố định theo thiết kế, xem
    // SigmaProductDataService.BuildItemsAsync) hay UNIT_SN/SKU/CARTON_NO/PACKAGE_DATE/PALLET_NO/
    // SHIPPING_DATE (luôn có giá trị do cách build "expected units" dưới đây đã tự lọc sẵn).
    private static readonly (string Field, Func<SigmaProductDataItem, string> Get)[] CheckedFields =
    {
        ("ASN", i => i.ASN),
        ("DELIVERY_REFERENCE", i => i.DELIVERY_REFERENCE),
        ("RM_PO", i => i.RM_PO),
        ("SLEEVE_SKU_LABEL_SCAN", i => i.SLEEVE_SKU_LABEL_SCAN),
        ("MAGNET_MIDDLE_PANEL_1", i => i.MAGNET_MIDDLE_PANEL_1),
        ("PRODUCTION_DATE", i => i.PRODUCTION_DATE),
    };

    // Số ngày tối đa cho 1 lần Check/Backfill — tránh lỡ tay chọn khoảng quá rộng (VD cả năm) khiến
    // trang này lặp query cho từng ngày một, tải nặng không cần thiết cho 1 công cụ soát thủ công.
    private const int MaxRangeDays = 92;

    // fromDate/toDate: LUÔN so theo SyncTargetDate = ngày Confirm Xuất kho thật diễn ra (KHÔNG phải
    // PACKAGE_DATE của từng carton, xem ghi chú đầu file) — vì bảng OTD_RawData lưu theo TRANG JSON
    // riêng cho MỖI NGÀY (PageNumber trong 1 SyncTargetDate), việc so sánh/backfill phải lặp lại
    // TỪNG NGÀY một trong khoảng đã chọn (không gộp chung 1 query được), rồi cộng dồn kết quả lại.
    public async Task<OtdReportResult> GetReportAsync(DateTime fromDate, DateTime toDate)
    {
        var (from, to) = NormalizeRange(fromDate, toDate);

        var missing = new List<OtdReportItem>();
        var incomplete = new List<OtdReportItem>();
        int totalExpected = 0, totalActual = 0;

        for (var day = from; day <= to; day = day.AddDays(1))
        {
            var (dayMissing, dayIncomplete, dayExpected, dayActual) = await ComputeDayReportAsync(day);
            missing.AddRange(dayMissing);
            incomplete.AddRange(dayIncomplete);
            totalExpected += dayExpected;
            totalActual += dayActual;
        }

        return new OtdReportResult
        {
            FromDate = from,
            ToDate = to,
            TotalExpected = totalExpected,
            TotalActual = totalActual,
            MissingUnits = missing,
            IncompleteUnits = incomplete,
            BackfillAllowed = _config.GetValue("Sakura:ExtApi:EnableOtdRawDataAppend", false)
        };
    }

    private async Task<(List<OtdReportItem> Missing, List<OtdReportItem> Incomplete, int Expected, int Actual)> ComputeDayReportAsync(DateTime day)
    {
        var (units, _) = await GetExpectedUnitsAsync(day);
        var actualByUnitSn = await GetActualItemsByUnitSnAsync(day);

        var missing = new List<OtdReportItem>();
        var incomplete = new List<OtdReportItem>();

        foreach (var (carton, sn) in units)
        {
            if (!actualByUnitSn.TryGetValue(sn, out var item))
            {
                missing.Add(new OtdReportItem
                {
                    UnitSn = sn,
                    PalletNumber = carton.PalletNumber ?? "",
                    CartonNumber = carton.CartonNumber,
                    WorkOrder = carton.WorkOrder
                });
                continue;
            }

            var missingFields = CheckedFields.Where(f => string.IsNullOrWhiteSpace(f.Get(item))).Select(f => f.Field).ToList();
            if (missingFields.Count > 0)
            {
                incomplete.Add(new OtdReportItem
                {
                    UnitSn = sn,
                    PalletNumber = carton.PalletNumber ?? "",
                    CartonNumber = carton.CartonNumber,
                    WorkOrder = carton.WorkOrder,
                    MissingFields = missingFields
                });
            }
        }

        return (missing, incomplete, units.Count, actualByUnitSn.Count);
    }

    // Chỉ append đúng phần UNIT_SN thiếu HẲN (KHÔNG đụng dòng đã có, kể cả đang thiếu field — field
    // thiếu phải sửa gốc rồi Reprint/re-Confirm, không có cơ chế update-in-place ở OTD_RawData, xem
    // OtdRawDataAppendService). Dùng lại ĐÚNG SigmaProductDataService.BuildItemsAsync (cùng hàm
    // PmcWarehouseService.ConfirmOutboundAsync gọi lúc append thật) để field mapping không lệch —
    // chỉ khác SHIPPING_DATE lấy lại từ ScannedAt GỐC của từng pallet thay vì giờ hiện tại lúc bấm
    // Backfill.
    // Chỉ cho chạy khi Sakura:ExtApi:EnableOtdRawDataAppend = true — flag này là mốc "đã sẵn sàng,
    // bắt đầu đẩy thật cho khách" (xem PmcWarehouseService.ConfirmOutboundAsync), Backfill là thao
    // tác ghi thật vào bảng CHUNG với hệ thống cũ nên phải đi sau đúng mốc đó, không cho ghi "chui"
    // lúc còn đang test/QA (flag còn false).
    public async Task<int> BackfillAsync(DateTime fromDate, DateTime toDate)
    {
        if (!_config.GetValue("Sakura:ExtApi:EnableOtdRawDataAppend", false))
            throw new InvalidOperationException("Chưa bật Sakura:ExtApi:EnableOtdRawDataAppend — chỉ dùng Backfill sau khi đã sẵn sàng đẩy dữ liệu thật cho khách hàng.");

        var (from, to) = NormalizeRange(fromDate, toDate);

        int total = 0;
        for (var day = from; day <= to; day = day.AddDays(1))
            total += await BackfillDayAsync(day);
        return total;
    }

    private async Task<int> BackfillDayAsync(DateTime day)
    {
        var (units, shippedAtByPallet) = await GetExpectedUnitsAsync(day);
        var actualByUnitSn = await GetActualItemsByUnitSnAsync(day);

        var missingUnits = units.Where(u => !actualByUnitSn.ContainsKey(u.SerialNumber)).ToList();
        if (missingUnits.Count == 0) return 0;

        var shippedPalletsForMissing = missingUnits
            .Select(u => u.Carton.PalletNumber!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToDictionary(p => p, p => shippedAtByPallet[p], StringComparer.OrdinalIgnoreCase);

        var items = await _sigmaProductData.BuildItemsAsync(missingUnits, shippedPalletsForMissing);
        await _otdRawDataAppend.AppendAsync(items, targetDate: day);
        return items.Count;
    }

    private static (DateTime From, DateTime To) NormalizeRange(DateTime fromDate, DateTime toDate)
    {
        DateTime from = fromDate.Date;
        DateTime to = toDate.Date;
        if (to < from) (from, to) = (to, from);

        if ((to - from).Days + 1 > MaxRangeDays)
            throw new InvalidOperationException($"Khoảng ngày tối đa cho phép là {MaxRangeDays} ngày — vui lòng chọn khoảng ngắn hơn.");

        return (from, to);
    }

    private async Task<(List<(CartonSnScanLog Carton, string SerialNumber)> Units, Dictionary<string, DateTime> ShippedAtByPallet)> GetExpectedUnitsAsync(DateTime day)
    {
        var pallets = await _db.SakuraWarehouseOutboundPallets.AsNoTracking()
            .Where(p => p.ScannedAt.Date == day)
            .ToListAsync();

        var shippedAtByPallet = pallets
            .GroupBy(p => p.PalletNumber, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.Id).First().ScannedAt, StringComparer.OrdinalIgnoreCase);

        var palletNumbers = shippedAtByPallet.Keys.ToList();
        if (palletNumbers.Count == 0) return (new(), shippedAtByPallet);

        // Cùng điều kiện lọc carton với SigmaProductDataService.BuildItemsForPalletsAsync
        // (!IsDeleted, PackageDate != null) để "expected" không tự tính ra những carton mà bản thân
        // luồng append thật cũng sẽ bỏ qua (VD carton chưa từng "chốt" tem Pallet).
        var cartons = await _db.CartonSnScanLogs.AsNoTracking()
            .Where(c => !c.IsDeleted && c.PalletNumber != null && c.PackageDate != null && palletNumbers.Contains(c.PalletNumber))
            .ToListAsync();

        var units = cartons
            .SelectMany(c => SigmaProductDataService.SplitSerials(c.Serial).Select(sn => (Carton: c, SerialNumber: sn)))
            .ToList();

        return (units, shippedAtByPallet);
    }

    private async Task<Dictionary<string, SigmaProductDataItem>> GetActualItemsByUnitSnAsync(DateTime day)
    {
        var rows = await _db.OtdRawDatas.AsNoTracking()
            .Where(r => r.SyncTargetDate == day)
            .ToListAsync();

        // Trùng UNIT_SN giữa các trang (không nên xảy ra bình thường) -> lấy dòng đầu tiên gặp,
        // đủ dùng cho mục đích "có mặt hay không" của trang report này.
        return rows
            .SelectMany(r => SigmaProductDataService.DeserializeData(r.RawJsonContent))
            .GroupBy(i => i.UNIT_SN, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
    }
}
