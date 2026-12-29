using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PrintApp.Data;
using PrintApp.Models;

namespace PrintApp.Services;

// BƯỚC 2: 2 API khách hàng bên ngoài (SigmaProductDataBySakura theo StartDate/EndDate,
// SigmaProductDataBySakuraAsn theo ASN) giờ ĐỌC TỪ OTD_RawData (đã append sẵn lúc Confirm Xuất
// kho — xem OtdRawDataAppendService + PmcWarehouseService.ConfirmOutboundAsync), KHÔNG còn query
// live vào CartonSnScanLog mỗi lần khách gọi API nữa.
//
// Class này còn giữ lại BuildItemsForPalletsAsync — build danh sách SigmaProductDataItem TỪ DỮ
// LIỆU SỐNG (Sakura gốc) cho ĐÚNG các pallet vừa Confirm Xuất kho, dùng bởi
// PmcWarehouseService.ConfirmOutboundAsync để có dữ liệu append vào OTD_RawData. Field mapping:
//   UNIT_SN               = từng serial tách từ CartonSnScanLog.Serial (CSV)
//   SKU                   = SakuraService.Model ("RM15A")
//   PACKAGE_DATE           = CartonSnScanLog.PackageDate
//   PALLET_NO / CARTON_NO  = CartonSnScanLog.PalletNumber / CartonNumber
//   ASN                    = CartonSnScanLog.WarehouseReference
//   DELIVERY_REFERENCE     = CartonSnScanLog.InboundReference
//   RM_PO                  = CartonSnScanLog.PoNumber
//   SHIPPING_DATE          = thời điểm Confirm Xuất kho (truyền vào từ ConfirmOutboundAsync)
//   SLEEVE_SKU_LABEL_SCAN  = EAN (SerialConfigService.GetColorMetaMapAsync theo Color)
//   MAGNET_MIDDLE_PANEL_1  = serial "con" khác trong ProductionInputLog.ComponentList (dòng FG,
//                            SerialCode = UNIT_SN) — giống ExtractOtherComponentSerials ở Lookup
//   MAGNET_MIDDLE_PANEL_2  = "" cố định
//   PRODUCTION_DATE        = ProductionInputLog.DateFinished (+1h quy đổi giờ hệ thống, giống
//                            SerialLookupHandler)
public class SigmaProductDataService
{
    private readonly AppDbContext _db;
    private readonly SerialConfigService _serialConfig;

    public SigmaProductDataService(AppDbContext db, SerialConfigService serialConfig)
    {
        _db = db;
        _serialConfig = serialConfig;
    }

    // Format y hệt mẫu hệ thống cũ: "2026/8/17 6:53:02" — năm/tháng/ngày không đệm 0 (trừ năm),
    // giờ không đệm 0, PHÚT/GIÂY đệm 0.
    private const string DateFormat = "yyyy/M/d H:mm:ss";
    // SERVER_TIME dùng format khác (có dấu gạch ngang + mili giây): "2026-07-29 16:46:37.853".
    private const string ServerTimeFormat = "yyyy-MM-dd HH:mm:ss.fff";

    // ── Đọc từ OTD_RawData (dùng bởi ExtApiController) ─────────────────────────────────────────

