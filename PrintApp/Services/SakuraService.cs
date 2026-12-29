using System.Data;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PrintApp.Data;
using PrintApp.Models;
using ZplPrinter.Models;

namespace PrintApp.Services;

// Service chung cho các chức năng thuộc dự án Sakura.
// SN Label Print là chức năng đầu tiên — các chức năng Sakura khác sẽ được thêm vào đây.
public class SakuraService
{
    private readonly AppDbContext _context;

    // Model hiện tại luôn là RM15A — để hằng số cho dễ đổi sau này.
    public const string Model = "RM15A";

    // Giới hạn số lượng in mỗi lần. Nhập thủ công giữ mức thấp để tránh gõ nhầm;
    // in theo Work Order tin tưởng số liệu từ Odoo nên cho phép cao hơn.
    public const int ManualMaxQuantity = 500;
    public const int WorkOrderMaxQuantity = 5000;

    // Số sản phẩm/carton theo nghiệp vụ (khác với ZplTemplates.CartonSnPlaceholderCount — số ô
    // SN vật lý trên tem — dù hiện tại 2 số này trùng nhau = 10). Dùng để tính carton hiện tại
    // là đủ hộp (đúng bằng số này) hay lẻ hộp (phần dư còn lại của Work Order < số này).
    public const int CartonPcsPerCarton = 10;

    private const string Base34Alphabet = "0123456789ABCDEFGHJKLMNPQRSTUVWXYZ"; // không có O, I
    private const int Base34 = 34;
    public const int MaxRunningNumberInt = Base34 * Base34 * Base34 - 1; // "ZZZ" = 39303

    // Variant Code <-> Color <-> SKU/PV ID/Description/Ean giờ đọc từ SM_Sakura_ProductVariant
    // qua SerialConfigService (KHÔNG cache — xem service đó) — KHÔNG còn hardcode ở đây nữa. Cấu
    // trúc Serial (Model prefix, độ dài từng đoạn) vẫn giữ nguyên là hằng số code (xem comment ở
    // Models/ProductVariant.cs — đổi cấu trúc luôn cần sửa code dù "config" hay không).

    private readonly ViidooService _viidoo;
    private readonly SerialConfigService _serialConfig;
    private readonly IReadOnlyList<CartonDeliveryAddressMapping> _deliveryAddressMappings;

    public SakuraService(AppDbContext context, ViidooService viidoo, SerialConfigService serialConfig,
        IOptions<CartonDeliveryOptions> cartonDeliveryOptions)
    {
        _context = context;
        _viidoo = viidoo;
        _serialConfig = serialConfig;
        _deliveryAddressMappings = cartonDeliveryOptions.Value.AddressMappings;
    }

    // ── Base34 helpers ────────────────────────────────────────────────────────

    public static string Base34Encode(int value)
    {
        if (value < 0)
            throw new ArgumentOutOfRangeException(nameof(value), "Giá trị phải >= 0.");

        if (value == 0) return "0";

        var sb = new StringBuilder();
        while (value > 0)
        {
            sb.Insert(0, Base34Alphabet[value % Base34]);
            value /= Base34;
        }
        return sb.ToString();
    }

    public static int Base34Decode(string s)
    {
        if (string.IsNullOrEmpty(s))
            throw new ArgumentException("Chuỗi base34 rỗng.", nameof(s));

        int result = 0;
        foreach (char raw in s)
        {
            char c = char.ToUpperInvariant(raw);
            int idx = Base34Alphabet.IndexOf(c);
            if (idx < 0)
                throw new ArgumentException($"Ký tự không hợp lệ trong chuỗi base34: '{raw}'.", nameof(s));
            result = result * Base34 + idx;
        }
        return result;
    }

    public async Task<string> ResolveColorAsync(string variant)
    {
        var variantColorMap = await _serialConfig.GetVariantColorMapAsync();
        return variantColorMap.TryGetValue(variant, out var color) ? color
            : throw new SakuraValidationException("common.invalidVariant", $"Variant không hợp lệ: {variant}", new { variant });
    }

    // Chấp nhận cả tên màu (không phân biệt hoa/thường) lẫn mã variant ("00"/"01"/"02")
    // vì chưa biết API Work Order thật sẽ trả về dạng nào.
    public async Task<string?> TryResolveVariantFromColorAsync(string colorOrVariant)
    {
        if (string.IsNullOrWhiteSpace(colorOrVariant)) return null;
        string s = colorOrVariant.Trim();

        var variants = await _serialConfig.GetVariantsAsync();
        var byVariant = variants.FirstOrDefault(v => string.Equals(v.Variant, s, StringComparison.OrdinalIgnoreCase));
        if (byVariant.Variant != null) return byVariant.Variant;

        var byColor = variants.FirstOrDefault(v => string.Equals(v.Color, s, StringComparison.OrdinalIgnoreCase));
        return byColor.Variant;
    }

    // Trích màu từ mã variant (2 ký tự ngay sau model "RM15A") của 1 serial đã in/laser.
    // Dùng ở trạm Laser (Back Panel) để đối chiếu màu SN vừa quét với màu Work Order.
    // Trả về null nếu serial không đúng định dạng (sai model, quá ngắn, variant lạ).
    public async Task<string?> TryResolveColorFromSerialAsync(string serial)
    {
        if (string.IsNullOrWhiteSpace(serial)) return null;
        string s = serial.Trim().ToUpperInvariant();
        // Serial luôn đúng 15 ký tự: Model(5) + variant(2) + year(1) + day(3) + line(1) + running(3).
        if (s.Length != 15 || !s.StartsWith(Model)) return null;

        string variant = s.Substring(Model.Length, 2);
        var variantColorMap = await _serialConfig.GetVariantColorMapAsync();
        return variantColorMap.TryGetValue(variant, out var color) ? color : null;
    }

    // SN quét vào trạm Middle bị cắt mất 4 ký tự đầu "RM15" so với serial đầy đủ ở trạm
    // Laser/Back Panel — chỉ còn "A" + variant(2) + year(1) + day(3) + line(1) + running(3)
    // = 11 ký tự. Vị trí variant (ngay sau "A") không đổi, chỉ khác độ dài/model prefix.
    private const string MiddleModel = "A";

    public async Task<string?> TryResolveColorFromMiddleSerialAsync(string serial)
    {
        if (string.IsNullOrWhiteSpace(serial)) return null;
        string s = serial.Trim().ToUpperInvariant();
        if (s.Length != 11 || !s.StartsWith(MiddleModel)) return null;

        string variant = s.Substring(MiddleModel.Length, 2);
        var variantColorMap = await _serialConfig.GetVariantColorMapAsync();
        return variantColorMap.TryGetValue(variant, out var color) ? color : null;
    }

    // Tách cấu trúc 1 serial SnLabel (Model+variant+year+day+line+running) mà KHÔNG đòi hỏi
    // variant phải là màu hợp lệ (khác TryResolveColorFromSerial) — dùng ở bước verify-serial
    // (Check EAN -> Check Color & Serial Number) để vẫn lấy được Variant/Line/RunningNumber
    // ghi vào lịch sử SM_SNLabelPrint ngay cả khi bước Check Color bị FAIL (màu không khớp).
    // Trả về false nếu serial sai độ dài/model — khi đó không có gì để ghi lại.
    public static bool TryParseSerialParts(string serial, out string variant, out string line, out string runningNumber, out int runningNumberInt)
    {
        variant = ""; line = ""; runningNumber = ""; runningNumberInt = 0;
        if (string.IsNullOrWhiteSpace(serial)) return false;

        string s = serial.Trim().ToUpperInvariant();
        if (s.Length != 15 || !s.StartsWith(Model)) return false;

        variant = s.Substring(5, 2);
        line = s.Substring(11, 1);
        runningNumber = s.Substring(12, 3);
        try
        {
            runningNumberInt = Base34Decode(runningNumber);
        }
        catch (ArgumentException)
        {
            return false;
        }
        return true;
    }

    // ── Serial number formatting ─────────────────────────────────────────────

    public static string BuildSerial(string variant, DateTime productionDate, string line, string runningNumber)
    {
        char yearChar = (char)('0' + (productionDate.Year % 10));
        string day = productionDate.DayOfYear.ToString("D3");
        return $"{Model}{variant}{yearChar}{day}{line}{runningNumber}";
    }

    private static string FormatRunning(int runningInt) => Base34Encode(runningInt).PadLeft(3, '0');

    // ── SN Label generation (concurrency-safe) ───────────────────────────────