    // page/rowsPerPage: phân trang THẬT theo tài liệu IT/khách hàng cung cấp (field "Pagination"/
    // "RowsPerPage" trong request) — khác thiết kế cũ (không có field phân trang, phải tự chế
    // "không trộn 2 ngày" để né giới hạn 1000 dòng/lần gọi). Giờ có Page/PageSize thật thì cứ sort
    // toàn bộ theo ngày giảm dần rồi cắt trang bình thường, không cần né ranh giới ngày nữa.
    public async Task<SigmaProductDataResponse> BuildByDateRangeAsync(DateTime startDate, DateTime endDate, int page, int rowsPerPage)
    {
        var rows = await _db.OtdRawDatas.AsNoTracking()
            .Where(r => r.SyncTargetDate >= startDate.Date && r.SyncTargetDate <= endDate.Date)
            .OrderBy(r => r.PageNumber)
            .ToListAsync();

        // Gộp toàn bộ Data trong range lại rồi sort giảm dần theo PACKAGE_DATE thật (không còn gộp
        // theo từng ngày riêng như bản cũ) — TotalRowCount tính lại từ Data thật (KHÔNG dùng field
        // TotalRowCount lưu trong từng trang, vì field đó chỉ là số cục bộ lúc ghi, xem
        // OtdRawDataAppendService).
        var allItems = rows
            .SelectMany(r => DeserializeData(r.RawJsonContent))
            .OrderByDescending(ParsePackageDate)
            .ToList();

        int totalRowCount = allItems.Count;
        int totalPageCount = (int)Math.Ceiling(totalRowCount / (double)rowsPerPage);

        var pageItems = allItems.Skip((page - 1) * rowsPerPage).Take(rowsPerPage).ToList();

        // Field có thể bị sửa SAU lúc append (VD PO Number/Inbound Reference nhập sai được sửa
        // lại, đổi màu cấu hình EAN...) — làm mới lại từ dữ liệu SỐNG trước khi trả về, không tin
        // hẳn "ảnh chụp" đã lưu trong OTD_RawData. Không làm mới ASN ở đây vì API này không lọc
        // theo ASN (không ảnh hưởng tính nhất quán search-key/display như BuildByAsnAsync).
        await RefreshMutableFieldsAsync(pageItems, refreshAsn: true);

        return BuildResponse(totalPageCount, totalRowCount, pageItems);
    }

    // page/rowsPerPage: null -> giữ hành vi cũ (trả HẾT, không giới hạn, đúng như đã test thực tế
    // với API cũ khi không có field phân trang). Có giá trị -> phân trang thật theo Pagination/
    // RowsPerPage (tài liệu IT/khách hàng cung cấp), giống hệt cách BuildByDateRangeAsync đang làm.
    public async Task<SigmaProductDataResponse> BuildByAsnAsync(string asn, int? page, int? rowsPerPage)
    {
        // Quét toàn bộ RawJsonContent lọc theo ASN qua OPENJSON dưới SQL Server (đẩy việc lọc
        // xuống DB, không kéo hết mọi trang lên rồi mới lọc trong C#) — đã test kỹ thuật này lúc
        // soi field PACKAGE_DATE/SHIPPING_DATE trước đó.
        var jsonRows = await _db.Database.SqlQuery<string>($@"
            SELECT CAST(d.[value] AS nvarchar(max)) AS [Value]
            FROM OTD_RawData r
            CROSS APPLY OPENJSON(r.RawJsonContent, '$.body.Data') d
            WHERE JSON_VALUE(d.[value], '$.ASN') = {asn}")
            .ToListAsync();

        var items = jsonRows
            .Select(j => JsonSerializer.Deserialize<SigmaProductDataItem>(j))
            .Where(i => i != null)
            .Select(i => i!)
            .OrderByDescending(ParsePackageDate)
            .ToList();

        int totalRowCount = items.Count;
        List<SigmaProductDataItem> result;
        int totalPageCount;

        if (rowsPerPage is > 0)
        {
            int p = page is > 0 ? page.Value : 1;
            totalPageCount = (int)Math.Ceiling(totalRowCount / (double)rowsPerPage.Value);
            result = items.Skip((p - 1) * rowsPerPage.Value).Take(rowsPerPage.Value).ToList();
        }
        else
        {
            totalPageCount = 1;
            result = items;
        }

        // KHÔNG làm mới ASN ở đây (refreshAsn: false) — client đang search theo đúng giá trị ASN
        // này, làm mới lại field ASN có thể khiến item trả về hiển thị ASN khác với cái vừa search,
        // gây hiểu lầm. Các field khác (DELIVERY_REFERENCE/RM_PO/EAN) vẫn làm mới bình thường.
        await RefreshMutableFieldsAsync(result, refreshAsn: false);

        return BuildResponse(totalPageCount, totalRowCount, result);
    }

    // "Ảnh chụp" trong OTD_RawData đông cứng tại thời điểm append — nếu sau đó ai sửa lại PO
    // Number/Inbound Reference/màu (đổi EAN)... trên dữ liệu gốc thì dữ liệu đã append KHÔNG tự
    // cập nhật theo. Hàm này làm mới lại các field CÓ THỂ bị sửa sau, tra theo CARTON_NO (đủ để
    // xác định đúng carton, không cần biết lại UNIT_SN) — giữ nguyên giá trị cũ nếu không tìm thấy
    // carton sống tương ứng (VD carton bị xoá sau đó) thay vì xoá trắng.
    private async Task RefreshMutableFieldsAsync(List<SigmaProductDataItem> items, bool refreshAsn)
    {
        if (items.Count == 0) return;

        var cartonNumbers = items.Select(i => i.CARTON_NO).Where(c => !string.IsNullOrEmpty(c)).Distinct().ToList();
        var cartons = await _db.CartonSnScanLogs.AsNoTracking()
            .Where(c => !c.IsDeleted && cartonNumbers.Contains(c.CartonNumber))
            .ToListAsync();
        var cartonByNumber = cartons
            .GroupBy(c => c.CartonNumber)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.Id).First());