    public async Task<List<SnLabelPrint>> GenerateNextSerialsAsync(
        DateTime date, string variant, string line, int quantity, string? printedBy,
        string? workOrder = null, int? workOrderTotalQuantity = null)
    {
        int maxQuantity = string.IsNullOrWhiteSpace(workOrder) ? ManualMaxQuantity : WorkOrderMaxQuantity;
        if (quantity < 1 || quantity > maxQuantity)
            throw new SakuraValidationException("print.invalidQuantity", $"Số lượng phải từ 1 đến {maxQuantity}.", new { max = maxQuantity });
        if (!await _serialConfig.IsValidProductionLineAsync(line))
            throw new SakuraValidationException("print.invalidLine", "Line không hợp lệ (chỉ 0 hoặc 1).");

        string color = await ResolveColorAsync(variant); // throws if invalid
        DateTime prodDate = date.Date;

        const int maxRetries = 5;
        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                // Khóa ngày sản xuất theo lần in ĐẦU TIÊN của Work Order này — bất kể ngày
                // hiện tại trên form là gì, để toàn bộ nhãn cùng 1 WO luôn dùng chung 1 ngày
                // (vd in 2000/3000 ngày 8/7, hôm sau in tiếp 1000 còn lại vẫn phải ra ngày 8/7).
                if (!string.IsNullOrWhiteSpace(workOrder))
                {
                    var existingDate = await _context.SnLabelPrints
                        .Where(x => x.WorkOrder == workOrder)
                        .OrderBy(x => x.PrintedAt)
                        .Select(x => (DateTime?)x.ProductionDate)
                        .FirstOrDefaultAsync();
                    if (existingDate is DateTime lockedDate)
                        prodDate = lockedDate;
                }

                // Re-check "còn lại bao nhiêu" ngay trong transaction — phòng trường hợp
                // người khác đã in thêm cho cùng Work Order này sau khi lookup nhưng
                // trước khi bấm PRINT (vd 2 máy cùng thao tác 1 WO).
                if (!string.IsNullOrWhiteSpace(workOrder) && workOrderTotalQuantity is int totalQty)
                {
                    int alreadyPrinted = await _context.SnLabelPrints
                        .Where(x => x.WorkOrder == workOrder && (x.Status == null || x.Status == "PASS"))
                        .CountAsync();
                    int woRemaining = totalQty - alreadyPrinted;
                    if (quantity > woRemaining)
                    {
                        int clampedRemaining = Math.Max(0, woRemaining);
                        throw new SakuraConflictException(
                            "print.workOrderQuantityExceeded",
                            $"Work Order '{workOrder}' chỉ còn {clampedRemaining} trên tổng {totalQty} có thể in (đã in {alreadyPrinted}).",
                            new { wo = workOrder, remaining = clampedRemaining, total = totalQty, printed = alreadyPrinted });
                    }
                }

                int lastRunning = await _context.SnLabelPrints
                    .Where(x => x.ProductionDate == prodDate && x.ProductionLine == line && x.Variant == variant)
                    .Select(x => (int?)x.RunningNumberInt)
                    .MaxAsync() ?? -1;

                int startRunning = lastRunning + 1;
                if (startRunning + quantity - 1 > MaxRunningNumberInt)
                {
                    int remaining = Math.Max(0, MaxRunningNumberInt - startRunning + 1);
                    throw new SakuraConflictException(
                        "print.serialCapacityExceeded",
                        $"Không thể sinh serial: số thứ tự sẽ vượt quá ZZZ ({MaxRunningNumberInt}). " +
                        $"Chỉ còn {remaining} serial khả dụng cho {color} / Line {line} / {prodDate:yyyy-MM-dd}.",
                        new { max = MaxRunningNumberInt, remaining, color, line, date = prodDate.ToString("yyyy-MM-dd") });
                }

                var batchId = Guid.NewGuid();
                // PrintedAt hiển thị trên History -> lưu giờ Trung Quốc (UTC+8) theo yêu cầu
                // riêng. KHÔNG đụng tới ProductionDate (prodDate) — đó là ngày người dùng tự
                // chọn/khoá cho Work Order, không phải giờ hệ thống, nên vẫn giữ nguyên.
                var printedAt = VietnamNow().AddHours(1);
                var rows = new List<SnLabelPrint>(quantity);

                for (int i = 0; i < quantity; i++)
                {
                    int runningInt = startRunning + i;
                    string runningStr = FormatRunning(runningInt);
                    string serial = BuildSerial(variant, prodDate, line, runningStr);

                    rows.Add(new SnLabelPrint
                    {
                        SerialNumber = serial,
                        Model = Model,
                        Variant = variant,
                        Color = color,
                        ProductionLine = line,
                        ProductionDate = prodDate,
                        RunningNumber = runningStr,
                        RunningNumberInt = runningInt,
                        PrintedAt = printedAt,
                        PrintedBy = printedBy,
                        BatchId = batchId,
                        WorkOrder = workOrder
                    });
                }

                _context.SnLabelPrints.AddRange(rows);
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return rows;
            }
            catch (DbUpdateException ex) when (IsUniqueViolation(ex))
            {
                await tx.RollbackAsync();
                // Va chạm với 1 request khác đang sinh cùng lúc — thử lại với MAX mới.
                continue;
            }
            catch
            {
                await tx.RollbackAsync();
                throw;
            }
        }

        throw new SakuraConflictException("print.concurrencyFailed", "Không thể sinh serial do tranh chấp đồng thời quá nhiều lần, vui lòng thử lại.");
    }

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2601 || sqlEx.Number == 2627);

    // Tổng số label đã in THÀNH CÔNG (Status = PASS, hoặc NULL = dòng cũ từ flow tự sinh
    // serial — luôn coi là đã in xong) cho 1 Work Order — không phân biệt ngày/line, cộng dồn
    // qua nhiều lượt in khác nhau. Dòng FAIL/PENDING (chưa qua hết Check EAN -> Check Color &
    // Serial Number -> Print Label) KHÔNG được tính, vì chưa thực sự in ra được cái nào.
    // Dùng để tính "còn lại bao nhiêu" khi lookup.
    public async Task<int> GetWorkOrderPrintedCountAsync(string workOrder)
    {
        return await _context.SnLabelPrints
            .AsNoTracking()
            .CountAsync(x => x.WorkOrder == workOrder && (x.Status == null || x.Status == "PASS"));
    }

    // ── Carton SN Label — Work Order tracking (SM_Sakura_CartonLabel_Data) ──────────

    // Tổng số serial đã in thành công cho Work Order này (cộng dồn qua mọi carton) — dùng để
    // tính remaining + carton hiện tại đủ hộp hay lẻ hộp (xem CartonWorkOrderLookupResponse).
    // 1 dòng = 1 carton (không phải 1 dòng/serial nữa) nên phải SUM CountSerial, không đếm dòng.
    public async Task<int> GetCartonWorkOrderPrintedCountAsync(string workOrder)
    {
        return await _context.CartonSnScanLogs
            .AsNoTracking()
            .Where(x => x.WorkOrder == workOrder)
            .SumAsync(x => (int?)x.CountSerial) ?? 0;
    }

    // Serial giờ lưu dạng CSV nhiều serial/carton trong 1 dòng (VD "SN1,SN2,SN3") — so khớp theo
    // TOKEN đầy đủ (không phải substring) bằng cách bọc dấu phẩy 2 đầu cả cột lẫn giá trị cần
    // tìm, để "RM15A...01" không bị match nhầm bởi "RM15A...010".
    public async Task<bool> IsCartonSerialAlreadyUsedAsync(string serial)
    {
        string needle = "," + serial + ",";
        return await _context.CartonSnScanLogs
            .AsNoTracking()
            .AnyAsync(x => ("," + x.Serial + ",").Contains(needle));
    }

    // Carton Number không được trùng — mỗi carton (thùng) là 1 định danh vật lý riêng, đã in
    // rồi thì không cho nhập lại. Check toàn bộ bảng (không giới hạn theo Work Order).
    public async Task<bool> IsCartonNumberAlreadyUsedAsync(string cartonNumber)
    {
        return await _context.CartonSnScanLogs.AsNoTracking().AnyAsync(x => x.CartonNumber == cartonNumber);
    }

    // Thị trường HongKong (mã sản phẩm KHÔNG chứa "C54") không quét Carton Number bằng tay như
    // thị trường KF — hệ thống tự sinh theo ĐÚNG quy tắc nghiệp vụ: "C-RM15A-Y-XXXXX"
    //   C      = prefix cố định ("Carton")
    //   RM15A  = SKU/PV ID (Model) — DÙNG CHUNG cho cả 3 màu Blue/Pink/Green, không phân biệt màu
    //   Y      = chữ số cuối của năm tạo (VD 2026 -> "6") — chỉ để tra cứu/hiển thị, KHÔNG dùng để
    //            tính số chạy (số chạy KHÔNG reset theo năm)
    //   XXXXX  = số chạy 00001-99999, dùng CHUNG cho mọi màu, không bao giờ reset — luôn lấy max
    //            hiện có + 1, cùng pattern với GenerateAndAssignPalletNumberAsync (Pallet Number).
    // Vẫn đi qua ĐÚNG quy trình check trùng + in như Carton Number gõ tay (xem CartonSN.cshtml
    // autoAssignCartonNumber()) — va chạm hiếm gặp giữa nhiều trạm chỉ khiến front-end xin số khác.
    private const int MaxAutoCartonRunningNumber = 99999;

    public async Task<string> GenerateAutoCartonNumberAsync()
    {
        string prefix = $"C-{Model}-";

        var existing = await _context.CartonSnScanLogs
            .Where(x => x.CartonNumber.StartsWith(prefix))
            .Select(x => x.CartonNumber)
            .ToListAsync();

        // Số chạy luôn là phần SAU DẤU GẠCH NGANG CUỐI CÙNG ("C-RM15A-Y-XXXXX" -> "XXXXX") — không
        // đọc theo Y vì Y chỉ 1 chữ số, có thể lặp lại qua các năm (VD 2026 và 2036 cùng là "6").
        int max = 0;
        foreach (string cn in existing)
        {
            int lastDash = cn.LastIndexOf('-');
            if (lastDash >= 0 && int.TryParse(cn.Substring(lastDash + 1), out int n) && n > max)
                max = n;
        }

        string yearDigit = (ChinaNow().Year % 10).ToString();

        for (int next = max + 1; next <= MaxAutoCartonRunningNumber; next++)
        {
            string candidate = $"{prefix}{yearDigit}-{next:D5}";
            if (!await IsCartonNumberAlreadyUsedAsync(candidate))
                return candidate;
        }

        throw new SakuraConflictException("cartonLabel.autoCartonNumberCapacityExceeded", $"Không thể tự sinh Carton Number: đã vượt quá {MaxAutoCartonRunningNumber}.", new { max = MaxAutoCartonRunningNumber });
    }

    // 4 điều kiện check khi quét 1 SN vào carton: (1) định dạng — dùng lại TryParseSerialParts
    // (cùng logic serial RM15A đang dùng ở SnLabel), (2) trùng trong lần quét hiện tại — client tự
    // check bằng string/array, không cần tới server, (3) đã được quét/in ở carton khác chưa —
    // check tại đây (đã in thành công không thể chọn lại, kể cả khác Work Order), (4) màu embed
    // trong Serial phải khớp màu của Work Order/Carton đang in (tránh quét nhầm serial khác màu
    // vào carton — trước đây KHÔNG check bước này nên lọt được serial sai màu).
    public async Task<(bool Ok, string? ErrorCode, string? ErrorMessage)> ValidateCartonSerialAsync(string serial, string? expectedColor)
    {
        if (!TryParseSerialParts(serial, out _, out _, out _, out _))
            return (false, "cartonLabel.invalidSerialFormat", $"Serial '{serial}' không đúng định dạng.");

        if (await IsCartonSerialAlreadyUsedAsync(serial))
            return (false, "cartonLabel.serialAlreadyUsed", $"Serial '{serial}' đã được quét/in trước đó.");

        if (!string.IsNullOrWhiteSpace(expectedColor))
        {
            string? serialColor = await TryResolveColorFromSerialAsync(serial);
            if (serialColor == null || !string.Equals(serialColor, expectedColor, StringComparison.OrdinalIgnoreCase))
                return (false, "cartonLabel.colorMismatch", $"Serial '{serial}' là màu {serialColor ?? "?"}, không khớp màu {expectedColor} của carton.");
        }

        return (true, null, null);
    }

    // Gọi SAU KHI ZPL coi như đã "in xong" (bridge thành công, hoặc Preview theo yêu cầu test
    // hiện tại) — lưu 1 DÒNG DUY NHẤT cho cả carton: Serial là toàn bộ serial không rỗng nối
    // bằng dấu phẩy, CountSerial là số lượng serial trong chuỗi đó (10, hoặc phần dư nếu lẻ hộp).
    //
    // Nếu palletId được truyền vào (Pallet ID đang nhập trên UI lúc in carton này), gom thẳng
    // carton vào pallet đó luôn — không cần thao tác "Manage" thủ công như ScanCartonIntoPalletAsync.
    // Carton KHÔNG được gán Pallet Number ở đây — PalletNumber chỉ sinh lúc "Print Pallet Label"
    // (BuildPalletLabelZplAsync), mỗi lần in là 1 Pallet Number MỚI cho đúng lô carton đang
    // "pending" (PalletNumber còn null) tại thời điểm đó. 1 Pallet ID (1 WO) có thể trải qua
    // NHIỀU Pallet Number theo thời gian — mỗi Pallet Number ứng với 1 tem/1 pallet vật lý đã in.
    // Carton đã in thật rồi nên KHÔNG được throw ở đây: nếu pallet đang gom màu khác thì bỏ qua
    // việc gán PalletId/PalletNumber (vẫn lưu carton bình thường) và trả về cảnh báo cho caller.
    public async Task<string?> RecordCartonScanAsync(string workOrder, string cartonNumber, string color, string condition, IReadOnlyList<string> orderedSlots, string? palletId,
        string? poNumber = null, string? inboundReference = null, string? warehouseReference = null, bool includeCartonDelivery = false)
    {
        var nonEmpty = orderedSlots.Select(s => (s ?? "").Trim()).Where(s => s.Length > 0).ToList();
        if (nonEmpty.Count == 0) return null;

        // includeCartonDelivery = true (thị trường HongKong — client tự biết sẵn từ lúc lookup WO, KHÔNG
        // tốn round-trip đoán lại market ở đây) -> tra thêm Delivery Address từ Odoo (field
        // "x_deliveryaddress" trên Work Order, xem ViidooService.SearchAsync) để snapshot NGAY LÚC
        // IN, giống PoNumber/InboundReference/WarehouseReference bên dưới (không cần đợi Pallet
        // "chốt" hay Reprint/Repack mới tra). Best-effort — lỗi Odoo ở bước này KHÔNG được chặn lưu
        // carton (đã in thật rồi); Reprint/Repack vẫn có fallback tự tra lại nếu vẫn trống.
        string? deliveryAddress = null;
        if (includeCartonDelivery)
        {
            try
            {
                var wo = await _viidoo.SearchAsync(workOrder);
                deliveryAddress = wo?.DeliveryAddress;
            }
            catch { /* best-effort — bỏ qua, Reprint/Repack sẽ tự tra lại nếu vẫn trống */ }
        }

        string? trimmedPalletId = string.IsNullOrWhiteSpace(palletId) ? null : palletId.Trim();
        string? attachWarning = null;
        if (trimmedPalletId != null)
        {
            // 1 Pallet ID chỉ được chứa carton của ĐÚNG 1 Work Order (Work Order đi liền với PO
            // Number — gộp 2 Work Order vào chung 1 pallet sẽ làm sai lệch PO Number trên tem
            // Pallet Label) — kiểm tra y hệt cách đang chặn khác màu bên dưới.
            var existing = await _context.CartonSnScanLogs
                .Where(x => x.PalletId == trimmedPalletId)
                .Select(x => new { x.Color, x.WorkOrder })
                .FirstOrDefaultAsync();
            if (existing != null && !string.Equals(existing.WorkOrder, workOrder, StringComparison.OrdinalIgnoreCase))
            {
                attachWarning = $"Carton '{cartonNumber}' đã lưu nhưng KHÔNG được gom vào Pallet '{trimmedPalletId}' vì khác Work Order ({workOrder} so với {existing.WorkOrder}).";
                trimmedPalletId = null;
            }
            else if (existing != null && !string.Equals(existing.Color, color, StringComparison.OrdinalIgnoreCase))
            {
                attachWarning = $"Carton '{cartonNumber}' đã lưu nhưng KHÔNG được gom vào Pallet '{trimmedPalletId}' vì khác màu ({color} so với {existing.Color}).";
                trimmedPalletId = null;
            }
        }

        // Hiển thị trên History -> lưu giờ Trung Quốc (UTC+8) theo yêu cầu riêng.
        var scanDate = VietnamNow().AddHours(1);
        var row = new CartonSnScanLog
        {
            Serial = string.Join(",", nonEmpty),
            ScanDate = scanDate,
            CountSerial = nonEmpty.Count,
            WorkOrder = workOrder,
            CartonNumber = cartonNumber,
            Color = color,
            Condition = condition,
            Date = int.Parse(scanDate.ToString("yyyyMMdd")),
            PalletId = trimmedPalletId,
            // Snapshot NGAY LÚC IN CARTON (không đợi Pallet "chốt" mới có — xem
            // BuildPalletLabelZplAsync) — để Reprint Carton (tem Carton Delivery, thị trường KF)
            // luôn có sẵn PO/Inbound/Warehouse/Delivery Address dù pallet CHƯA từng chốt lần nào.
            // Pallet "chốt" sau này (nếu có) vẫn ghi đè lại đúng theo BuildPalletLabelZplAsync như
            // cũ — giá trị ở đây chỉ là snapshot TẠM cho tới khi đó.
            PoNumber = poNumber?.Trim() ?? "",
            InboundReference = inboundReference?.Trim() ?? "",
            WarehouseReference = warehouseReference?.Trim() ?? "",
            DeliveryAddress = deliveryAddress
        };
        _context.CartonSnScanLogs.Add(row);
        await _context.SaveChangesAsync();
        return attachWarning;
    }

    // ── Resolve Pallet ID cho 1 Work Order — 1 WO chỉ có ĐÚNG 1 Pallet ID trong suốt vòng đời
    // (khác WO thì không được lẫn, xem check Work Order trong RecordCartonScanAsync/
    // ScanCartonIntoPalletAsync ở trên). WO đã có Pallet ID từ trước (đã từng lưu carton kèm
    // Pallet ID) -> trả về đúng cái đó, dùng lại mãi mãi cho WO này — KHÔNG tự sinh mới, kể cả
    // sau khi đã "chốt"/in tem xong. WO hoàn toàn mới -> tự sinh Pallet ID kế tiếp
    // ("PALLET-{max+1:D3}", tính theo số lớn nhất đang có trong toàn hệ thống, không phân biệt
    // WO). Chỉ là gợi ý/best-effort — Pallet ID thật sự chỉ "chốt" khi carton đầu tiên được lưu
    // kèm nó (RecordCartonScanAsync), lúc đó check khác WO ở trên mới là chặn thật sự.
    public async Task<string> ResolvePalletIdForWorkOrderAsync(string workOrder)
    {
        string? existing = await _context.CartonSnScanLogs
            .Where(x => x.WorkOrder == workOrder && x.PalletId != null)
            .Select(x => x.PalletId)
            .FirstOrDefaultAsync();
        if (existing != null) return existing;

        const string prefix = "PALLET-";
        var allIds = await _context.CartonSnScanLogs
            .Where(x => x.PalletId != null && x.PalletId.StartsWith(prefix))
            .Select(x => x.PalletId!)
            .Distinct()
            .ToListAsync();

        int max = 0;
        foreach (string id in allIds)
        {
            if (int.TryParse(id.Substring(prefix.Length), out int n) && n > max)
                max = n;
        }

        return prefix + (max + 1).ToString("D3");
    }

    // ── Print Pallet (Main Pallet Label) — gom nhiều carton đã in (SM_Sakura_CartonLabel_Data)
    // vào 1 Pallet ID do người vận hành tự đặt (vd "PALLET-001"), đếm số thùng/unit realtime,
    // sinh Pallet Number tự động lúc "chốt"/in tem. ──────────────────────────────────────────

    // Danh sách carton ĐANG CHỜ IN (PalletNumber còn null — chưa thuộc lô/tem Pallet nào đã in)
    // của 1 Pallet ID + tổng số thùng/unit — dùng cho cả badge realtime lẫn bảng trong modal
    // "Quản lý Pallet". Carton đã có Pallet Number (đã in tem rồi ở 1 lần Print trước) không còn
    // hiện ở đây nữa — coi như đã "chốt"/đóng gói vào 1 pallet vật lý riêng (xem
    // BuildPalletLabelZplAsync sinh Pallet Number mới cho đúng lô pending này mỗi lần in).
    public async Task<(int BoxCount, int UnitCount, List<CartonSnScanLog> Boxes)> GetPalletBoxesAsync(string palletId)
    {
        if (string.IsNullOrWhiteSpace(palletId))
            return (0, 0, new List<CartonSnScanLog>());

        var boxes = await _context.CartonSnScanLogs
            .AsNoTracking()
            .Where(x => x.PalletId == palletId && x.PalletNumber == null)
            .OrderBy(x => x.ScanDate)
            .ToListAsync();

        return (boxes.Count, boxes.Sum(x => x.CountSerial), boxes);
    }

    // Quét/thêm 1 Carton Number (đã in trước đó) vào 1 Pallet ID. Tự chặn: carton không tồn
    // tại, carton đã thuộc pallet khác, carton khác màu HOẶC khác Work Order với pallet đang gom
    // (1 Pallet ID chỉ được chứa carton của đúng 1 Work Order — Work Order đi liền với PO Number).
    // Idempotent nếu carton đã thuộc đúng pallet này rồi (bấm/quét lại không báo lỗi).
    public async Task<(int BoxCount, int UnitCount, List<CartonSnScanLog> Boxes)> ScanCartonIntoPalletAsync(string palletId, string cartonNumber, string color)
    {
        if (string.IsNullOrWhiteSpace(palletId))
            throw new SakuraValidationException("cartonLabel.pallet.palletIdMissing", "Thiếu Pallet ID.");
        if (string.IsNullOrWhiteSpace(cartonNumber))
            throw new SakuraValidationException("cartonLabel.cartonNumberMissing", "Thiếu Carton Number.");

        string trimmedCarton = cartonNumber.Trim();
        var row = await _context.CartonSnScanLogs.FirstOrDefaultAsync(x => x.CartonNumber == trimmedCarton);
        if (row == null)
            throw new SakuraValidationException("cartonLabel.pallet.cartonNotFound", $"Không tìm thấy Carton Number '{trimmedCarton}' đã được in trước đó.", new { cartonNumber = trimmedCarton });

        if (!string.IsNullOrEmpty(row.PalletId) && row.PalletId != palletId)
            throw new SakuraConflictException("cartonLabel.pallet.cartonInAnotherPallet", $"Carton Number '{trimmedCarton}' đã thuộc Pallet ID '{row.PalletId}'.", new { cartonNumber = trimmedCarton, palletId = row.PalletId });

        if (!string.Equals(row.Color ?? "", color ?? "", StringComparison.OrdinalIgnoreCase))
            throw new SakuraValidationException("cartonLabel.pallet.colorMismatch", $"Carton Number '{trimmedCarton}' khác màu ({row.Color}) với Pallet đang gom ({color}).", new { cartonNumber = trimmedCarton, cartonColor = row.Color, palletColor = color });

        string? existingWorkOrder = await _context.CartonSnScanLogs
            .Where(x => x.PalletId == palletId && x.CartonNumber != trimmedCarton)
            .Select(x => x.WorkOrder)
            .FirstOrDefaultAsync();
        if (existingWorkOrder != null && !string.Equals(existingWorkOrder, row.WorkOrder, StringComparison.OrdinalIgnoreCase))
            throw new SakuraValidationException("cartonLabel.pallet.workOrderMismatch", $"Carton Number '{trimmedCarton}' thuộc Work Order '{row.WorkOrder}', khác với Work Order '{existingWorkOrder}' đang gom vào Pallet này.", new { cartonNumber = trimmedCarton, cartonWorkOrder = row.WorkOrder, palletWorkOrder = existingWorkOrder });

        if (row.PalletId != palletId)
        {
            // PalletNumber KHÔNG gán ở đây — chỉ sinh lúc "Print Pallet Label" (xem
            // BuildPalletLabelZplAsync), carton mới gắn vào coi như "pending" cho lần in kế tiếp.
            row.PalletId = palletId;
            await _context.SaveChangesAsync();
        }

        return await GetPalletBoxesAsync(palletId);
    }

    // Gỡ 1 carton khỏi pallet (xoá 1 dòng trong bảng "Quản lý Pallet") — chỉ gỡ nếu carton đó
    // thực sự đang thuộc đúng Pallet ID này. Đánh dấu thêm IsDeleted = true để biết dòng nào đã
    // bị gỡ qua nút Delete này (CHỈ để tra cứu/audit — không đổi logic đếm số lượng/chặn trùng
    // Carton Number-Serial/History ở nơi khác, những chỗ đó vẫn không lọc theo cột này).
    public async Task<(int BoxCount, int UnitCount, List<CartonSnScanLog> Boxes)> UnscanCartonFromPalletAsync(string palletId, string cartonNumber)
    {
        if (string.IsNullOrWhiteSpace(palletId))
            throw new SakuraValidationException("cartonLabel.pallet.palletIdMissing", "Thiếu Pallet ID.");
        if (string.IsNullOrWhiteSpace(cartonNumber))
            throw new SakuraValidationException("cartonLabel.cartonNumberMissing", "Thiếu Carton Number.");

        string trimmedCarton = cartonNumber.Trim();
        var row = await _context.CartonSnScanLogs.FirstOrDefaultAsync(x => x.CartonNumber == trimmedCarton && x.PalletId == palletId);
        if (row == null)
            throw new SakuraValidationException("cartonLabel.pallet.cartonNotFound", $"Carton Number '{trimmedCarton}' không thuộc Pallet ID '{palletId}'.", new { cartonNumber = trimmedCarton, palletId });

        // Carton đã có Pallet Number (đã in tem ở 1 lần Print trước) coi như đã đóng gói thật vào
        // 1 pallet vật lý rồi -> không cho gỡ nữa (tránh làm sai lệch tem/PDF417 đã in ra).
        if (row.PalletNumber != null)
            throw new SakuraConflictException("cartonLabel.pallet.cartonAlreadyPrinted", $"Carton Number '{trimmedCarton}' đã được in vào tem Pallet '{row.PalletNumber}' rồi, không thể gỡ khỏi Pallet nữa.", new { cartonNumber = trimmedCarton, palletId, palletNumber = row.PalletNumber });

        row.PalletId = null;
        row.IsDeleted = true;
        await _context.SaveChangesAsync();

        return await GetPalletBoxesAsync(palletId);
    }

    // Sinh Pallet Number kế tiếp dạng "P-RM15A-XXXXX" (RM15A cố định theo Model hiện tại, XXXXX
    // chạy 00001-99999, KHÔNG phân biệt màu). Cùng pattern concurrency-safe (transaction
    // Serializable + retry khi va chạm unique) với GenerateNextSerialsAsync ở trên.
    private const int MaxPalletRunningNumber = 99999;

    // Sinh Pallet Number + gán ngay vào toàn bộ carton của pallet TRONG CÙNG 1 transaction —
    // để unique violation (2 request cùng sinh trùng số) bị bắt và retry được ở đúng chỗ, giống
    // GenerateNextSerialsAsync (khác với generate rồi save riêng ở ngoài, sẽ không retry được
    // khi va chạm).
    private async Task<string> GenerateAndAssignPalletNumberAsync(List<CartonSnScanLog> rows)
    {
        string prefix = $"P-{Model}-";

        const int maxRetries = 5;
        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                var existing = await _context.CartonSnScanLogs
                    .Where(x => x.PalletNumber != null && x.PalletNumber.StartsWith(prefix))
                    .Select(x => x.PalletNumber!)
                    .Distinct()
                    .ToListAsync();

                int max = -1;
                foreach (string pn in existing)
                {
                    if (int.TryParse(pn.Substring(prefix.Length), out int n) && n > max)
                        max = n;
                }

                int next = max + 1;
                if (next > MaxPalletRunningNumber)
                    throw new SakuraConflictException("cartonLabel.pallet.numberCapacityExceeded", $"Không thể sinh Pallet Number: đã vượt quá {MaxPalletRunningNumber}.", new { max = MaxPalletRunningNumber });

                string candidate = prefix + next.ToString("D5");

                foreach (var row in rows)
                    row.PalletNumber = candidate;
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return candidate;
            }
            catch (DbUpdateException ex) when (IsUniqueViolation(ex))
            {
                await tx.RollbackAsync();
                continue;
            }
            catch
            {
                await tx.RollbackAsync();
                throw;
            }
        }

        throw new SakuraConflictException("cartonLabel.pallet.numberCapacityExceeded", "Không thể sinh Pallet Number do tranh chấp đồng thời quá nhiều lần, vui lòng thử lại.");
    }

    // "Chốt" 1 LÔ pallet + build ZPL tem Pallet: lấy carton đang PENDING (PalletNumber còn null)
    // thuộc palletId — tức các carton quét vào SAU lần "Print Pallet Label" gần nhất (không giới
    // hạn đủ 64 thùng — chốt được ở bất kỳ số lượng nào), tính tổng thùng/unit của riêng lô này,
    // LUÔN sinh 1 Pallet Number MỚI (1 Pallet ID/WO có thể trải qua nhiều Pallet Number theo thời
    // gian, mỗi Pallet Number = 1 tem/1 pallet vật lý đã đóng gói xong), gán vào đúng lô carton
    // này, rồi thay token vào template "PalletLabel" (nội dung ZPL thật do người dùng tự cập nhật
    // sau trong SM_Sakura_ZplTemplate).
    // Delivery Address tự tra qua Odoo theo Work Order của pallet này (mọi carton thuộc palletId
    // đều cùng 1 Work Order, xem [[project_pallet_multi_wo_by_design]]) — đọc thẳng field
    // "x_deliveryaddress" trên Work Order, xem ViidooService.SearchAsync.
    public async Task<(string Zpl, string PalletNumber, int QuantityCartons, int QuantityUnits, string Color)> BuildPalletLabelZplAsync(
        string palletId, string poNumber, string inboundReference, string warehouseReference)
    {
        if (string.IsNullOrWhiteSpace(palletId))
            throw new SakuraValidationException("cartonLabel.pallet.palletIdMissing", "Thiếu Pallet ID.");

        var rows = await _context.CartonSnScanLogs
            .Where(x => x.PalletId == palletId && x.PalletNumber == null)
            .ToListAsync();

        if (rows.Count == 0)
            throw new SakuraValidationException("cartonLabel.pallet.noBoxesScanned", $"Pallet ID '{palletId}' chưa có thùng mới nào chờ in (toàn bộ carton đã quét vào đều đã được in vào 1 tem Pallet trước đó).", new { palletId });

        string color = rows[0].Color ?? "";
        var colorMeta = await _serialConfig.GetColorMetaMapAsync();
        if (!colorMeta.TryGetValue(color, out var meta))
            throw new SakuraValidationException("cartonLabel.unknownColor", $"Không nhận diện được màu '{color}'.", new { color });

        int quantityCartons = rows.Count;
        int quantityUnits = rows.Sum(x => x.CountSerial);

        // Delivery Address là trường BẮT BUỘC phải có trước khi in (theo yêu cầu nghiệp vụ — chặn
        // hẳn KHÔNG cho sinh Pallet Number nếu chưa xác định được). Front-end đã tự chặn sớm hơn
        // ngay lúc lookup WO (xem PalletDeliveryAddress/validatePalletInfoFields() ở CartonSN.cshtml)
        // — check lại Ở ĐÂY là chốt chặn thật sự server-side, phòng trường hợp WO đổi Delivery
        // Address trên Odoo giữa lúc lookup và lúc bấm in, hoặc client bị bypass.
        var wo = await _viidoo.SearchAsync(rows[0].WorkOrder);
        string deliveryAddress = wo?.DeliveryAddress ?? "";
        if (string.IsNullOrWhiteSpace(deliveryAddress))
            throw new SakuraValidationException("cartonLabel.pallet.deliveryAddressMissing", $"Không xác định được Delivery Address từ Work Order '{rows[0].WorkOrder}' trên Odoo — không thể in tem Pallet.", new { workOrder = rows[0].WorkOrder });

        string palletNumber = await GenerateAndAssignPalletNumberAsync(rows);

        // Snapshot PO Number/Inbound Reference/Warehouse Reference/Delivery Address vào đúng lô
        // carton vừa "chốt" này (không đụng tới carton của các Pallet Number trước đó — mỗi lô có
        // thể có thông tin khác nhau) — cần dữ liệu này sau này cho ReprintPalletLabelAsync build
        // lại đúng tem cũ. Package_Date lấy CHUNG 1 mốc thời gian cho cả lô — toàn bộ carton của
        // Pallet Number này in ra cùng 1 tem/1 lần bấm in nên phải cùng giờ.
        var packageDate = VietnamNow().AddHours(1);
        foreach (var row in rows)
        {
            row.PoNumber = poNumber?.Trim() ?? "";
            row.InboundReference = inboundReference?.Trim() ?? "";
            row.WarehouseReference = warehouseReference?.Trim() ?? "";
            row.DeliveryAddress = deliveryAddress;
            row.PackageDate = packageDate;
        }
        await _context.SaveChangesAsync();

        string template = await GetZplTemplateAsync("PalletLabel");
        string zpl = template
            .Replace("{skuPvId}", meta.SkuPvId)
            .Replace("{ean}", meta.Ean)
            .Replace("{cartonQty}", quantityCartons.ToString())
            .Replace("{unitQty}", quantityUnits.ToString())
            .Replace("{poNumber}", poNumber ?? "")
            .Replace("{inboundReference}", inboundReference ?? "")
            .Replace("{warehouseReference}", warehouseReference ?? "")
            .Replace("{vendorCode}", "CN50")
            .Replace("{palletNumber}", palletNumber)
            .Replace("{deliveryTo}", FormatZplDeliveryAddressForPallet(deliveryAddress));

        return (zpl, palletNumber, quantityCartons, quantityUnits, color);
    }

    // ── Tem PDF417 đi kèm tem Pallet — mỗi lần in tem Pallet (BuildPalletLabelZplAsync) thì in
    // kèm luôn tem này, gồm serial của ĐÚNG LÔ vừa in (cùng Pallet Number vừa sinh) mã hoá vào các
    // mã PDF417 (theo thiết kế template "Pdf417Label": tối đa 6 mã PDF417/tem — bố trí kiểu "con
    // rắn" trên tem: hàng 1 trái->phải là pdf417_1/2/3, hàng 2 phải->trái NGAY DƯỚI pdf417_3 là
    // pdf417_4/5/6 — vị trí vật lý này do chính template ZPL trong SM_Sakura_ZplTemplate quyết
    // định, code ở đây CHỈ gán serial theo đúng THỨ TỰ SỐ 1..6 vào token {pdf417_N} tương ứng, mỗi
    // mã chứa tối đa 64 serial nối bằng dấu phẩy) — không gộp chung serial của các lô/Pallet Number
    // khác đã in trước đó cho cùng Pallet ID. Nối serial của các carton theo ScanDate tăng dần
    // (carton quét trước xếp trước). Nếu tổng serial > 384 (6x64) thì in thêm tem PDF417 tiếp theo
    // (mỗi phần tử trả về = 1 tem vật lý riêng, gửi in tuần tự) — tem cuối thiếu thì các mã
    // {pdf417_N} còn lại KHÔNG có dữ liệu sẽ bị xoá khỏi ZPL (xem RemoveOrFillPdf417Field), không
    // in ra mã trống.
    // 64 serials × ~16 chars = ~1024 chars → cần ~80 hàng PDF417.
    // Template phải dùng ^B7B,8 (8 dots/hàng): 80×8=640 dots sau rotate, vừa trong ~760 dots/ô.
    // Không dùng ^B7B,16 (16 dots/hàng) vì 80×16=1280 dots → tràn → nhiễu loạn.
    private const int Pdf417SerialsPerCode = 64;
    private const int Pdf417CodesPerLabel = 6;

    public async Task<List<string>> BuildPdf417LabelZplsAsync(string palletId, string palletNumber)
    {
        if (string.IsNullOrWhiteSpace(palletId))
            throw new SakuraValidationException("cartonLabel.pallet.palletIdMissing", "Thiếu Pallet ID.");
        if (string.IsNullOrWhiteSpace(palletNumber))
            throw new SakuraValidationException("cartonLabel.pallet.palletNumberMissing", "Thiếu Pallet Number.");

        var rows = await _context.CartonSnScanLogs
            .AsNoTracking()
            .Where(x => x.PalletId == palletId && x.PalletNumber == palletNumber)
            .OrderBy(x => x.ScanDate)
            .ToListAsync();

        if (rows.Count == 0)
            throw new SakuraValidationException("cartonLabel.pallet.noBoxesScanned", $"Pallet ID '{palletId}' / Pallet Number '{palletNumber}' chưa có thùng nào được quét vào.", new { palletId, palletNumber });

        var allSerials = rows
            .Where(x => !string.IsNullOrWhiteSpace(x.Serial))
            .SelectMany(x => x.Serial.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(s => s.Length > 0)
            .ToList();

        if (allSerials.Count == 0)
            return new List<string>();

        string template = await GetZplTemplateAsync("Pdf417Label");
        int serialsPerLabel = Pdf417SerialsPerCode * Pdf417CodesPerLabel; // 384
        var zpls = new List<string>();

        for (int offset = 0; offset < allSerials.Count; offset += serialsPerLabel)
        {
            var labelSerials = allSerials.Skip(offset).Take(serialsPerLabel).ToList();
            string zpl = template;
            for (int code = 0; code < Pdf417CodesPerLabel; code++)
            {
                var codeSerials = labelSerials.Skip(code * Pdf417SerialsPerCode).Take(Pdf417SerialsPerCode);
                string csv = string.Join(",", codeSerials);
                zpl = RemoveOrFillPdf417Field(zpl, $"{{pdf417_{code + 1}}}", csv);
            }
            zpls.Add(zpl);
        }

        return zpls;
    }

    // Điền serial vào {pdf417_N} nếu có dữ liệu; nếu KHÔNG có dữ liệu (tem cuối không lấp đầy
    // đủ 4 mã) thì XOÁ LUÔN cả field barcode đó (dòng cấu hình ^BY... ngay phía trên + dòng
    // ^FH\^FD{pdf417_N}^FS chứa placeholder) — để không in ra 1 mã PDF417 trống/rác trên tem.
    private static string RemoveOrFillPdf417Field(string zpl, string placeholder, string serialsCsv)
    {
        if (serialsCsv.Length > 0)
            return zpl.Replace(placeholder, serialsCsv);

        var lines = zpl.Split('\n').ToList();
        for (int i = 0; i < lines.Count; i++)
        {
            if (!lines[i].Contains(placeholder)) continue;

            if (i > 0 && lines[i - 1].TrimStart().StartsWith("^BY", StringComparison.Ordinal))
            {
                lines.RemoveAt(i - 1);
                i--;
            }
            lines.RemoveAt(i);
            break;
        }
        return string.Join('\n', lines);
    }

    // Pallet Info theo Work Order (PO Number/Inbound Reference/Warehouse Reference/Delivery Address)
    // giờ do PMC tự nhập qua /sakura/pmc — xem PmcService, không còn quản lý ở SakuraService nữa.

    // Tem Pallet dùng {deliveryTo} + ^FB word-wrap: cắt sau "Centre", sau ")", phần còn lại.
    private const int DeliveryAddressLineBreakPadding = 80;

    private static string JoinZplAddressLines(IEnumerable<string> lines)
    {
        var escaped = lines
            .Select(l => l.Trim())
            .Where(l => l.Length > 0)
            .Select(l => l.Replace("^", "\\5E").Replace("~", "\\7E"));
        return string.Join(new string(' ', DeliveryAddressLineBreakPadding), escaped);
    }

    private static string FormatZplDeliveryAddressForPallet(string address)
    {
        if (string.IsNullOrEmpty(address)) return "";

        int idxCentreEnd = address.IndexOf("Centre", StringComparison.OrdinalIgnoreCase);
        if (idxCentreEnd < 0) return JoinZplAddressLines(new[] { address });
        idxCentreEnd += "Centre".Length;

        int idxParenClose = address.IndexOf(')', idxCentreEnd);
        if (idxParenClose < 0)
            return JoinZplAddressLines(new[] { address[..idxCentreEnd], address[idxCentreEnd..] });

        return JoinZplAddressLines(new[]
        {
            address[..idxCentreEnd],
            address[idxCentreEnd..(idxParenClose + 1)],
            address[(idxParenClose + 1)..]
        });
    }

    // Tem Carton Delivery (template v2): 3 field riêng {deliveryLine1/2/3}.
    // Mapping khai báo trong appsettings.json > CartonDelivery > AddressMappings.
    // Không tìm thấy → fallback: tự tách tại "Centre" và ")" giống FormatZplDeliveryAddressForPallet.
    private static string NormalizeAddressWs(string s) =>
        System.Text.RegularExpressions.Regex.Replace(s.Trim(), @"\s+", " ");

    private static (string line1, string line2, string line3) SplitDeliveryAddressForCartonDelivery(
        string address, IReadOnlyList<CartonDeliveryAddressMapping> mappings)
    {
        if (string.IsNullOrEmpty(address)) return ("", "", "");

        string normalizedAddress = NormalizeAddressWs(address);
        var m = mappings.FirstOrDefault(x =>
            string.Equals(NormalizeAddressWs(x.Address), normalizedAddress, StringComparison.OrdinalIgnoreCase));

        if (m != null) return (m.Line1, m.Line2, m.Line3);

        // Không có mapping → tự tách tại "(" và ")" để tránh cả địa chỉ dài vào 1 dòng.
        int idxParenOpen = normalizedAddress.IndexOf('(');
        if (idxParenOpen >= 0)
        {
            int idxParenClose = normalizedAddress.IndexOf(')', idxParenOpen);
            if (idxParenClose >= 0)
                return (normalizedAddress[..idxParenOpen].TrimEnd(),
                        normalizedAddress[idxParenOpen..(idxParenClose + 1)].Trim(),
                        normalizedAddress[(idxParenClose + 1)..].Trim());
            return (normalizedAddress[..idxParenOpen].TrimEnd(), normalizedAddress[idxParenOpen..].Trim(), "");
        }

        return (normalizedAddress, "", "");
    }

    // Trang History của Carton SN Label — 1 dòng lịch sử = 1 carton đã in (khớp 1-1 với
    // SM_Sakura_CartonLabel_Data, không phải 1 dòng/serial). Filter theo ngày (ScanDate), Work
    // Order/Carton Number/Serial (tìm theo substring, Serial search luôn trong cả chuỗi CSV),
    // và Color (khớp chính xác).
    public async Task<CartonSnHistoryPageDto> GetCartonHistoryAsync(DateTime? dateFrom, DateTime? dateTo, string? workOrder, string? cartonNumber, string? serial, string? color, string? palletId, string? palletNumber, int page, int pageSize, bool? isReprint = null)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var query = _context.CartonSnScanLogs.AsNoTracking().AsQueryable();

        if (dateFrom.HasValue)
            query = query.Where(x => x.ScanDate >= dateFrom.Value.Date);

        if (dateTo.HasValue)
        {
            // dateTo bao gồm hết ngày đó (< ngày hôm sau), không phải chỉ tới 00:00.
            DateTime dateToEnd = dateTo.Value.Date.AddDays(1);
            query = query.Where(x => x.ScanDate < dateToEnd);
        }

        if (!string.IsNullOrWhiteSpace(workOrder))
        {
            string wo = workOrder.Trim();
            query = query.Where(x => x.WorkOrder.Contains(wo));
        }

        if (!string.IsNullOrWhiteSpace(cartonNumber))
        {
            string cn = cartonNumber.Trim();
            query = query.Where(x => x.CartonNumber.Contains(cn));
        }

        if (!string.IsNullOrWhiteSpace(serial))
        {
            string s = serial.Trim();
            query = query.Where(x => x.Serial.Contains(s));
        }

        if (!string.IsNullOrWhiteSpace(color))
        {
            string c = color.Trim();
            query = query.Where(x => x.Color == c);
        }

        if (!string.IsNullOrWhiteSpace(palletId))
        {
            string pid = palletId.Trim();
            query = query.Where(x => x.PalletId != null && x.PalletId.Contains(pid));
        }

        if (!string.IsNullOrWhiteSpace(palletNumber))
        {
            // Cho phép nhập nhiều Pallet Number cách nhau bằng dấu phẩy (VD "P-RM15A-00150,
            // P-RM15A-00151") để lọc/export đúng nhiều lô cùng lúc — khớp OR theo từng giá trị
            // (vẫn dùng Contains như trước cho từng giá trị, không bắt buộc khớp tuyệt đối).
            var terms = palletNumber.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList();
            if (terms.Count > 0)
                query = query.Where(x => x.PalletNumber != null && terms.Any(term => x.PalletNumber.Contains(term)));
        }

        if (isReprint.HasValue)
            query = query.Where(x => x.IsReprint == isReprint.Value);

        int totalCount = await query.CountAsync();

        var rows = await query
            .OrderByDescending(x => x.ScanDate)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return new CartonSnHistoryPageDto
        {
            Items = rows.Select(x => new CartonSnHistoryItemDto
            {
                Id = x.Id,
                CartonNumber = x.CartonNumber,
                WorkOrder = x.WorkOrder,
                Color = x.Color ?? "",
                Condition = x.Condition ?? "",
                CountSerial = x.CountSerial,
                Serial = x.Serial,
                ScanDate = x.ScanDate,
                PalletId = x.PalletId,
                PalletNumber = x.PalletNumber,
                PackageDate = x.PackageDate,
                IsReprint = x.IsReprint,
                LastReprintAt = x.LastReprintAt,
                ReprintCount = x.ReprintCount,
                ReworkWorkOrder = x.ReworkWorkOrder,
                LastRepackedAt = x.LastRepackedAt,
                RepackCount = x.RepackCount
            }).ToList(),
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize
        };
    }

    // ── Reprint (trang /sakura/cartonsn/reprint) ────────────────────────────────────────────
    // Danh sách Pallet đã "chốt"/in tem (nhóm theo PalletNumber, mỗi PalletNumber gán chung cho
    // nhiều carton — xem RecordCartonScanAsync/BuildPalletLabelZplAsync). Group + filter theo
    // IsPalletReprint (aggregate) trong memory — số dòng sau khi lọc theo ngày/WO/PalletId/Number
    // đủ nhỏ để làm vậy an toàn hơn là ép EF dịch GROUP BY + HAVING trên aggregate boolean.
    public async Task<CartonSnPalletReprintPageDto> GetPalletReprintListAsync(
        DateTime? dateFrom, DateTime? dateTo, string? workOrder, string? palletId, string? palletNumber, int page, int pageSize, bool? isPalletReprint = null)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var query = _context.CartonSnScanLogs.AsNoTracking().Where(x => x.PalletNumber != null).AsQueryable();

        if (dateFrom.HasValue)
            query = query.Where(x => x.ScanDate >= dateFrom.Value.Date);

        if (dateTo.HasValue)
        {
            DateTime dateToEnd = dateTo.Value.Date.AddDays(1);
            query = query.Where(x => x.ScanDate < dateToEnd);
        }

        if (!string.IsNullOrWhiteSpace(workOrder))
        {
            string wo = workOrder.Trim();
            query = query.Where(x => x.WorkOrder.Contains(wo));
        }

        if (!string.IsNullOrWhiteSpace(palletId))
        {
            string pid = palletId.Trim();
            query = query.Where(x => x.PalletId != null && x.PalletId.Contains(pid));
        }

        if (!string.IsNullOrWhiteSpace(palletNumber))
        {
            string pn = palletNumber.Trim();
            query = query.Where(x => x.PalletNumber!.Contains(pn));
        }

        var rows = await query.ToListAsync();
        var colorMeta = await _serialConfig.GetColorMetaMapAsync();

        var grouped = rows
            .GroupBy(x => x.PalletNumber)
            .Select(g =>
            {
                string color = g.Select(x => x.Color).FirstOrDefault() ?? "";
                colorMeta.TryGetValue(color, out var meta);
                return new CartonSnPalletReprintItemDto
                {
                    PalletNumber = g.Key!,
                    PalletId = g.Select(x => x.PalletId).FirstOrDefault() ?? "",
                    WorkOrder = g.Select(x => x.WorkOrder).FirstOrDefault() ?? "",
                    Color = color,
                    CartonCount = g.Count(),
                    UnitCount = g.Sum(x => x.CountSerial),
                    IsPalletReprint = g.Any(x => x.IsPalletReprint),
                    LastPalletReprintAt = g.Max(x => x.LastPalletReprintAt),
                    PalletReprintCount = g.Max(x => x.PalletReprintCount),
                    LastScanDate = g.Max(x => x.ScanDate),
                    // Cả 3 field snapshot lúc "chốt" tem — mọi carton cùng Pallet Number được ghi
                    // cùng lúc, cùng giá trị (xem BuildPalletLabelZplAsync), lấy dòng đầu là đủ.
                    PoNumber = g.Select(x => x.PoNumber).FirstOrDefault(v => !string.IsNullOrEmpty(v)) ?? "",
                    InboundReference = g.Select(x => x.InboundReference).FirstOrDefault(v => !string.IsNullOrEmpty(v)) ?? "",
                    WarehouseReference = g.Select(x => x.WarehouseReference).FirstOrDefault(v => !string.IsNullOrEmpty(v)) ?? "",
                    DeliveryAddress = g.Select(x => x.DeliveryAddress).FirstOrDefault(v => !string.IsNullOrEmpty(v)) ?? "",
                    SkuPvId = meta.SkuPvId ?? "",
                    Ean = meta.Ean ?? "",
                    PackageDate = g.Select(x => x.PackageDate).FirstOrDefault(v => v.HasValue)
                };
            });

        if (isPalletReprint.HasValue)
            grouped = grouped.Where(x => x.IsPalletReprint == isPalletReprint.Value);

        var ordered = grouped.OrderByDescending(x => x.LastScanDate).ToList();

        int totalCount = ordered.Count;
        var items = ordered.Skip((page - 1) * pageSize).Take(pageSize).ToList();

        return new CartonSnPalletReprintPageDto
        {
            Items = items,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize
        };
    }

    // In lại ĐÚNG dữ liệu cũ đã lưu (Work Order/Carton Number/Serial/Color/Condition) cho 1 carton
    // đã in trước đó — KHÔNG check "đã in trước đó" (chắc chắn đã in — đó là lý do reprint),
    // KHÔNG tính lại số lượng WO, KHÔNG cho sửa serial. Đánh dấu IsReprint = true để trang Reprint/
    // History biết carton nào đã từng in lại.
    // Trả về ReworkWorkOrder hiện tại của carton (null nếu carton này CHƯA từng Repack) — dùng ở
    // SakuraController.ReprintCartonLabel để quyết định có cần tra lại SKU/PVID/EAN động từ Rework
    // WO (qua Odoo) trước khi gọi ReprintCartonLabelAsync hay không.
    public async Task<string?> GetCartonReworkWorkOrderAsync(int id)
    {
        return await _context.CartonSnScanLogs
            .Where(x => x.Id == id)
            .Select(x => x.ReworkWorkOrder)
            .FirstOrDefaultAsync();
    }

    // overrideSkuPvId/overrideEan: khi carton đã Repack (có ReworkWorkOrder), caller (controller)
    // tra lại đúng SKU/PVID/EAN HIỆN TẠI từ đúng Rework WO đó qua Odoo rồi truyền vào đây — nếu
    // không, Reprint sẽ lấy nhầm SKU/PVID/EAN theo SM_Sakura_ProductVariant (chỉ đúng cho carton
    // CHƯA từng rework, Condition vẫn hiện "Refurb" nhưng SKU/PVID/EAN sẽ sai). Description vẫn
    // luôn giữ theo màu gốc của carton (Odoo không trả mô tả rời để in tem — giống BuildRepackCartonZplAsync).
    public async Task<CartonReprintZplResponse> ReprintCartonLabelAsync(int id, string? overrideSkuPvId = null, string? overrideEan = null)
    {
        var row = await _context.CartonSnScanLogs.FirstOrDefaultAsync(x => x.Id == id);
        if (row == null)
            throw new SakuraValidationException("cartonLabel.reprint.notFound", $"Không tìm thấy Carton Id={id}.", new { id });

        var colorMeta = await _serialConfig.GetColorMetaMapAsync();
        if (!colorMeta.TryGetValue(row.Color ?? "", out var baseMeta))
            throw new SakuraValidationException("cartonLabel.unknownColor", $"Không nhận diện được màu '{row.Color}'.", new { color = row.Color });

        var meta = (overrideSkuPvId != null && overrideEan != null)
            ? (SkuPvId: overrideSkuPvId, baseMeta.Description, Ean: overrideEan)
            : baseMeta;

        var slots = (row.Serial ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => s.ToUpperInvariant())
            .ToList();
        if (slots.Count == 0)
            throw new SakuraValidationException("cartonLabel.reprint.noSerials", $"Carton '{row.CartonNumber}' không có serial để in lại.", new { cartonNumber = row.CartonNumber });

        string zpl = await RenderCartonZplAsync(row.CartonNumber, meta, row.Condition ?? "New", slots, slots);

        // Thị trường HongKong (ProductCode của WO gốc KHÔNG chứa "C54") -> in lại kèm luôn tem Carton
        // Delivery, y hệt lúc in lần đầu (xem SakuraController.CartonSnPrint). Best-effort: lỗi Odoo
        // (mạng, cookie chưa cấu hình, WO không tìm thấy...) ở bước NÀY KHÔNG được chặn reprint tem
        // Carton Label chính — chỉ bỏ qua tem Carton Delivery. KHÔNG nuốt lỗi âm thầm nữa — ghi lại lý
        // do vào CartonDeliveryWarning để trả về client biết chính xác vì sao thiếu (hoặc xác nhận rõ
        // "không phải HongKong" là bình thường, không phải lỗi).
        string? cartonDeliveryZpl = null;
        string? cartonDeliveryWarning = null;
        try
        {
            // allowCancelled: true — carton này là hàng THẬT đã sản xuất/đóng gói xong (đó là lý
            // do có gì để reprint); WO có bị huỷ trên Odoo SAU ĐÓ (VD huỷ hành chính) cũng không
            // được chặn việc tra lại EAN/Delivery Address để in lại tem cho hàng đã tồn tại.
            var wo = await _viidoo.SearchAsync(row.WorkOrder, allowCancelled: true);
            string productCode = wo?.ProductCode ?? "";
            bool isKfMarket = productCode.Contains("C54", StringComparison.OrdinalIgnoreCase);
            if (!isKfMarket)
            {
                string? ean = wo?.ProductId is int productId ? await _viidoo.GetProductEanAsync(productId) : null;

                // Delivery Address ưu tiên snapshot đã lưu trên carton (từ lúc in carton, hoặc lần
                // Pallet "chốt" gần nhất nếu có — xem RecordCartonScanAsync/BuildPalletLabelZplAsync);
                // nếu vẫn trống (carton IN TRƯỚC khi có snapshot lúc-in-carton) thì tra lại từ Odoo
                // theo WO (dùng lại luôn `wo` đã tra ở trên).
                string deliveryAddress = row.DeliveryAddress ?? wo?.DeliveryAddress ?? "";

                // PO Number/Inbound Reference/Warehouse Reference CHỈ có snapshot từ lúc in carton
                // (RecordCartonScanAsync) hoặc lúc Pallet "chốt" (BuildPalletLabelZplAsync) — carton
                // in TRƯỚC 2 mốc đó (VD in trước khi có bản vá snapshot-lúc-in-carton, và pallet
                // của nó cũng chưa từng chốt lần nào) sẽ KHÔNG có nguồn nào để lấy lại — không có
                // form UI nào đang mở lúc reprint để hỏi lại, nên báo rõ thiếu thay vì âm thầm in
                // tem trống ô như trước.
                var missingFields = new List<string>();
                if (string.IsNullOrWhiteSpace(row.PoNumber)) missingFields.Add("PO Number");
                if (string.IsNullOrWhiteSpace(row.InboundReference)) missingFields.Add("Inbound Reference");
                if (string.IsNullOrWhiteSpace(row.WarehouseReference)) missingFields.Add("Warehouse Reference");

                if (string.IsNullOrWhiteSpace(deliveryAddress))
                {
                    cartonDeliveryWarning = $"Không in kèm Carton Delivery: không xác định được Delivery Address từ Work Order '{row.WorkOrder}' trên Odoo.";
                }
                else if (missingFields.Count > 0)
                {
                    cartonDeliveryWarning = $"Không in kèm Carton Delivery: carton '{row.CartonNumber}' chưa có sẵn {string.Join("/", missingFields)} (in trước khi Pallet từng \"chốt\" lần nào) — chốt tem Pallet cho carton này 1 lần rồi reprint lại.";
                }
                else
                {
                    cartonDeliveryZpl = await BuildCartonDeliveryZplAsync(
                        row.Color ?? "", slots.Count, ean ?? "",
                        row.PoNumber ?? "", row.InboundReference ?? "", row.WarehouseReference ?? "", deliveryAddress);
                }
            }
        }
        catch (Exception ex)
        {
            cartonDeliveryWarning = $"Không in kèm Carton Delivery: {ex.Message}";
        }

        row.IsReprint = true;
        // Hiển thị trên History -> lưu giờ Trung Quốc (UTC+8) theo yêu cầu riêng.
        row.LastReprintAt = VietnamNow().AddHours(1);
        row.ReprintCount++;
        await _context.SaveChangesAsync();

        return new CartonReprintZplResponse
        {
            Zpl = zpl,
            CartonNumber = row.CartonNumber,
            CartonDeliveryZpl = cartonDeliveryZpl,
            CartonDeliveryWarning = cartonDeliveryWarning
        };
    }

    // In lại tem Pallet ĐÚNG dữ liệu cũ (PO Number/Inbound/Warehouse/Delivery Address snapshot
    // lúc build tem gần nhất — xem BuildPalletLabelZplAsync) cho 1 Pallet Number đã "chốt"/in tem
    // trước đó. Đánh dấu IsPalletReprint = true + ghi LastPalletReprintAt/PalletReprintCount trên
    // MỌI carton của pallet này.
    public async Task<PalletReprintZplResponse> ReprintPalletLabelAsync(string palletNumber)
    {
        if (string.IsNullOrWhiteSpace(palletNumber))
            throw new SakuraValidationException("cartonLabel.pallet.palletNumberMissing", "Thiếu Pallet Number.");

        string trimmed = palletNumber.Trim();
        var rows = await _context.CartonSnScanLogs.Where(x => x.PalletNumber == trimmed).ToListAsync();
        if (rows.Count == 0)
            throw new SakuraValidationException("cartonLabel.pallet.notFound", $"Không tìm thấy Pallet Number '{trimmed}'.", new { palletNumber = trimmed });

        string color = rows[0].Color ?? "";
        var colorMeta = await _serialConfig.GetColorMetaMapAsync();
        if (!colorMeta.TryGetValue(color, out var meta))
            throw new SakuraValidationException("cartonLabel.unknownColor", $"Không nhận diện được màu '{color}'.", new { color });

        int quantityCartons = rows.Count;
        int quantityUnits = rows.Sum(x => x.CountSerial);

        // Luôn lấy 4 delivery fields trực tiếp từ Viidoo — không dùng snapshot DB.
        string workOrder = rows[0].WorkOrder ?? "";
        var wo = await _viidoo.SearchAsync(workOrder);
        string poNumber = wo?.PoNumber ?? "";
        string inboundReference = wo?.InboundReference ?? "";
        string warehouseReference = wo?.WarehouseReference ?? "";
        string deliveryAddress = wo?.DeliveryAddress ?? "";

        string template = await GetZplTemplateAsync("PalletLabel");
        string zpl = template
            .Replace("{skuPvId}", meta.SkuPvId)
            .Replace("{ean}", meta.Ean)
            .Replace("{cartonQty}", quantityCartons.ToString())
            .Replace("{unitQty}", quantityUnits.ToString())
            .Replace("{poNumber}", poNumber)
            .Replace("{inboundReference}", inboundReference)
            .Replace("{warehouseReference}", warehouseReference)
            .Replace("{vendorCode}", "CN50")
            .Replace("{palletNumber}", trimmed)
            .Replace("{deliveryTo}", FormatZplDeliveryAddressForPallet(deliveryAddress));

        // Hiển thị trên History -> lưu giờ Trung Quốc (UTC+8) theo yêu cầu riêng.
        // Đồng thời cập nhật lại snapshot 4 field vừa lấy từ Viidoo vào DB.
        var reprintAt = VietnamNow().AddHours(1);
        foreach (var row in rows)
        {
            row.IsPalletReprint = true;
            row.LastPalletReprintAt = reprintAt;
            row.PalletReprintCount++;
            row.PoNumber = poNumber;
            row.InboundReference = inboundReference;
            row.WarehouseReference = warehouseReference;
            row.DeliveryAddress = deliveryAddress;
        }
        await _context.SaveChangesAsync();

        // In lại kèm tem PDF417 giống lần in gốc (xem BuildPdf417LabelZplsAsync) — lọc đúng
        // PalletId + Pallet Number này nên vẫn đúng bộ serial của lô đã in, không cần snapshot riêng.
        string? palletId = rows[0].PalletId;
        var pdf417Zpls = string.IsNullOrWhiteSpace(palletId)
            ? new List<string>()
            : await BuildPdf417LabelZplsAsync(palletId, trimmed);

        return new PalletReprintZplResponse { Zpl = zpl, PalletNumber = trimmed, QuantityCartons = quantityCartons, QuantityUnits = quantityUnits, Pdf417Zpls = pdf417Zpls };
    }

    // Ngày sản xuất của lần in đầu tiên cho Work Order này (null nếu chưa in lần nào).
    // Dùng để hiển thị/khóa ô ngày trên form khi lookup lại 1 WO đã in dở.
    public async Task<DateTime?> GetWorkOrderProductionDateAsync(string workOrder)
    {
        return await _context.SnLabelPrints
            .AsNoTracking()
            .Where(x => x.WorkOrder == workOrder)
            .OrderBy(x => x.PrintedAt)
            .Select(x => (DateTime?)x.ProductionDate)
            .FirstOrDefaultAsync();
    }

    // ── Status / summary ──────────────────────────────────────────────────────

    public async Task<SnLabelStatusDto> GetStatusAsync(DateTime date, string variant, string line)
    {
        string color = await ResolveColorAsync(variant);
        DateTime prodDate = date.Date;

        var dayLineRows = await _context.SnLabelPrints
            .AsNoTracking()
            .Where(x => x.ProductionDate == prodDate && x.ProductionLine == line)
            .Select(x => new { x.Variant, x.SerialNumber, x.RunningNumberInt, x.Color })
            .ToListAsync();

        var forVariant = dayLineRows.Where(x => x.Variant == variant).ToList();
        var last = forVariant.OrderByDescending(x => x.RunningNumberInt).FirstOrDefault();
        int nextRunning = (last?.RunningNumberInt ?? -1) + 1;

        string nextSerial = nextRunning > MaxRunningNumberInt
            ? ""
            : BuildSerial(variant, prodDate, line, FormatRunning(nextRunning));

        var variants = await _serialConfig.GetVariantsAsync();
        var summary = variants.Select(v =>
        {
            var rows = dayLineRows.Where(x => x.Variant == v.Variant).ToList();
            var lastForColor = rows.OrderByDescending(x => x.RunningNumberInt).FirstOrDefault();
            return new SnLabelColorSummaryDto
            {
                Variant = v.Variant,
                Color = v.Color,
                Count = rows.Count,
                LastSerial = lastForColor?.SerialNumber
            };
        }).ToList();

        return new SnLabelStatusDto
        {
            Date = prodDate,
            Line = line,
            Variant = variant,
            Color = color,
            LastSerial = last?.SerialNumber,
            NextSerial = nextSerial,
            Count = forVariant.Count,
            RemainingCapacity = Math.Max(0, MaxRunningNumberInt - nextRunning + 1),
            ColorSummary = summary
        };
    }

    // ── History ───────────────────────────────────────────────────────────────

    // Đọc từ SM_SNLabelScanLog — audit trail ĐẦY ĐỦ mọi lần quét EAN+Serial (kể cả các lần
    // FAIL, mỗi lần 1 dòng riêng, không bị ghi đè). SM_SNLabelPrint (chỉ chứa serial đã in
    // THÀNH CÔNG) chỉ được join thêm vào để lấy ReprintCount/LastReprintedAt cho badge Reprint.
    public async Task<SnLabelHistoryPageDto> GetHistoryAsync(DateTime? dateFrom, DateTime? dateTo, string? workOrder, string? serialNumber, string? ean, int page, int pageSize)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var query = _context.SnLabelScanLogs.AsNoTracking().AsQueryable();

        if (dateFrom.HasValue)
        {
            DateTime rangeStart = dateFrom.Value.Date;
            query = query.Where(x => x.Timeline >= rangeStart);
        }

        if (dateTo.HasValue)
        {
            DateTime rangeEnd = dateTo.Value.Date.AddDays(1);
            query = query.Where(x => x.Timeline < rangeEnd);
        }

        if (!string.IsNullOrWhiteSpace(workOrder))
        {
            string wo = workOrder.Trim();
            query = query.Where(x => x.WorkOrder.Contains(wo));
        }

        if (!string.IsNullOrWhiteSpace(serialNumber))
        {
            string sn = serialNumber.Trim();
            query = query.Where(x => x.SerialNumber.Contains(sn));
        }

        if (!string.IsNullOrWhiteSpace(ean))
        {
            string eanFilter = ean.Trim();
            query = query.Where(x => x.Ean != null && x.Ean.Contains(eanFilter));
        }

        int totalCount = await query.CountAsync();

        var logRows = await query
            .OrderByDescending(x => x.Timeline)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        // Reprint chỉ có ý nghĩa với serial đã in thật (nằm trong SM_SNLabelPrint) — join tay
        // trong bộ nhớ (sau khi đã phân trang) cho gọn, thay vì viết LEFT JOIN trong LINQ-to-SQL.
        var serialsInPage = logRows.Select(x => x.SerialNumber).Distinct().ToList();
        var printInfoBySerial = await _context.SnLabelPrints
            .AsNoTracking()
            .Where(x => serialsInPage.Contains(x.SerialNumber))
            .Select(x => new { x.SerialNumber, x.ReprintCount, x.LastReprintedAt, x.ReworkWorkOrder, x.ReworkReprintCount, x.LastReworkReprintAt })
            .ToDictionaryAsync(x => x.SerialNumber);

        var items = logRows.Select(x =>
        {
            printInfoBySerial.TryGetValue(x.SerialNumber, out var printInfo);
            return new SnLabelHistoryItemDto
            {
                Id = x.Id,
                SerialNumber = x.SerialNumber,
                Variant = x.Variant ?? "",
                Color = x.Color ?? "",
                ProductionLine = x.ProductionLine ?? "",
                PrintedAt = x.Timeline,
                WorkOrder = x.WorkOrder,
                ReprintCount = printInfo?.ReprintCount ?? 0,
                LastReprintedAt = printInfo?.LastReprintedAt,
                Ean = x.Ean,
                Status = x.Status,
                FailedStep = x.FailedStep,
                ReworkWorkOrder = printInfo?.ReworkWorkOrder,
                ReworkReprintCount = printInfo?.ReworkReprintCount ?? 0,
                LastReworkReprintAt = printInfo?.LastReworkReprintAt
            };
        }).ToList();

        return new SnLabelHistoryPageDto
        {
            Items = items,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize
        };
    }

    public async Task<List<SnLabelHistoryItemDto>> GetHistoryExportAsync(DateTime? dateFrom, DateTime? dateTo, string? workOrder, string? serialNumber, string? ean)
    {
        const int maxExport = 10_000;

        var query = _context.SnLabelScanLogs.AsNoTracking().AsQueryable();

        if (dateFrom.HasValue)
            query = query.Where(x => x.Timeline >= dateFrom.Value.Date);
        if (dateTo.HasValue)
            query = query.Where(x => x.Timeline < dateTo.Value.Date.AddDays(1));
        if (!string.IsNullOrWhiteSpace(workOrder))
            query = query.Where(x => x.WorkOrder.Contains(workOrder.Trim()));
        if (!string.IsNullOrWhiteSpace(serialNumber))
            query = query.Where(x => x.SerialNumber.Contains(serialNumber.Trim()));
        if (!string.IsNullOrWhiteSpace(ean))
            query = query.Where(x => x.Ean != null && x.Ean.Contains(ean.Trim()));

        var logRows = await query
            .OrderByDescending(x => x.Timeline)
            .Take(maxExport)
            .ToListAsync();

        var serialsInPage = logRows.Select(x => x.SerialNumber).Distinct().ToList();
        var printInfoBySerial = await _context.SnLabelPrints
            .AsNoTracking()
            .Where(x => serialsInPage.Contains(x.SerialNumber))
            .Select(x => new { x.SerialNumber, x.ReprintCount, x.LastReprintedAt, x.ReworkWorkOrder, x.ReworkReprintCount, x.LastReworkReprintAt })
            .ToDictionaryAsync(x => x.SerialNumber);

        return logRows.Select(x =>
        {
            printInfoBySerial.TryGetValue(x.SerialNumber, out var printInfo);
            return new SnLabelHistoryItemDto
            {
                Id = x.Id,
                SerialNumber = x.SerialNumber,
                Variant = x.Variant ?? "",
                Color = x.Color ?? "",
                ProductionLine = x.ProductionLine ?? "",
                PrintedAt = x.Timeline,
                WorkOrder = x.WorkOrder,
                ReprintCount = printInfo?.ReprintCount ?? 0,
                LastReprintedAt = printInfo?.LastReprintedAt,
                Ean = x.Ean,
                Status = x.Status,
                FailedStep = x.FailedStep,
                ReworkWorkOrder = printInfo?.ReworkWorkOrder,
                ReworkReprintCount = printInfo?.ReworkReprintCount ?? 0,
                LastReworkReprintAt = printInfo?.LastReworkReprintAt
            };
        }).ToList();
    }

    // Đọc từ SM_LabelPvidEANLog — audit trail của trạm Rework (mỗi lần thử 1 bước trong Process
    // đều ghi 1 dòng mới, kể cả FAIL — xem SakuraController.ReworkLogAttempt).
    public async Task<ReworkHistoryPageDto> GetReworkHistoryAsync(DateTime? dateFrom, DateTime? dateTo, string? workOrder, string? ean, string? status, int page, int pageSize)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var query = _context.LabelPvidEanLogs.AsNoTracking().AsQueryable();

        if (dateFrom.HasValue)
        {
            DateTime rangeStart = dateFrom.Value.Date;
            query = query.Where(x => x.Timeline >= rangeStart);
        }

        if (dateTo.HasValue)
        {
            DateTime rangeEnd = dateTo.Value.Date.AddDays(1);
            query = query.Where(x => x.Timeline < rangeEnd);
        }

        if (!string.IsNullOrWhiteSpace(workOrder))
        {
            string wo = workOrder.Trim();
            query = query.Where(x => x.WorkOrder.Contains(wo));
        }

        if (!string.IsNullOrWhiteSpace(ean))
        {
            // Tìm khớp cả EanRW (EAN thật của sản phẩm) lẫn EanGiftBox (EAN đã quét) — người
            // dùng có thể không nhớ rõ đang tìm theo mã nào.
            string eanFilter = ean.Trim();
            query = query.Where(x =>
                (x.EanRw != null && x.EanRw.Contains(eanFilter)) ||
                (x.EanGiftBox != null && x.EanGiftBox.Contains(eanFilter)));
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            string statusFilter = status.Trim();
            query = query.Where(x => x.Status == statusFilter);
        }

        int totalCount = await query.CountAsync();

        var items = await query
            .OrderByDescending(x => x.Timeline)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new ReworkHistoryItemDto
            {
                Id = x.Id,
                WorkOrder = x.WorkOrder,
                Pvid = x.Pvid,
                WoColor = x.WoColor,
                EanRw = x.EanRw,
                EanGiftBox = x.EanGiftBox,
                EanColor = x.EanColor,
                Status = x.Status,
                FailedStep = x.FailedStep,
                Timeline = x.Timeline
            })
            .ToListAsync();

        return new ReworkHistoryPageDto
        {
            Items = items,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize
        };
    }

    // Danh sách Work Order khác nhau đã in — nếu có ngày thì chỉ lấy WO của ngày đó
    // (dùng để đổ vào dropdown filter Work Order trên trang History).
    public async Task<List<string>> GetWorkOrdersAsync(DateTime? date)
    {
        var query = _context.SnLabelPrints
            .AsNoTracking()
            .Where(x => x.WorkOrder != null && x.WorkOrder != "");

        if (date.HasValue)
        {
            DateTime prodDate = date.Value.Date;
            query = query.Where(x => x.ProductionDate == prodDate);
        }

        return await query
            .Select(x => x.WorkOrder!)
            .Distinct()
            .OrderBy(x => x)
            .ToListAsync();
    }

    public async Task<List<SnLabelPrint>> GetByBatchAsync(Guid batchId)
    {
        return await _context.SnLabelPrints
            .AsNoTracking()
            .Where(x => x.BatchId == batchId)
            .OrderBy(x => x.RunningNumberInt)
            .ToListAsync();
    }

    // ── Reprint by Serial (Manual mode) — re-emit ZPL for an already-printed serial ──
    // Đánh dấu reprint ngay trên dòng gốc (không tạo dòng mới, không đụng RunningNumber) —
    // để trang History biết serial nào đã bị in lại, in lại mấy lần, lần gần nhất khi nào.
    public async Task<SnLabelPrint?> MarkReprintedAsync(string serialNumber, string? reprintedBy)
    {
        var row = await _context.SnLabelPrints.FirstOrDefaultAsync(x => x.SerialNumber == serialNumber.Trim());
        if (row == null) return null;

        var now = VietnamNow().AddHours(1);
        row.ReprintCount += 1;
        // Hiển thị trên History -> lưu giờ Trung Quốc (UTC+8) theo yêu cầu riêng.
        row.LastReprintedAt = now;
        row.LastReprintedBy = reprintedBy;

        // Serial này đang gắn Rework WO (đã qua bước Rework trước đó) -> lần Manual Reprint này
        // cũng là in lại tem rework, đếm riêng vào ReworkReprintCount (xem comment trên field).
        if (!string.IsNullOrEmpty(row.ReworkWorkOrder))
        {
            row.ReworkReprintCount += 1;
            row.LastReworkReprintAt = now;
        }

        await _context.SaveChangesAsync();
        return row;
    }

    // ── ZPL templates (stored in DB — SM_Sakura_ZplTemplate) ─────────────────

    // Trả về nội dung template đang active cho 1 key (vd "SnLabel").
    // Nếu chưa có trong DB (chưa seed), trả về fallback từ ZplTemplates để không vỡ luồng in.
    public async Task<string> GetZplTemplateAsync(string templateKey)
    {
        var row = await _context.SakuraZplTemplates
            .AsNoTracking()
            .Where(x => x.TemplateKey == templateKey && x.IsActive)
            .OrderByDescending(x => x.UpdatedAt)
            .FirstOrDefaultAsync();

        if (row != null) return row.ZplContent;

        return templateKey switch
        {
            "SnLabel" => ZplTemplates.DefaultSnLabel,
            "CartonLabel" => ZplTemplates.DefaultCartonLabel,
            "CartonDelivery" => ZplTemplates.DefaultCartonDelivery,
            "WHtoPDLabel" => ZplTemplates.DefaultWhToPdLabel,
            "WHtoPDLabelTCS" => ZplTemplates.DefaultWhToPdLabelTsc,
            _ => ""
        };
    }

    // Thêm mới hoặc cập nhật template theo key — dùng để sửa ZPL trực tiếp trong DB
    // (qua API) thay vì phải sửa code.
    public async Task<SakuraZplTemplate> UpsertZplTemplateAsync(string templateKey, string zplContent, string? updatedBy, string? name = null)
    {
        var row = await _context.SakuraZplTemplates
            .FirstOrDefaultAsync(x => x.TemplateKey == templateKey);

        var now = VietnamNow().AddHours(1);
        if (row == null)
        {
            row = new SakuraZplTemplate
            {
                TemplateKey = templateKey,
                Name = name ?? templateKey,
                IsActive = true
            };
            _context.SakuraZplTemplates.Add(row);
        }

        row.ZplContent = zplContent;
        row.UpdatedAt = now;
        row.UpdatedBy = updatedBy;
        if (name != null) row.Name = name;

        await _context.SaveChangesAsync();
        return row;
    }

    public static string BuildConcatenatedZpl(string templateContent, IEnumerable<string> serials) =>
        string.Concat(serials.Select(s => templateContent.Replace("{serialNumber}", s)));

    // Tem "Print Label WH" (~/sakura/whlabel) — 1 tem cho 1 dòng stock.move.line (lot) thuộc
    // picking đang quét. Xem ViidooService.GetPickingMoveLinesAsync — lotNumber/product có thể
    // rỗng nếu Odoo trả false (không có lot / không xác định được sản phẩm).
    public async Task<string> BuildWhToPdLabelZplAsync(string? lotNumber, string pickingName, string? product, decimal qty)
    {
        string template = await GetZplTemplateAsync("WHtoPDLabel");
        return template
            .Replace("{lotNumber}", lotNumber ?? "")
            .Replace("{pickingName}", pickingName)
            .Replace("{product}", product ?? "")
            .Replace("{lotQty}", qty.ToString("0.##"));
    }

    // Bản TSPL (máy TSC, VD TTP-244 Pro) của tem WH — cùng dữ liệu với BuildWhToPdLabelZplAsync
    // nhưng TSPL không có block text tự xuống dòng (khác ^FB của ZPL) nên phải tự wrap {product}
    // thành tối đa 4 dòng trước khi thay vào template (xem WrapProductText).
    public async Task<string> BuildWhToPdLabelTscZplAsync(string? lotNumber, string pickingName, string? product, decimal qty)
    {
        string template = await GetZplTemplateAsync("WHtoPDLabelTCS");
        var lines = WrapProductText(product, maxWidthUnits: 28, maxLines: 4);
        return template
            .Replace("{lotNumber}", lotNumber ?? "")
            .Replace("{pickingName}", pickingName)
            .Replace("{productLine1}", lines[0])
            .Replace("{productLine2}", lines[1])
            .Replace("{productLine3}", lines[2])
            .Replace("{productLine4}", lines[3])
            .Replace("{lotQty}", qty.ToString("0.##"));
    }

    // Wrap {product} theo BỀ RỘNG HIỂN THỊ (không phải số ký tự) — chữ Hán/CJK/Hangul chiếm ~2 lần
    // bề rộng 1 ký tự Latin trên cùng cỡ chữ, đếm gộp theo số ký tự thường sẽ làm dòng chữ Trung
    // tràn lề gấp đôi. 1 unit = bề rộng 1 ký tự Latin ở font "2" x2,y2 (24 dots) trong
    // DefaultWhToPdLabelTsc — đổi cỡ chữ/vị trí template thì phải đổi maxWidthUnits theo.
    // Wrap cứng theo từng ký tự (không giữ nguyên từ) vì mô tả sản phẩm tiếng Trung thường không
    // có khoảng trắng để tách từ (VD "Z19TH25152-双色梭织面料(W=58"..." gần như 1 "từ" duy nhất) —
    // wrap theo từ sẽ không cắt được, tràn hết ra 1 dòng. Nội dung dư dòng thứ maxLines bị bỏ.
    private static string[] WrapProductText(string? text, int maxWidthUnits, int maxLines)
    {
        var lines = new string[maxLines];
        for (int i = 0; i < maxLines; i++) lines[i] = "";
        if (string.IsNullOrWhiteSpace(text)) return lines;

        int lineIdx = 0;
        var current = new System.Text.StringBuilder();
        int currentWidth = 0;
        foreach (char c in text.Trim())
        {
            int charWidth = IsWideChar(c) ? 2 : 1;
            if (currentWidth + charWidth > maxWidthUnits && current.Length > 0)
            {
                lines[lineIdx] = current.ToString();
                lineIdx++;
                if (lineIdx >= maxLines) return lines;
                current.Clear();
                currentWidth = 0;
            }
            current.Append(c);
            currentWidth += charWidth;
        }
        if (current.Length > 0 && lineIdx < maxLines) lines[lineIdx] = current.ToString();
        return lines;
    }

    // Ước lượng ký tự "full-width" (chiếm ~2 lần bề rộng ký tự Latin thường) — CJK Unified
    // Ideographs (chữ Hán), Hiragana/Katakana, Hangul, các dấu câu/ký hiệu full-width (VD "，").
    private static bool IsWideChar(char c) =>
        (c >= 0x1100 && c <= 0x115F) ||
        (c >= 0x2E80 && c <= 0xA4CF) ||
        (c >= 0xAC00 && c <= 0xD7A3) ||
        (c >= 0xF900 && c <= 0xFAFF) ||
        (c >= 0xFF00 && c <= 0xFF60) ||
        (c >= 0xFFE0 && c <= 0xFFE6);

    // Carton SN Label — 1 label chứa nhiều placeholder khác nhau (khác với SnLabel chỉ có
    // {serialNumber}): tra màu → SKU/PV ID + mô tả, rồi thay từng {sn1}..{sn10} theo ĐÚNG VỊ
    // TRÍ ô SN tương ứng trên form. Tọa độ/cỡ chữ/barcode của từng ô đã có sẵn trong template
    // (DB) — code không tự tính toạ độ nữa, chỉ truyền giá trị vào đúng placeholder.
    public async Task<string> BuildCartonLabelZplAsync(string cartonNumber, string color, string condition, IReadOnlyList<string> serialNumbers, string? workOrder = null, string? palletId = null)
    {
        if (string.IsNullOrWhiteSpace(cartonNumber))
            throw new SakuraValidationException("cartonLabel.cartonNumberMissing", "Thiếu Carton Number.");

        string trimmedCartonNumber = cartonNumber.Trim();
        if (await IsCartonNumberAlreadyUsedAsync(trimmedCartonNumber))
            throw new SakuraConflictException("cartonLabel.cartonNumberAlreadyUsed", $"Carton Number '{trimmedCartonNumber}' đã được sử dụng trước đó.", new { cartonNumber = trimmedCartonNumber });

        var colorMeta = await _serialConfig.GetColorMetaMapAsync();
        if (color == null || !colorMeta.TryGetValue(color, out var meta))
            throw new SakuraValidationException("cartonLabel.unknownColor", $"Không nhận diện được màu '{color}'.", new { color });

        if (condition != "New" && condition != "Refurb")
            throw new SakuraValidationException("cartonLabel.invalidCondition", $"Condition '{condition}' không hợp lệ (chỉ New hoặc Refurb).", new { condition });

        // 1 Pallet ID chỉ được chứa carton của ĐÚNG 1 Work Order — chặn NGAY TỪ LÚC IN (trước khi
        // build ZPL/gửi máy in), không đợi tới lúc lưu kết quả in mới phát hiện (RecordCartonScanAsync)
        // để tránh in ra tem carton rồi mới báo lỗi không gộp được vào pallet.
        if (!string.IsNullOrWhiteSpace(palletId))
        {
            string trimmedPalletId = palletId.Trim();
            string? existingWorkOrder = await _context.CartonSnScanLogs
                .Where(x => x.PalletId == trimmedPalletId)
                .Select(x => x.WorkOrder)
                .FirstOrDefaultAsync();
            if (existingWorkOrder != null && !string.Equals(existingWorkOrder, workOrder ?? "", StringComparison.OrdinalIgnoreCase))
                throw new SakuraConflictException("cartonLabel.pallet.workOrderMismatch", $"Pallet ID '{trimmedPalletId}' đang thuộc Work Order '{existingWorkOrder}', khác với Work Order '{workOrder}' hiện tại. Đổi Pallet ID hoặc Work Order trước khi in.", new { cartonNumber = trimmedCartonNumber, cartonWorkOrder = workOrder, palletWorkOrder = existingWorkOrder });
        }

        // QUAN TRỌNG: giữ nguyên vị trí — slots[i] LUÔN ứng với ô SN(i+1) trên form, kể cả khi
        // ô đó đang bỏ trống (chuỗi rỗng). KHÔNG được lọc bỏ ô trống rồi dồn mảng lại, nếu
        // không serial ở ô sau sẽ bị dồn lên nhầm vị trí {snN} (vd ô SN3 bị in nhầm vào {sn2}
        // nếu SN2 đang trống mà mảng bị lọc/dồn trước khi tới đây).
        var slots = (serialNumbers ?? Array.Empty<string>())
            .Select(s => (s ?? "").Trim().ToUpperInvariant())
            .ToList();

        if (slots.Count > ZplTemplates.CartonSnPlaceholderCount)
            throw new SakuraValidationException("cartonLabel.invalidQuantity", $"Số lượng serial phải từ 1 đến {ZplTemplates.CartonSnPlaceholderCount}.", new { max = ZplTemplates.CartonSnPlaceholderCount });

        var nonEmptySerials = slots.Where(s => s.Length > 0).ToList();
        if (nonEmptySerials.Count == 0)
            throw new SakuraValidationException("cartonLabel.invalidQuantity", $"Số lượng serial phải từ 1 đến {ZplTemplates.CartonSnPlaceholderCount}.", new { max = ZplTemplates.CartonSnPlaceholderCount });

        if (nonEmptySerials.Distinct(StringComparer.OrdinalIgnoreCase).Count() != nonEmptySerials.Count)
            throw new SakuraValidationException("cartonLabel.duplicateSerial", "Danh sách serial có giá trị trùng lặp.");

        // Re-check định dạng + đã quét/in trước đó chưa NGAY TẠI ĐÂY (không tin riêng client đã
        // check qua verify-serial lúc quét từng ô) — áp dụng cho cả Preview lẫn Print thật vì cả
        // 2 đều đi qua đúng hàm build này.
        foreach (string s in nonEmptySerials)
        {
            if (!TryParseSerialParts(s, out _, out _, out _, out _))
                throw new SakuraValidationException("cartonLabel.invalidSerialFormat", $"Serial '{s}' không đúng định dạng.", new { serial = s });

            string? serialColor = await TryResolveColorFromSerialAsync(s);
            if (serialColor == null || !string.Equals(serialColor, color, StringComparison.OrdinalIgnoreCase))
                throw new SakuraValidationException("cartonLabel.colorMismatch", $"Serial '{s}' là màu {serialColor ?? "?"}, không khớp màu {color} của carton.", new { serial = s, actual = serialColor ?? "", expected = color });
        }

        // Serial giờ lưu dạng CSV nhiều serial/carton trong 1 dòng nên không thể query 1 phát
        // bằng Contains(nonEmptySerials) như trước — check từng serial một qua LIKE (xem
        // IsCartonSerialAlreadyUsedAsync). Danh sách tối đa 10 serial/carton nên chấp nhận được.
        var alreadyUsed = new List<string>();
        foreach (string s in nonEmptySerials)
        {
            if (await IsCartonSerialAlreadyUsedAsync(s))
                alreadyUsed.Add(s);
        }
        if (alreadyUsed.Count > 0)
        {
            // Dùng chung param "serial" (không phải "serials") với ValidateCartonSerialAsync để
            // front-end chỉ cần 1 bản dịch "error.cartonLabel.serialAlreadyUsed" duy nhất cho cả
            // 2 nơi ném lỗi này (verify-serial từng ô lẫn re-check lúc build ZPL).
            string joined = string.Join(", ", alreadyUsed);
            throw new SakuraConflictException("cartonLabel.serialAlreadyUsed", $"Serial đã được quét/in trước đó: {joined}.", new { serial = joined });
        }

        return await RenderCartonZplAsync(trimmedCartonNumber, meta, condition, slots, nonEmptySerials);
    }

    // Tem "Carton Delivery" — CHỈ in thêm cho thị trường HongKong (ProductCode KHÔNG chứa "C54", xem
    // CartonSN.cshtml isCartonNumberAutoMode), ngay sau tem Carton Label chính, cùng dữ liệu
    // Serial vừa quét (quantity) và Color (SKU/PV ID + Description) của carton đó — SKU/PV ID +
    // Description + Quantity LẤY GIỐNG tem Carton Label (qua CartonColorMeta theo Color, không
    // phải theo ProductCode thật của WO). EAN LẤY THEO ProductCode thật của WO (khác EAN cố định
    // theo màu dùng ở tem Pallet — do caller truyền vào, xem SakuraController.CartonSnPrint).
    // PO Number/Inbound Reference/Warehouse Reference/Delivery Address dùng CHUNG với tem Pallet
    // của cùng Work Order (do caller truyền vào — form Pallet Info trên UI đã validate không rỗng
    // trước khi cho quét Carton Number, xem validatePalletInfoFields()).
    public async Task<string> BuildCartonDeliveryZplAsync(
        string color, int quantity, string ean, string poNumber, string inboundReference, string warehouseReference, string deliveryAddress)
    {
        var colorMeta = await _serialConfig.GetColorMetaMapAsync();
        if (!colorMeta.TryGetValue(color, out var meta))
            throw new SakuraValidationException("cartonLabel.unknownColor", $"Không nhận diện được màu '{color}'.", new { color });

        string template = await GetZplTemplateAsync("CartonDelivery");
        var (dl1, dl2, dl3) = SplitDeliveryAddressForCartonDelivery(deliveryAddress ?? "", _deliveryAddressMappings);
        return template
            .Replace("{skuPvId}", meta.SkuPvId)
            .Replace("{description}", meta.Description)
            .Replace("{quantity}", quantity.ToString())
            .Replace("{ean}", ean ?? "")
            .Replace("{poNumber}", poNumber ?? "")
            .Replace("{inboundReference}", inboundReference ?? "")
            .Replace("{warehouseReference}", warehouseReference ?? "")
            .Replace("{deliveryLine1}", dl1.Replace("^", "\\5E").Replace("~", "\\7E"))
            .Replace("{deliveryLine2}", dl2.Replace("^", "\\5E").Replace("~", "\\7E"))
            .Replace("{deliveryLine3}", dl3.Replace("^", "\\5E").Replace("~", "\\7E"));
    }

    // Ghi 1 dòng audit "ai bấm Confirm & Continue trên modal Pallet Info thiếu trường, lúc nào,
    // thiếu đúng những trường nào" — xem palletInfoConfirmOverlay/openPalletInfoConfirm() ở
    // CartonSN.cshtml. Hành động này mở khoá cho phép in tem dù thiếu PO Number/Inbound
    // Reference/Warehouse Reference/Delivery Address nên cần audit riêng, không gộp chung với
    // SM_Sakura_UserActivityLog (bảng đó chỉ log lượt VÀO trang, không phải hành động xác nhận).
    public async Task LogPalletInfoConfirmAsync(string workOrder, IReadOnlyList<string> missingFields, string? confirmedBy)
    {
        if (string.IsNullOrWhiteSpace(workOrder))
            throw new SakuraValidationException("cartonLabel.pallet.workOrderMissing", "Thiếu Work Order.");

        _context.PalletInfoConfirmLogs.Add(new PalletInfoConfirmLog
        {
            WorkOrder = workOrder.Trim(),
            MissingFields = string.Join(", ", missingFields ?? Array.Empty<string>()),
            ConfirmedBy = confirmedBy ?? "",
            ConfirmedAt = ChinaNow()
        });
        await _context.SaveChangesAsync();
    }

    // Phần render ZPL thuần (đọc template + thay placeholder) — tách riêng khỏi phần validate/
    // check DB ở BuildCartonLabelZplAsync cho dễ đọc.
    private async Task<string> RenderCartonZplAsync(string cartonNumber, (string SkuPvId, string Description, string Ean) meta, string condition, List<string> slots, List<string> nonEmptySerials)
    {
        string template = await GetZplTemplateAsync("CartonLabel");

        string zpl = template
            .Replace("{cartonNumber}", cartonNumber)
            .Replace("{skuPvId}", meta.SkuPvId)
            .Replace("{description}", meta.Description)
            .Replace("{quantity}", nonEmptySerials.Count.ToString())
            .Replace("{condition}", condition)
            .Replace("{pdf417Data}", string.Join(",", nonEmptySerials));

        // CHỈ thay {snN} cho ô CÓ serial — ô trống (carton lẻ hộp, index > N) để nguyên
        // placeholder "{snN}", KHÔNG thay bằng chuỗi rỗng. Text field rỗng ("^FD^FS") thì không
        // in ra gì, nhưng barcode Code128 ("^BC") với dữ liệu rỗng vẫn khiến máy in vẽ ra 1 vạch
        // vô nghĩa/lởm chởm (start+stop+checksum không nội dung) — nên phải xóa HẲN CẢ 2 dòng
        // (text lẫn barcode) của ô trống ở bước sau, không chỉ riêng dòng barcode.
        for (int i = 0; i < ZplTemplates.CartonSnPlaceholderCount; i++)
        {
            if (i < slots.Count && slots[i].Length > 0)
            {
                string sn = slots[i];
                zpl = zpl.Replace($"{{sn{i + 1}}}", sn);
            }
        }

        // Xóa mọi dòng còn chứa "{sn" — đây chính xác là các dòng của ô KHÔNG có serial (chưa bị
        // thay ở trên vì không khớp điều kiện), gồm cả dòng text lẫn dòng barcode. Xóa theo cách
        // này chắc chắn không sót placeholder nào và không đụng tới bất kỳ field nào khác.
        var lines = zpl.Replace("\r\n", "\n").Split('\n');
        zpl = string.Join("\n", lines.Where(line => !line.Contains("{sn")));

        return zpl;
    }

    // ── Rework — Unpack / Repack (/sakura/rework) ────────────────────────────
    // Quy trình: (1) Unpack — gỡ k serial ra khỏi 1 carton đã in để đi rework; (2) Rework — SN
    // Label được reprint dưới 1 Rework WO (xem SakuraController.ReworkReprintSnLabel); (3) Repack —
    // quét lại ĐỦ N serial gốc (không đổi Carton Number/số lượng), in lại tem Carton với
    // Condition=Refurb + SKU/PVID/EAN theo Rework WO. Toàn bộ lịch sử insert-only ở
    // SM_CartonUnpack_Log — 1 dòng theo dõi trọn vòng đời 1 lần rework của 1 serial
    // (UNPACKED -> REWORKED -> REPACKED), không ghi đè khi chuyển bước.

    // Bước 1 (đọc): load carton đang có N serial hiện tại — dùng cho cả màn Unpack lẫn để biết
    // WorkOrder/Color gốc của carton.
    public async Task<CartonForUnpackDto> GetCartonForUnpackAsync(string cartonNumber)
    {
        if (string.IsNullOrWhiteSpace(cartonNumber))
            throw new SakuraValidationException("unpackCarton.cartonNumberMissing", "Thiếu Carton Number.");

        string trimmed = cartonNumber.Trim();
        var row = await _context.CartonSnScanLogs.AsNoTracking().FirstOrDefaultAsync(x => x.CartonNumber == trimmed);
        if (row == null)
            throw new SakuraValidationException("unpackCarton.cartonNotFound", $"Không tìm thấy Carton Number '{trimmed}'.", new { cartonNumber = trimmed });

        var openStatuses = new[] { "UNPACKED", "REWORKED" };
        var pendingSerials = await _context.CartonUnpackLogs
            .AsNoTracking()
            .Where(x => x.CartonNumber == trimmed && openStatuses.Contains(x.Status))
            .Select(x => x.SerialNumber)
            .ToListAsync();

        return new CartonForUnpackDto
        {
            CartonNumber = row.CartonNumber,
            WorkOrder = row.WorkOrder,
            Color = row.Color,
            Serials = SplitCartonSerials(row.Serial),
            PendingSerials = pendingSerials
        };
    }

    // Bước 1 (ghi): gỡ serialsToUnpack ra khỏi carton — mỗi serial hợp lệ insert 1 dòng MỚI
    // Status=UNPACKED vào SM_CartonUnpack_Log. KHÔNG sửa gì trên CartonSnScanLog ở bước này —
    // carton vẫn "nguyên" N serial trong DB, chỉ Unpack Log biết k serial nào đang tạm rời đi
    // rework (đúng thiết kế đã chốt: quay lại ĐÚNG carton cũ ở bước Repack).
    public async Task<List<CartonUnpackLog>> UnpackCartonSerialsAsync(string cartonNumber, IReadOnlyList<string> serialsToUnpack)
    {
        if (string.IsNullOrWhiteSpace(cartonNumber))
            throw new SakuraValidationException("unpackCarton.cartonNumberMissing", "Thiếu Carton Number.");

        string trimmedCarton = cartonNumber.Trim();
        var row = await _context.CartonSnScanLogs.FirstOrDefaultAsync(x => x.CartonNumber == trimmedCarton);
        if (row == null)
            throw new SakuraValidationException("unpackCarton.cartonNotFound", $"Không tìm thấy Carton Number '{trimmedCarton}'.", new { cartonNumber = trimmedCarton });

        var serialsInCarton = SplitCartonSerials(row.Serial);
        var requested = (serialsToUnpack ?? Array.Empty<string>())
            .Select(s => (s ?? "").Trim())
            .Where(s => s.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (requested.Count == 0)
            throw new SakuraValidationException("unpackCarton.noSerialsSelected", "Chưa chọn serial nào để gỡ.");

        foreach (string s in requested)
        {
            if (!serialsInCarton.Any(x => string.Equals(x, s, StringComparison.OrdinalIgnoreCase)))
                throw new SakuraValidationException("unpackCarton.serialNotInCarton", $"Serial '{s}' không thuộc Carton '{trimmedCarton}'.", new { serial = s, cartonNumber = trimmedCarton });
        }

        // Chưa có dòng UNPACKED/REWORKED nào đang mở (chưa REPACKED) cho đúng cặp Carton+Serial —
        // tránh gỡ trùng 1 serial 2 lần cùng lúc.
        var openStatuses = new[] { "UNPACKED", "REWORKED" };
        var alreadyOpen = await _context.CartonUnpackLogs
            .Where(x => x.CartonNumber == trimmedCarton && requested.Contains(x.SerialNumber) && openStatuses.Contains(x.Status))
            .Select(x => x.SerialNumber)
            .ToListAsync();
        if (alreadyOpen.Count > 0)
            throw new SakuraConflictException("unpackCarton.alreadyUnpacked", $"Serial đã đang được gỡ ra rework: {string.Join(", ", alreadyOpen)}.", new { serial = string.Join(", ", alreadyOpen) });

        var now = VietnamNow().AddHours(1);
        var newLogs = requested.Select(s => new CartonUnpackLog
        {
            CartonNumber = trimmedCarton,
            SerialNumber = s,
            WorkOrder = row.WorkOrder,
            Status = "UNPACKED",
            UnpackedAt = now
        }).ToList();

        _context.CartonUnpackLogs.AddRange(newLogs);
        await _context.SaveChangesAsync();
        return newLogs;
    }

    // Bước 2: dòng UNPACKED mới nhất của 1 serial — dùng ở trạm SN Label (Rework mode) để biết
    // serial này có đang hợp lệ để reprint dưới Rework WO không (null = chưa qua Unpack, hoặc
    // đã Rework/Repack rồi).
    public async Task<CartonUnpackLog?> FindPendingUnpackLogAsync(string serialNumber)
    {
        if (string.IsNullOrWhiteSpace(serialNumber)) return null;
        string trimmed = serialNumber.Trim();
        return await _context.CartonUnpackLogs
            .Where(x => x.SerialNumber == trimmed && x.Status == "UNPACKED")
            .OrderByDescending(x => x.UnpackedAt)
            .FirstOrDefaultAsync();
    }

    // Bước 2: chuyển dòng Unpack Log UNPACKED -> REWORKED sau khi SN Label đã reprint xong dưới
    // reworkWorkOrder. reworkType = "x_drop_rework_type" của Rework WO trên Odoo (có thể null).
    public async Task<CartonUnpackLog> MarkSerialReworkedAsync(int unpackLogId, string reworkWorkOrder, string? reworkType = null)
    {
        var row = await _context.CartonUnpackLogs.FindAsync(unpackLogId);
        if (row == null || row.Status != "UNPACKED")
            throw new SakuraValidationException("unpackCarton.unpackLogNotFound", $"Không tìm thấy dòng Unpack đang chờ rework (Id={unpackLogId}).");

        row.Status = "REWORKED";
        row.ReworkWorkOrder = reworkWorkOrder.Trim();
        row.ReworkType = reworkType;
        row.ReworkedAt = VietnamNow().AddHours(1);
        await _context.SaveChangesAsync();
        return row;
    }

    // Bước 3 (đọc): N serial bắt buộc phải quét lại (= CSV hiện tại của carton, không đổi) +
    // danh sách đang REWORKED chưa REPACKED (để FE highlight khi quét).
    public async Task<RepackStatusDto> GetRepackStatusAsync(string cartonNumber)
    {
        if (string.IsNullOrWhiteSpace(cartonNumber))
            throw new SakuraValidationException("unpackCarton.cartonNumberMissing", "Thiếu Carton Number.");

        string trimmed = cartonNumber.Trim();
        var row = await _context.CartonSnScanLogs.AsNoTracking().FirstOrDefaultAsync(x => x.CartonNumber == trimmed);
        if (row == null)
            throw new SakuraValidationException("unpackCarton.cartonNotFound", $"Không tìm thấy Carton Number '{trimmed}'.", new { cartonNumber = trimmed });

        var pending = await _context.CartonUnpackLogs
            .AsNoTracking()
            .Where(x => x.CartonNumber == trimmed && x.Status == "REWORKED")
            .Select(x => x.SerialNumber)
            .ToListAsync();

        return new RepackStatusDto
        {
            CartonNumber = row.CartonNumber,
            WorkOrder = row.WorkOrder,
            Color = row.Color,
            RequiredSerials = SplitCartonSerials(row.Serial),
            PendingReworkedSerials = pending
        };
    }

    // Bước 3: 1 serial quét vào có thuộc đúng N serial bắt buộc của carton không (verify từng ô
    // lúc quét, giống pattern verify-serial của CartonSN).
    public async Task<bool> VerifyRepackSerialAsync(string cartonNumber, string serial)
    {
        if (string.IsNullOrWhiteSpace(cartonNumber) || string.IsNullOrWhiteSpace(serial)) return false;
        var dto = await GetCartonForUnpackAsync(cartonNumber);
        return dto.Serials.Any(x => string.Equals(x, serial.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    // ── Customer Unpack Check (/sakura/unpackcheck) ──────────────────────────
    // 2 tab, đọc CHUNG dữ liệu carton⇄serial ở SM_Sakura_CartonLabel_Data (giống Rework's
    // GetCartonForUnpackAsync ở trên) nhưng KHÔNG đụng gì tới SM_CartonUnpack_Log — feature này
    // độc lập với vòng đời Unpack/Rework/Repack. Toàn bộ lịch sử ghi vào SM_CustomerUnpackCheck_Log
    // (insert-only, xem UnpackCheckLog.cs) qua LogUnpackCheckAsync.

    public async Task<UnpackCheckCartonDto> GetCartonForUnpackCheckAsync(string cartonNumber)
    {
        if (string.IsNullOrWhiteSpace(cartonNumber))
            throw new SakuraValidationException("unpackCheck.cartonNumberMissing", "Thiếu Carton Number.");

        string trimmed = cartonNumber.Trim();
        var row = await _context.CartonSnScanLogs.AsNoTracking().FirstOrDefaultAsync(x => x.CartonNumber == trimmed);
        if (row == null)
            throw new SakuraValidationException("unpackCheck.cartonNotFound", $"Không tìm thấy Carton Number '{trimmed}'.", new { cartonNumber = trimmed });

        return new UnpackCheckCartonDto
        {
            CartonNumber = row.CartonNumber,
            WorkOrder = row.WorkOrder,
            Color = row.Color,
            Serials = SplitCartonSerials(row.Serial)
        };
    }

    // Serial vừa quét có thuộc ĐÚNG carton vừa quét không (so khớp TOKEN đầy đủ, không phải
    // substring — giống pattern IsCartonSerialAlreadyUsedAsync). Ném lỗi "cartonNotFound" nếu
    // Carton Number không tồn tại — caller phân biệt lỗi này (400/404) với "matched=false" (vẫn
    // 200, chỉ là không khớp) để FE hiện đúng thông báo.
    public async Task<bool> VerifyUnpackCheckSerialAsync(string cartonNumber, string serialNumber)
    {
        var dto = await GetCartonForUnpackCheckAsync(cartonNumber);
        string sn = (serialNumber ?? "").Trim();
        return dto.Serials.Any(x => string.Equals(x, sn, StringComparison.OrdinalIgnoreCase));
    }

    // Id của dòng CartonSnScanLog theo Carton Number — dùng để gọi lại ReprintCartonLabelAsync(id,
    // ...) (API reprint tem Carton đã có sẵn ở /sakura/cartonsn/reprint) từ tab "Check Cartonbox &
    // SN Giftbox" (chỉ có Carton Number trong tay, chưa biết Id).
    public async Task<int> GetCartonIdByCartonNumberAsync(string cartonNumber)
    {
        string trimmed = (cartonNumber ?? "").Trim();
        int? id = await _context.CartonSnScanLogs
            .Where(x => x.CartonNumber == trimmed)
            .Select(x => (int?)x.Id)
            .FirstOrDefaultAsync();
        if (id == null)
            throw new SakuraValidationException("unpackCheck.cartonNotFound", $"Không tìm thấy Carton Number '{trimmed}'.", new { cartonNumber = trimmed });
        return id.Value;
    }

    // Ghi 1 dòng audit trail MỚI (không sửa đè) — gọi ở MỌI điểm kết thúc 1 lần thử: check
    // fail/pass, và (riêng) kết quả in sau khi trình duyệt đã gửi ZPL tới bridge cục bộ xong
    // (server không biết máy in vật lý có in thành công hay không).
    public async Task LogUnpackCheckAsync(string tab, string cartonNumber, string? serialNumber, string checkResult, string? failReason, bool didPrint, string? printResult, string? performedBy)
    {
        var entry = new UnpackCheckLog
        {
            Tab = tab,
            CartonNumber = (cartonNumber ?? "").Trim(),
            SerialNumber = string.IsNullOrWhiteSpace(serialNumber) ? null : serialNumber.Trim(),
            CheckResult = checkResult,
            FailReason = failReason,
            DidPrint = didPrint,
            PrintResult = printResult,
            PerformedBy = performedBy,
            // Log/audit trail thuần tuý -> lưu giờ Trung Quốc (UTC+8) giống pattern
            // SM_SNLabelScanLog/SM_CartonUnpack_Log ở trên (VietnamNow().AddHours(1)).
            Timeline = VietnamNow().AddHours(1)
        };
        _context.UnpackCheckLogs.Add(entry);
        await _context.SaveChangesAsync();
    }

    public async Task<UnpackCheckHistoryPageDto> GetUnpackCheckHistoryAsync(DateTime? dateFrom, DateTime? dateTo, string? tab, string? cartonNumber, string? serialNumber, int page, int pageSize)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var query = _context.UnpackCheckLogs.AsNoTracking().AsQueryable();
        if (dateFrom.HasValue) query = query.Where(x => x.Timeline >= dateFrom.Value.Date);
        if (dateTo.HasValue) query = query.Where(x => x.Timeline < dateTo.Value.Date.AddDays(1));
        if (!string.IsNullOrWhiteSpace(tab)) query = query.Where(x => x.Tab == tab.Trim());
        if (!string.IsNullOrWhiteSpace(cartonNumber)) query = query.Where(x => x.CartonNumber.Contains(cartonNumber.Trim()));
        if (!string.IsNullOrWhiteSpace(serialNumber)) query = query.Where(x => x.SerialNumber != null && x.SerialNumber.Contains(serialNumber.Trim()));

        int totalCount = await query.CountAsync();
        var rows = await query.OrderByDescending(x => x.Timeline).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();

        return new UnpackCheckHistoryPageDto
        {
            Items = rows.Select(x => new UnpackCheckHistoryItemDto
            {
                Id = x.Id,
                Tab = x.Tab,
                CartonNumber = x.CartonNumber,
                SerialNumber = x.SerialNumber,
                NewSerialNumber = x.NewSerialNumber,
                CheckResult = x.CheckResult,
                FailReason = x.FailReason,
                DidPrint = x.DidPrint,
                PrintResult = x.PrintResult,
                PerformedBy = x.PerformedBy,
                PalletNumber = x.PalletNumber,
                Timeline = x.Timeline
            }).ToList(),
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize
        };
    }

    public async Task<List<UnpackCheckHistoryItemDto>> GetUnpackCheckHistoryExportAsync(DateTime? dateFrom, DateTime? dateTo, string? tab, string? cartonNumber, string? serialNumber)
    {
        const int maxExport = 10_000;
        var query = _context.UnpackCheckLogs.AsNoTracking().AsQueryable();
        if (dateFrom.HasValue) query = query.Where(x => x.Timeline >= dateFrom.Value.Date);
        if (dateTo.HasValue) query = query.Where(x => x.Timeline < dateTo.Value.Date.AddDays(1));
        if (!string.IsNullOrWhiteSpace(tab)) query = query.Where(x => x.Tab == tab.Trim());
        if (!string.IsNullOrWhiteSpace(cartonNumber)) query = query.Where(x => x.CartonNumber.Contains(cartonNumber.Trim()));
        if (!string.IsNullOrWhiteSpace(serialNumber)) query = query.Where(x => x.SerialNumber != null && x.SerialNumber.Contains(serialNumber.Trim()));

        var rows = await query.OrderByDescending(x => x.Timeline).Take(maxExport).ToListAsync();
        return rows.Select(x => new UnpackCheckHistoryItemDto
        {
            Id = x.Id,
            Tab = x.Tab,
            CartonNumber = x.CartonNumber,
            SerialNumber = x.SerialNumber,
            NewSerialNumber = x.NewSerialNumber,
            CheckResult = x.CheckResult,
            FailReason = x.FailReason,
            DidPrint = x.DidPrint,
            PrintResult = x.PrintResult,
            PerformedBy = x.PerformedBy,
            PalletNumber = x.PalletNumber,
            Timeline = x.Timeline
        }).ToList();
    }

    // Returns true if newly inserted, false if already existed (deduplication by pallet+carton pair).
    public async Task<bool> LogPalletUnboxAsync(string palletNumber, string cartonNumber, string? performedBy)
    {
        string pn = palletNumber.Trim();
        string cn = cartonNumber.Trim();

        var cartonRow = await _context.CartonSnScanLogs.AsNoTracking()
            .FirstOrDefaultAsync(x => x.CartonNumber == cn);
        if (cartonRow == null)
            throw new SakuraValidationException("unpackCheck.cartonNotFound", $"Không tìm thấy Carton Number '{cn}'.", new { cartonNumber = cn });
        if (!string.Equals(cartonRow.PalletNumber, pn, StringComparison.OrdinalIgnoreCase))
            throw new SakuraValidationException("unpackCheck.cartonNotInPallet",
                $"Carton '{cn}' không thuộc Pallet '{pn}'.",
                new { cartonNumber = cn, palletNumber = pn });

        bool exists = await _context.UnpackCheckLogs.AnyAsync(x =>
            x.Tab == "PalletUnbox" && x.PalletNumber == pn && x.CartonNumber == cn);
        if (exists) return false;
        _context.UnpackCheckLogs.Add(new UnpackCheckLog
        {
            Tab = "PalletUnbox",
            PalletNumber = pn,
            CartonNumber = cn,
            SerialNumber = null,
            CheckResult = "RECORDED",
            FailReason = null,
            DidPrint = false,
            PrintResult = null,
            PerformedBy = performedBy,
            Timeline = VietnamNow().AddHours(1)
        });
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<PalletUnboxSessionDto> RemovePalletUnboxAsync(string palletNumber, string cartonNumber)
    {
        string pn = palletNumber.Trim();
        string cn = cartonNumber.Trim();
        var rows = _context.UnpackCheckLogs
            .Where(x => x.Tab == "PalletUnbox" && x.PalletNumber == pn && x.CartonNumber == cn);
        _context.UnpackCheckLogs.RemoveRange(rows);
        await _context.SaveChangesAsync();
        return await GetPalletUnboxSessionAsync(pn);
    }

    public async Task<PalletUnboxSessionDto> GetPalletUnboxSessionAsync(string palletNumber)
    {
        string pn = (palletNumber ?? "").Trim();
        var records = await _context.UnpackCheckLogs.AsNoTracking()
            .Where(x => x.Tab == "PalletUnbox" && x.PalletNumber == pn)
            .OrderBy(x => x.Timeline).ToListAsync();

        var cartonNumbers = records.Select(r => r.CartonNumber).Distinct().ToList();

        var checkedMap = await _context.UnpackCheckLogs.AsNoTracking()
            .Where(x => (x.Tab == "Reprint" || x.Tab == "CartonCheck")
                        && x.CheckResult == "PASS"
                        && cartonNumbers.Contains(x.CartonNumber))
            .GroupBy(x => x.CartonNumber)
            .Select(g => new { CartonNumber = g.Key, Tab = g.OrderBy(x => x.Timeline).First().Tab })
            .ToListAsync();
        var checkedDict = checkedMap.ToDictionary(x => x.CartonNumber, x => x.Tab);

        var infoMap = await _context.CartonSnScanLogs.AsNoTracking()
            .Where(x => cartonNumbers.Contains(x.CartonNumber))
            .Select(x => new { x.CartonNumber, x.WorkOrder, x.Color })
            .ToListAsync();
        var infoDict = infoMap.ToDictionary(x => x.CartonNumber, x => x);

        var cartons = records
            .GroupBy(r => r.CartonNumber)
            .Select(g =>
            {
                var first = g.OrderBy(x => x.Timeline).First();
                infoDict.TryGetValue(g.Key, out var info);
                checkedDict.TryGetValue(g.Key, out var checkedTab);
                return new PalletUnboxCartonDto
                {
                    CartonNumber = g.Key,
                    WorkOrder = info?.WorkOrder ?? "",
                    Color = info?.Color,
                    RecordedAt = first.Timeline,
                    IsChecked = checkedTab != null,
                    CheckedTab = checkedTab
                };
            })
            .OrderBy(x => x.RecordedAt)
            .ToList();

        return new PalletUnboxSessionDto { PalletNumber = pn, Cartons = cartons };
    }

    // Hướng B: carton phải đã được quét vào PalletUnbox (Step 1) trước khi dùng Step 2/3.
    public async Task ValidateCartonInPalletUnboxAsync(string cartonNumber)
    {
        string cn = (cartonNumber ?? "").Trim();
        bool exists = await _context.UnpackCheckLogs.AnyAsync(x => x.Tab == "PalletUnbox" && x.CartonNumber == cn);
        if (!exists)
            throw new SakuraValidationException("unpackCheck.cartonNotInPalletUnbox",
                $"Carton '{cn}' chưa được quét ở bước Unbox Pallet (Step 1).",
                new { cartonNumber = cn });
    }

    // Hoán đổi SN cũ → SN mới trên CartonSnScanLogs, ghi log Replace, trả về ZPL tem SnLabel mới.
    public async Task<string> ReplaceGiftboxAsync(string cartonNumber, string oldSerial, string newSerial, string? performedBy)
    {
        string cn = (cartonNumber ?? "").Trim();
        string oldSn = (oldSerial ?? "").Trim();
        string newSn = (newSerial ?? "").Trim();

        var cartonRow = await _context.CartonSnScanLogs.FirstOrDefaultAsync(x => x.CartonNumber == cn);
        if (cartonRow == null)
            throw new SakuraValidationException("unpackCheck.cartonNotFound", $"Không tìm thấy Carton Number '{cn}'.", new { cartonNumber = cn });

        var serials = SplitCartonSerials(cartonRow.Serial);
        if (!serials.Any(s => string.Equals(s, oldSn, StringComparison.OrdinalIgnoreCase)))
            throw new SakuraValidationException("unpackCheck.oldSerialNotInCarton",
                $"Serial '{oldSn}' không thuộc Carton '{cn}'.", new { serial = oldSn, cartonNumber = cn });

        // Kiểm tra SN mới chưa tồn tại trong bất kỳ carton nào khác.
        bool newSnUsed = await _context.CartonSnScanLogs.AnyAsync(x =>
            x.CartonNumber != cn &&
            (x.Serial == newSn || x.Serial.StartsWith(newSn + ",") || x.Serial.Contains("," + newSn + ",") || x.Serial.EndsWith("," + newSn)));
        if (newSnUsed)
            throw new SakuraValidationException("unpackCheck.newSerialAlreadyUsed",
                $"Serial mới '{newSn}' đã được dùng trong carton khác.", new { newSerial = newSn });

        // Hoán đổi SN trong chuỗi CSV.
        var updated = serials.Select(s => string.Equals(s, oldSn, StringComparison.OrdinalIgnoreCase) ? newSn : s).ToList();
        cartonRow.Serial = string.Join(",", updated);

        _context.UnpackCheckLogs.Add(new UnpackCheckLog
        {
            Tab = "Replace",
            CartonNumber = cn,
            SerialNumber = oldSn,
            NewSerialNumber = newSn,
            CheckResult = "REPLACED",
            PerformedBy = performedBy,
            Timeline = VietnamNow().AddHours(1)
        });

        await _context.SaveChangesAsync();

        string template = await GetZplTemplateAsync("SnLabel");
        return BuildConcatenatedZpl(template, new[] { newSn });
    }

    // Đếm số Replace log cho tất cả carton trong pallet (để hiện badge/warning ở Step 1).
    public async Task<int> GetPalletReplacementCountAsync(string palletNumber)
    {
        string pn = (palletNumber ?? "").Trim();
        if (string.IsNullOrEmpty(pn)) return 0;

        var cartonNumbers = await _context.UnpackCheckLogs
            .Where(x => x.Tab == "PalletUnbox" && x.PalletNumber == pn)
            .Select(x => x.CartonNumber)
            .Distinct()
            .ToListAsync();

        if (!cartonNumbers.Any()) return 0;

        return await _context.UnpackCheckLogs.CountAsync(x =>
            x.Tab == "Replace" && cartonNumbers.Contains(x.CartonNumber));
    }

    // Bước 3 (ghi): validate tập scannedSerials khớp CHÍNH XÁC N serial bắt buộc (thiếu/thừa đều
    // chặn — quét thiếu sẽ ảnh hưởng sai số lượng carton/pallet). Trả về row carton để caller
    // build ZPL.
    private async Task<CartonSnScanLog> ValidateRepackScanAsync(string cartonNumber, IReadOnlyList<string> scannedSerials)
    {
        if (string.IsNullOrWhiteSpace(cartonNumber))
            throw new SakuraValidationException("unpackCarton.cartonNumberMissing", "Thiếu Carton Number.");

        string trimmed = cartonNumber.Trim();
        var row = await _context.CartonSnScanLogs.FirstOrDefaultAsync(x => x.CartonNumber == trimmed);
        if (row == null)
            throw new SakuraValidationException("unpackCarton.cartonNotFound", $"Không tìm thấy Carton Number '{trimmed}'.", new { cartonNumber = trimmed });

        var required = SplitCartonSerials(row.Serial);
        var scanned = (scannedSerials ?? Array.Empty<string>())
            .Select(s => (s ?? "").Trim())
            .Where(s => s.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var missing = required.Where(r => !scanned.Any(s => string.Equals(s, r, StringComparison.OrdinalIgnoreCase))).ToList();
        var unknown = scanned.Where(s => !required.Any(r => string.Equals(r, s, StringComparison.OrdinalIgnoreCase))).ToList();
        if (missing.Count > 0 || unknown.Count > 0)
            throw new SakuraValidationException("unpackCarton.incompleteScan", $"Chưa quét đủ {required.Count} serial của Carton '{trimmed}' (thiếu {missing.Count}, không thuộc carton {unknown.Count}).", new { cartonNumber = trimmed, required = required.Count, missing = missing.Count, unknown = unknown.Count });

        // Chặn Repack nếu carton này còn serial nào đang UNPACKED (đã gỡ ra nhưng CHƯA qua bước
        // Rework ở trạm SN Label) — nếu không chặn, người vận hành có thể quét lại đúng con hàng
        // CHƯA rework (số serial vật lý không đổi) và Repack vẫn "thành công", khiến carton bị gắn
        // Refurb/Rework WO dù có sản phẩm chưa thực sự sửa/rework.
        var stillUnpacked = await _context.CartonUnpackLogs
            .AsNoTracking()
            .Where(x => x.CartonNumber == trimmed && x.Status == "UNPACKED")
            .Select(x => x.SerialNumber)
            .ToListAsync();
        if (stillUnpacked.Count > 0)
            throw new SakuraConflictException("unpackCarton.pendingRework", $"Carton '{trimmed}' còn {stillUnpacked.Count} serial chưa Rework xong: {string.Join(", ", stillUnpacked)}. Phải Rework xong hết mới được Repack.", new { cartonNumber = trimmed, serials = string.Join(", ", stillUnpacked) });

        return row;
    }

    // Bước 3: build ZPL tem Carton dưới Condition=Refurb — SkuPvId/Ean lấy động từ Rework WO
    // (caller tra qua ViidooService, giống ReworkWorkOrderLookup), Description tái dùng từ
    // SerialConfigService.GetColorMetaMapAsync() theo đúng màu gốc của carton (Odoo không trả mô
    // tả rời để in tem, nên giữ nguyên chữ mô tả cũ — chỉ SKU/PVID + EAN đổi theo Rework WO).
    //
    // Thị trường HongKong (ProductCode của WO GỐC — row.WorkOrder, KHÔNG phải Rework WO — KHÔNG chứa
    // "C54") -> Repack phải in kèm thêm 1 tem "Carton Delivery" giống hệt lúc in Carton lần đầu (xem
    // SakuraController.CartonSnPrint) và lúc Reprint (xem ReprintCartonLabelAsync) — carton này dù
    // đã Repack vẫn đi cùng 1 lô hàng/khách hàng gốc nên thị trường không đổi theo Rework WO.
    // SKU/PVID/Description/EAN của tem Carton Delivery đều tra theo WO GỐC (giống hệt
    // ReprintCartonLabelAsync) — KHÔNG dùng skuPvId/ean theo Rework WO của tem Carton chính, vì
    // Carton Delivery đại diện thông tin giao hàng/hải quan của ĐÚNG lô hàng gốc, không đổi theo
    // sản phẩm được rework bên trong. Best-effort: lỗi Odoo ở bước NÀY KHÔNG được chặn in tem
    // Carton chính — chỉ bỏ qua tem Carton Delivery, luôn kèm lý do rõ ràng vào
    // CartonDeliveryWarning (kể cả lý do bình thường "không phải HongKong"), không âm thầm bỏ qua.
    public async Task<RepackCartonZplResult> BuildRepackCartonZplAsync(string cartonNumber, IReadOnlyList<string> scannedSerials, string skuPvId, string? ean)
    {
        var row = await ValidateRepackScanAsync(cartonNumber, scannedSerials);

        var colorMeta = await _serialConfig.GetColorMetaMapAsync();
        string description = colorMeta.TryGetValue(row.Color ?? "", out var baseMeta)
            ? baseMeta.Description
            : "";

        var slots = SplitCartonSerials(row.Serial);
        var meta = (SkuPvId: skuPvId, Description: description, Ean: ean ?? "");
        string zpl = await RenderCartonZplAsync(row.CartonNumber, meta, "Refurb", slots, slots);

        string? cartonDeliveryZpl = null;
        string? cartonDeliveryWarning = null;
        try
        {
            // allowCancelled: true — cùng lý do như ReprintCartonLabelAsync: carton này là hàng
            // THẬT đã đóng gói xong, WO gốc có bị huỷ trên Odoo SAU ĐÓ cũng không được chặn tra lại
            // Delivery Address/market để in tem cho hàng đã tồn tại.
            var wo = await _viidoo.SearchAsync(row.WorkOrder, allowCancelled: true);
            string productCode = wo?.ProductCode ?? "";
            bool isKfMarket = productCode.Contains("C54", StringComparison.OrdinalIgnoreCase);
            if (!isKfMarket)
            {
                // EAN của tem Carton Delivery LUÔN tra theo WO GỐC (giống hệt ReprintCartonLabelAsync)
                // — KHÔNG dùng tham số `ean` của method này (lấy theo Rework WO, chỉ dành cho tem
                // Carton chính). Tem Carton Delivery đại diện cho thông tin giao hàng/hải quan của
                // ĐÚNG lô hàng gốc, không đổi theo sản phẩm được rework bên trong.
                string? originalEan = wo?.ProductId is int productId ? await _viidoo.GetProductEanAsync(productId) : null;

                string deliveryAddress = row.DeliveryAddress ?? wo?.DeliveryAddress ?? "";

                var missingFields = new List<string>();
                if (string.IsNullOrWhiteSpace(row.PoNumber)) missingFields.Add("PO Number");
                if (string.IsNullOrWhiteSpace(row.InboundReference)) missingFields.Add("Inbound Reference");
                if (string.IsNullOrWhiteSpace(row.WarehouseReference)) missingFields.Add("Warehouse Reference");

                if (string.IsNullOrWhiteSpace(deliveryAddress))
                {
                    cartonDeliveryWarning = $"Không in kèm Carton Delivery: không xác định được Delivery Address từ Work Order '{row.WorkOrder}' trên Odoo.";
                }
                else if (missingFields.Count > 0)
                {
                    cartonDeliveryWarning = $"Không in kèm Carton Delivery: carton '{row.CartonNumber}' chưa có sẵn {string.Join("/", missingFields)} (in trước khi Pallet từng \"chốt\" lần nào) — chốt tem Pallet cho carton này 1 lần rồi thử lại.";
                }
                else
                {
                    cartonDeliveryZpl = await BuildCartonDeliveryZplAsync(
                        row.Color ?? "", slots.Count, originalEan ?? "",
                        row.PoNumber ?? "", row.InboundReference ?? "", row.WarehouseReference ?? "", deliveryAddress);
                }
            }
        }
        catch (Exception ex)
        {
            cartonDeliveryWarning = $"Không in kèm Carton Delivery: {ex.Message}";
        }

        return new RepackCartonZplResult { Zpl = zpl, CartonDeliveryZpl = cartonDeliveryZpl, CartonDeliveryWarning = cartonDeliveryWarning };
    }

    // Bước 3: gọi SAU KHI ZPL đã gửi tới máy in thành công (đúng pattern report-print-result của
    // CartonSN, không gọi lúc mới preview) — chốt Condition=Refurb + ReworkWorkOrder trên carton,
    // chuyển toàn bộ dòng REWORKED của carton này trong Unpack Log sang REPACKED.
    public async Task RecordRepackResultAsync(string cartonNumber, string reworkWorkOrder)
    {
        if (string.IsNullOrWhiteSpace(cartonNumber))
            throw new SakuraValidationException("unpackCarton.cartonNumberMissing", "Thiếu Carton Number.");

        string trimmedCarton = cartonNumber.Trim();
        string trimmedWo = (reworkWorkOrder ?? "").Trim();

        var row = await _context.CartonSnScanLogs.FirstOrDefaultAsync(x => x.CartonNumber == trimmedCarton);
        if (row == null)
            throw new SakuraValidationException("unpackCarton.cartonNotFound", $"Không tìm thấy Carton Number '{trimmedCarton}'.", new { cartonNumber = trimmedCarton });

        var now = VietnamNow().AddHours(1);
        row.Condition = "Refurb";
        row.ReworkWorkOrder = trimmedWo;
        row.LastRepackedAt = now;
        row.RepackCount++;

        var reworkedLogs = await _context.CartonUnpackLogs
            .Where(x => x.CartonNumber == trimmedCarton && x.Status == "REWORKED")
            .ToListAsync();
        foreach (var log in reworkedLogs)
        {
            log.Status = "REPACKED";
            log.RepackedAt = now;
        }

        await _context.SaveChangesAsync();
    }

    // Bước 2: reprint tem SN Label y nguyên nội dung dưới 1 Rework WO — như MarkReprintedAsync
    // (Manual mode) nhưng gắn thêm ReworkWorkOrder trên đúng dòng SnLabelPrint. WorkOrder gốc của
    // serial giữ nguyên không đổi, phục vụ tra cứu/báo cáo cả 2 chiều sau này.
    public async Task<SnLabelPrint?> MarkReworkedReprintAsync(string serialNumber, string reworkWorkOrder, string? reprintedBy)
    {
        var row = await _context.SnLabelPrints.FirstOrDefaultAsync(x => x.SerialNumber == serialNumber.Trim());
        if (row == null) return null;

        var now = VietnamNow().AddHours(1);
        row.ReprintCount += 1;
        row.LastReprintedAt = now;
        row.LastReprintedBy = reprintedBy;
        row.ReworkWorkOrder = reworkWorkOrder.Trim();
        row.ReworkReprintCount += 1;
        row.LastReworkReprintAt = now;
        await _context.SaveChangesAsync();
        return row;
    }

    // Lịch sử Unpack/Rework/Repack (/sakura/rework/history) — đọc từ SM_CartonUnpack_Log, thay
    // cho GetReworkHistoryAsync cũ (bảng SM_LabelPvidEANLog vẫn còn nguyên, chỉ không còn được
    // trang History mới đọc tới).
    public async Task<CartonUnpackHistoryPageDto> GetUnpackHistoryAsync(DateTime? dateFrom, DateTime? dateTo, string? cartonNumber, string? serialNumber, string? reworkWorkOrder, string? status, int page, int pageSize)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var query = _context.CartonUnpackLogs.AsNoTracking().AsQueryable();

        if (dateFrom.HasValue)
        {
            DateTime rangeStart = dateFrom.Value.Date;
            query = query.Where(x => x.UnpackedAt >= rangeStart);
        }

        if (dateTo.HasValue)
        {
            DateTime rangeEnd = dateTo.Value.Date.AddDays(1);
            query = query.Where(x => x.UnpackedAt < rangeEnd);
        }

        if (!string.IsNullOrWhiteSpace(cartonNumber))
        {
            string filter = cartonNumber.Trim();
            query = query.Where(x => x.CartonNumber.Contains(filter));
        }

        if (!string.IsNullOrWhiteSpace(serialNumber))
        {
            string filter = serialNumber.Trim();
            query = query.Where(x => x.SerialNumber.Contains(filter));
        }

        if (!string.IsNullOrWhiteSpace(reworkWorkOrder))
        {
            string filter = reworkWorkOrder.Trim();
            query = query.Where(x => x.ReworkWorkOrder != null && x.ReworkWorkOrder.Contains(filter));
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            string filter = status.Trim();
            query = query.Where(x => x.Status == filter);
        }

        int totalCount = await query.CountAsync();

        var items = await query
            .OrderByDescending(x => x.UnpackedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new CartonUnpackHistoryItemDto
            {
                Id = x.Id,
                CartonNumber = x.CartonNumber,
                SerialNumber = x.SerialNumber,
                WorkOrder = x.WorkOrder,
                ReworkWorkOrder = x.ReworkWorkOrder,
                Status = x.Status,
                UnpackedAt = x.UnpackedAt,
                ReworkedAt = x.ReworkedAt,
                RepackedAt = x.RepackedAt,
                ReworkType = x.ReworkType
            })
            .ToListAsync();

        return new CartonUnpackHistoryPageDto
        {
            Items = items,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize
        };
    }

    // Parse CSV serial của 1 dòng CartonSnScanLog.Serial — dùng chung cho toàn bộ region Unpack/Repack.
    private static List<string> SplitCartonSerials(string? csv) =>
        (csv ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                   .Select(s => s.ToUpperInvariant()).ToList();

    // ── Direct TCP send (raw port 9100) ──────────────────────────────────────

    // connectTimeoutMs/maxAttempts có default để KHÔNG đổi hành vi các nơi gọi cũ (SnLabel
    // DirectTcp) — chỉ khác là giờ fail nhanh (5s) + tự retry thay vì treo ~21s theo timeout
    // mặc định của OS rồi fail hẳn 1 lần (xem log timeout dài ở ExternalPrintController).
    public async Task SendZplAsync(string host, int port, string zpl, int connectTimeoutMs = 5000, int maxAttempts = 3)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(zpl);
        Exception? lastError = null;

        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            using var client = new TcpClient();
            using var cts = new CancellationTokenSource(connectTimeoutMs);
            try
            {
                await client.ConnectAsync(host, port, cts.Token);
                using var stream = client.GetStream();
                await stream.WriteAsync(bytes, 0, bytes.Length);
                return;
            }
            catch (Exception ex)
            {
                string reason = ex is OperationCanceledException
                    ? $"Connect timeout sau {connectTimeoutMs}ms"
                    : ex is SocketException se
                        ? $"{ex.Message} (SocketErrorCode: {se.SocketErrorCode})"
                        : ex.Message;
                lastError = new Exception($"Lần thử {attempt}/{maxAttempts} tới {host}:{port} thất bại — {reason}", ex);

                if (attempt < maxAttempts)
                    await Task.Delay(500);
            }
        }

        throw lastError!;
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    // Public vì các controller/service khác (vd BackPanelController khi ghi log)
    // cũng cần giờ Việt Nam nhất quán với giờ in nhãn SN.
    public static DateTime VietnamNow()
    {
        var tzId = System.Runtime.InteropServices.RuntimeInformation
            .IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows)
            ? "SE Asia Standard Time" : "Asia/Bangkok";
        return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow,
            TimeZoneInfo.FindSystemTimeZoneById(tzId));
    }

    // Giờ Trung Quốc — dùng cho chữ số năm (Y) trong Carton Number tự sinh của thị trường
    // HongKong (xem GenerateAutoCartonNumberAsync). Trung Quốc chỉ 1 múi giờ UTC+8, không có giờ
    // mùa hè, nên cộng thẳng 8 tiếng thay vì tra TimeZoneInfo như VietnamNow() (khỏi phụ thuộc
    // timezone database của OS).
    public static DateTime ChinaNow() => DateTime.UtcNow.AddHours(8);
}