        var colorMeta = await _serialConfig.GetColorMetaMapAsync();

        foreach (var item in items)
        {
            if (!cartonByNumber.TryGetValue(item.CARTON_NO, out var carton)) continue;

            if (refreshAsn && !string.IsNullOrWhiteSpace(carton.WarehouseReference))
                item.ASN = carton.WarehouseReference;
            if (!string.IsNullOrWhiteSpace(carton.InboundReference))
                item.DELIVERY_REFERENCE = carton.InboundReference;
            if (!string.IsNullOrWhiteSpace(carton.PoNumber))
                item.RM_PO = carton.PoNumber;
            if (colorMeta.TryGetValue(carton.Color ?? "", out var meta) && !string.IsNullOrWhiteSpace(meta.Ean))
                item.SLEEVE_SKU_LABEL_SCAN = meta.Ean;
        }
    }

    private static DateTime ParsePackageDate(SigmaProductDataItem item) =>
        DateTime.TryParseExact(item.PACKAGE_DATE, DateFormat, null, System.Globalization.DateTimeStyles.None, out var d)
            ? d : DateTime.MinValue;

    // internal — dùng lại nguyên xi bởi OtdRawDataReportService để đọc lại đúng cách dữ liệu đã
    // append, không viết lại logic parse JSON lần thứ 3 trong codebase (đã có ở đây +
    // OtdRawDataAppendService, xem ghi chú TryDeserializeData bên đó).
    internal static List<SigmaProductDataItem> DeserializeData(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var dataEl = doc.RootElement.GetProperty("body").GetProperty("Data");
            return JsonSerializer.Deserialize<List<SigmaProductDataItem>>(dataEl.GetRawText()) ?? new();
        }
        catch (JsonException)
        {
            return new();
        }
    }

    // ── Build từ dữ liệu sống (dùng bởi PmcWarehouseService.ConfirmOutboundAsync để append vào
    // OTD_RawData qua OtdRawDataAppendService) ─────────────────────────────────────────────────

    public async Task<List<SigmaProductDataItem>> BuildItemsForPalletsAsync(List<string> palletNumbers, DateTime shippedAt)
    {
        if (palletNumbers.Count == 0) return new();

        var cartons = await _db.CartonSnScanLogs.AsNoTracking()
            .Where(c => !c.IsDeleted && c.PalletNumber != null && palletNumbers.Contains(c.PalletNumber))
            .ToListAsync();

        var shippedPallets = palletNumbers.Distinct().ToDictionary(p => p, _ => shippedAt);

        var units = cartons
            .Where(c => c.PackageDate != null)
            .SelectMany(c => SplitSerials(c.Serial).Select(sn => (Carton: c, SerialNumber: sn)))
            .OrderByDescending(u => u.Carton.PackageDate)
            .ToList();

        return await BuildItemsAsync(units, shippedPallets);
    }

    // internal — dùng lại bởi OtdRawDataReportService.BackfillAsync để build ĐÚNG field mapping y
    // hệt lúc append thật (PmcWarehouseService.ConfirmOutboundAsync), chỉ khác chỗ gọi truyền vào
    // units/shippedPallets đã lọc sẵn CHỈ những UNIT_SN đang thiếu hẳn, và shippedPallets lấy lại
    // ScannedAt GỐC của từng pallet (không phải giờ hiện tại lúc bấm Backfill).
    internal async Task<List<SigmaProductDataItem>> BuildItemsAsync(
        List<(CartonSnScanLog Carton, string SerialNumber)> units,
        Dictionary<string, DateTime> shippedPallets)
    {
        var colorMeta = await _serialConfig.GetColorMetaMapAsync();

        var unitSns = units.Select(u => u.SerialNumber).Distinct().ToList();
        var productionLogs = await _db.ProductionInputLogs.AsNoTracking()
            .Where(p => p.SerialCode != null && unitSns.Contains(p.SerialCode)
                && p.ComponentList != null && p.ComponentList != "[]")
            .ToListAsync();
        var productionByUnit = productionLogs
            .GroupBy(p => p.SerialCode!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.DateFinished).First(), StringComparer.OrdinalIgnoreCase);

        var items = new List<SigmaProductDataItem>();
        foreach (var (carton, sn) in units)
        {
            string ean = colorMeta.TryGetValue(carton.Color ?? "", out var meta) ? meta.Ean : "";

            string shippingDate = carton.PalletNumber != null && shippedPallets.TryGetValue(carton.PalletNumber, out var scannedAt)
                ? scannedAt.ToString(DateFormat)
                : "";

            string magnet1 = "";
            string productionDate = "";
            if (productionByUnit.TryGetValue(sn, out var log))
            {
                var others = ExtractOtherComponentSerials(log.ComponentList, sn);
                magnet1 = others.FirstOrDefault() ?? "";
                if (log.DateFinished.HasValue)
                    productionDate = log.DateFinished.Value.AddHours(1).ToString(DateFormat);
            }

            items.Add(new SigmaProductDataItem
            {
                UNIT_SN = sn,
                SKU = SakuraService.Model,
                PACKAGE_DATE = carton.PackageDate!.Value.ToString(DateFormat),
                PALLET_NO = carton.PalletNumber ?? "",
                CARTON_NO = carton.CartonNumber,
                ASN = carton.WarehouseReference ?? "",
                DELIVERY_REFERENCE = carton.InboundReference ?? "",
                RM_PO = carton.PoNumber ?? "",
                SHIPPING_DATE = shippingDate,
                SLEEVE_SKU_LABEL_SCAN = ean,
                MAGNET_MIDDLE_PANEL_1 = magnet1,
                MAGNET_MIDDLE_PANEL_2 = "",
                PRODUCTION_DATE = productionDate
            });
        }
        return items;
    }

    // internal — dùng lại bởi OtdRawDataReportService để tách serial giống hệt cách build item thật.
    internal static List<string> SplitSerials(string serialCsv) =>
        serialCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    // Giống hệt SakuraLookupHandlers.SerialLookupHandler.ExtractOtherComponentSerials — component_list
    // là JSON array dạng [{"product_id":..,"lotNumber":"A0262230121",...}, ...], lấy lotNumber KHÁC
    // serial đang xét (UNIT_SN, chính là dòng FG ghi theo serial Back Panel).
    private static List<string> ExtractOtherComponentSerials(string? componentListJson, string excludeSerial)
    {
        if (string.IsNullOrWhiteSpace(componentListJson)) return new();
        try
        {
            using var doc = JsonDocument.Parse(componentListJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return new();
            return doc.RootElement.EnumerateArray()
                .Select(e => e.TryGetProperty("lotNumber", out var ln) ? ln.GetString() : null)
                .Where(s => !string.IsNullOrWhiteSpace(s) && !string.Equals(s, excludeSerial, StringComparison.OrdinalIgnoreCase))
                .Select(s => s!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (JsonException)
        {
            return new();
        }
    }

    private static SigmaProductDataResponse BuildResponse(int totalPageCount, int totalRowCount, List<SigmaProductDataItem> data) =>
        new()
        {
            Header = new SigmaProductDataHeader { Code = 200, Desc = "ok" },
            Body = new SigmaProductDataBody
            {
                TotalPageCount = totalPageCount,
                TotalRowCount = totalRowCount,
                Data = data,
                HANDLE_TIME = null,
                SERVER_TIME = SakuraService.ChinaNow().ToString(ServerTimeFormat)
            }
        };
}
