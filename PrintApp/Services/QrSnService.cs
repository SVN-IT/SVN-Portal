using System.Data;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PrintApp.Data;
using PrintApp.Models;

namespace PrintApp.Services;

public class QrSnService
{
    private readonly AppDbContext _context;
    private readonly ViidooService _viidoo;
    private readonly SerialConfigService _serialConfig;

    public const string Model = "RM15A";
    public const int ManualMaxQuantity = 500;
    public const int WorkOrderMaxQuantity = 5000;

    private const string Base34Alphabet = "0123456789ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const int Base34 = 34;
    public const int MaxRunningNumberInt = Base34 * Base34 * Base34 - 1; // "ZZZ" = 39303

    public QrSnService(AppDbContext context, ViidooService viidoo, SerialConfigService serialConfig)
    {
        _context = context;
        _viidoo = viidoo;
        _serialConfig = serialConfig;
    }

    // ── Base34 helpers ────────────────────────────────────────────────────────

    public static string Base34Encode(int value)
    {
        if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
        if (value == 0) return "0";
        var sb = new StringBuilder();
        while (value > 0) { sb.Insert(0, Base34Alphabet[value % Base34]); value /= Base34; }
        return sb.ToString();
    }

    public static int Base34Decode(string s)
    {
        if (string.IsNullOrEmpty(s)) throw new ArgumentException("Empty base34 string.", nameof(s));
        int result = 0;
        foreach (char raw in s)
        {
            char c = char.ToUpperInvariant(raw);
            int idx = Base34Alphabet.IndexOf(c);
            if (idx < 0) throw new ArgumentException($"Invalid base34 char: '{raw}'.", nameof(s));
            result = result * Base34 + idx;
        }
        return result;
    }

    private static string FormatRunning(int v) => Base34Encode(v).PadLeft(3, '0');

    public static string BuildSerial(string variant, DateTime date, string line, string runningNumber)
    {
        char yearChar = (char)('0' + (date.Year % 10));
        string day = date.DayOfYear.ToString("D3");
        return $"{Model}{variant}{yearChar}{day}{line}{runningNumber}";
    }

    private static DateTime VietnamNow()
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(
            OperatingSystem.IsWindows() ? "Singapore Standard Time" : "Asia/Singapore");
        return TimeZoneInfo.ConvertTime(DateTime.UtcNow, tz);
    }

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2601 || sqlEx.Number == 2627);

    // ── Work Order helpers ────────────────────────────────────────────────────

    public async Task<int> GetWorkOrderPrintedCountAsync(string workOrder, string type = "sn", bool excludeLegacy = false)
    {
        var q = _context.QrSnPrintLogs.AsNoTracking()
            .Where(x => x.WorkOrder == workOrder && x.Type == type && x.PrintStatus == "printed");
        if (excludeLegacy) q = q.Where(x => x.Source != "Legacy");
        return await q.CountAsync();
    }

    public async Task<DateTime?> GetWorkOrderProductionDateAsync(string workOrder) =>
        await _context.QrSnPrintLogs.AsNoTracking()
            .Where(x => x.WorkOrder == workOrder && x.Type == "sn")
            .OrderBy(x => x.PrintedAt)
            .Select(x => (DateTime?)x.ProductionDate)
            .FirstOrDefaultAsync();

    public async Task<(string color, string variant, int totalQty,
        int backPrintedQty, int backRemainingQty,
        int middlePrintedQty, int middleRemainingQty,
        DateTime? lockedDate, int? productId, string? productCode)>
        WorkOrderLookupAsync(string wo)
    {
        var result = await _viidoo.SearchAsync(wo);
        if (result == null)
            throw new SakuraValidationException("workOrder.notFoundOdoo",
                $"Không tìm thấy Work Order '{wo}' trên Odoo.", new { wo });

        if (string.IsNullOrWhiteSpace(result.Color))
            throw new SakuraValidationException("workOrder.colorUnknown",
                $"Không xác định được màu cho Work Order '{wo}'.", new { wo });

        if (result.Quantity is not decimal qty || qty < 1)
            throw new SakuraValidationException("workOrder.invalidQuantity",
                $"Work Order '{wo}' không có số lượng hợp lệ.", new { wo });

        var variantMap = await _serialConfig.GetVariantColorMapAsync();
        string? variant = variantMap
            .FirstOrDefault(kv => string.Equals(kv.Value, result.Color, StringComparison.OrdinalIgnoreCase))
            .Key;
        if (variant == null)
            throw new SakuraValidationException("workOrder.unresolvedColor",
                $"Không nhận diện được màu '{result.Color}' trả về từ Odoo.", new { color = result.Color });

        int totalQty = (int)qty;
        int backPrinted   = await GetWorkOrderPrintedCountAsync(wo, "sn");
        int middlePrinted = await GetWorkOrderPrintedCountAsync(wo, "snmiddle");
        int backRemaining   = Math.Max(0, totalQty - backPrinted);
        int middleRemaining = Math.Max(0, totalQty - middlePrinted);

        if (backRemaining <= 0 && middleRemaining <= 0)
            throw new SakuraValidationException("workOrder.exhausted",
                $"Work Order '{wo}' đã in đủ cả Back lẫn Middle ({backPrinted}/{totalQty}).",
                new { wo, printed = backPrinted, total = totalQty });

        DateTime? lockedDate = backPrinted > 0 ? await GetWorkOrderProductionDateAsync(wo) : null;

        return (result.Color, variant, totalQty,
            backPrinted, backRemaining,
            middlePrinted, middleRemaining,
            lockedDate, result.ProductId, result.ProductCode);
    }

    // ── Next serial preview ───────────────────────────────────────────────────

    public async Task<string> GetNextSerialPreviewAsync(DateTime _, string variant, string line, string labelMode = "full")
    {
        DateTime today = VietnamNow().Date;
        string typeFilter = labelMode == "middle" ? "snmiddle" : "sn";
        int? maxRunning = await _context.QrSnPrintLogs.AsNoTracking()
            .Where(x => x.Variant == variant && x.ProductionLine == line && x.Type == typeFilter)
            .Select(x => (int?)x.RunningNumberInt)
            .MaxAsync();
        int next = (maxRunning ?? -1) + 1;
        if (next > MaxRunningNumberInt) return "(Full)";
        return BuildSerial(variant, today, line, FormatRunning(next));
    }

    // ── Serial generation ─────────────────────────────────────────────────────

    // rowType: "sn" (Back only) | "snmiddle" (Middle only — dùng lại serial từ Back đã in) | "both"
    public async Task<List<QrSnPrintLog>> GenerateNextSerialsAsync(
        DateTime date, string variant, string line, int quantity,
        string? printedBy, string? workOrder, string source,
        int? workOrderTotalQuantity, string rowType = "sn")
    {
        int maxQty = string.IsNullOrWhiteSpace(workOrder) ? ManualMaxQuantity : WorkOrderMaxQuantity;
        if (quantity < 1 || quantity > maxQty)
            throw new SakuraValidationException("print.invalidQuantity",
                $"Số lượng phải từ 1 đến {maxQty}.", new { max = maxQty });

        if (rowType == "snmiddle")
        {
            if (!await _serialConfig.IsValidProductionLineAsync(line))
                throw new SakuraValidationException("print.invalidLine", "Line không hợp lệ (chỉ 0 hoặc 1).");
            var vm = await _serialConfig.GetVariantColorMapAsync();
            if (!vm.TryGetValue(variant, out string? c))
                throw new SakuraValidationException("common.invalidVariant",
                    $"Variant không hợp lệ: {variant}", new { variant });

            // WO Middle: kiểm tra không vượt quá remaining của WO
            if (!string.IsNullOrWhiteSpace(workOrder) && workOrderTotalQuantity is int woTotalMiddle)
            {
                int alreadyMiddle = await _context.QrSnPrintLogs
                    .CountAsync(x => x.WorkOrder == workOrder && x.Type == "snmiddle"
                                     && x.PrintStatus == "printed");
                int middleRemaining = woTotalMiddle - alreadyMiddle;
                if (quantity > middleRemaining)
                    throw new SakuraConflictException("print.workOrderQuantityExceeded",
                        $"Work Order '{workOrder}' chỉ còn {Math.Max(0, middleRemaining)} Middle SN trên tổng {woTotalMiddle}.",
                        new { wo = workOrder, remaining = Math.Max(0, middleRemaining), total = woTotalMiddle, printed = alreadyMiddle });
            }

            return await GenerateMiddleManualAsync(variant, line, c, quantity, printedBy, source, workOrder);
        }

        if (!await _serialConfig.IsValidProductionLineAsync(line))
            throw new SakuraValidationException("print.invalidLine", "Line không hợp lệ (chỉ 0 hoặc 1).");

        var variantMap = await _serialConfig.GetVariantColorMapAsync();
        if (!variantMap.TryGetValue(variant, out string? color))
            throw new SakuraValidationException("common.invalidVariant",
                $"Variant không hợp lệ: {variant}", new { variant });

        DateTime prodDate = VietnamNow().Date;

        const int maxRetries = 5;
        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                if (!string.IsNullOrWhiteSpace(workOrder) && workOrderTotalQuantity is int totalQty)
                {
                    // Dọn row 'pending' "sn" (và "snmiddle" nếu both) của WO này.
                    var typesToClean = rowType == "both"
                        ? new[] { "sn", "snmiddle" }
                        : new[] { "sn" };
                    var stale = await _context.QrSnPrintLogs
                        .Where(x => x.WorkOrder == workOrder && x.PrintStatus == "pending"
                                    && typesToClean.Contains(x.Type))
                        .ToListAsync();
                    if (stale.Count > 0) _context.QrSnPrintLogs.RemoveRange(stale);

                    int alreadyPrinted = await _context.QrSnPrintLogs
                        .CountAsync(x => x.WorkOrder == workOrder && x.Type == "sn"
                                         && x.PrintStatus == "printed");
                    int woRemaining = totalQty - alreadyPrinted;
                    if (quantity > woRemaining)
                    {
                        int clamped = Math.Max(0, woRemaining);
                        throw new SakuraConflictException("print.workOrderQuantityExceeded",
                            $"Work Order '{workOrder}' chỉ còn {clamped} Back SN trên tổng {totalQty}.",
                            new { wo = workOrder, remaining = clamped, total = totalQty, printed = alreadyPrinted });
                    }
                }

                // Running number theo "sn" — "both" cũng dùng cùng counter này.
                int lastRunning = await _context.QrSnPrintLogs
                    .Where(x => x.ProductionLine == line && x.Variant == variant
                                && x.Type == "sn")
                    .Select(x => (int?)x.RunningNumberInt)
                    .MaxAsync() ?? -1;

                int startRunning = lastRunning + 1;
                if (startRunning + quantity - 1 > MaxRunningNumberInt)
                {
                    int remaining = Math.Max(0, MaxRunningNumberInt - startRunning + 1);
                    throw new SakuraConflictException("print.serialCapacityExceeded",
                        $"Không thể sinh serial: số thứ tự sẽ vượt quá ZZZ. Chỉ còn {remaining} serial khả dụng.",
                        new { max = MaxRunningNumberInt, remaining, color, line, date = prodDate.ToString("yyyy-MM-dd") });
                }

                var batchId = Guid.NewGuid();
                var printedAt = VietnamNow().AddHours(1);
                var rows = new List<QrSnPrintLog>(quantity * (rowType == "both" ? 2 : 1));

                for (int i = 0; i < quantity; i++)
                {
                    int runningInt = startRunning + i;
                    string runningStr = FormatRunning(runningInt);
                    string serial = BuildSerial(variant, prodDate, line, runningStr);
                    string middleSn = ToMiddleSn(serial);

                    string printStatus = string.IsNullOrWhiteSpace(workOrder) ? "printed" : "pending";
                    var common = new
                    {
                        Model, Variant = variant, Color = color, ProductionLine = line,
                        ProductionDate = prodDate, RunningNumber = runningStr, RunningNumberInt = runningInt,
                        PrintedAt = printedAt, PrintedBy = printedBy, BatchId = batchId,
                        WorkOrder = workOrder, Source = source, FullSerial = serial, PrintStatus = printStatus
                    };

                    if (rowType is "sn" or "both")
                        rows.Add(new QrSnPrintLog
                        {
                            SerialNumber = serial, Type = "sn",
                            Model = common.Model, Variant = common.Variant, Color = common.Color,
                            ProductionLine = common.ProductionLine, ProductionDate = common.ProductionDate,
                            RunningNumber = common.RunningNumber, RunningNumberInt = common.RunningNumberInt,
                            PrintedAt = common.PrintedAt, PrintedBy = common.PrintedBy,
                            BatchId = common.BatchId, WorkOrder = common.WorkOrder,
                            Source = common.Source, FullSerial = common.FullSerial, PrintStatus = common.PrintStatus
                        });

                    if (rowType == "both")
                        rows.Add(new QrSnPrintLog
                        {
                            SerialNumber = middleSn, Type = "snmiddle",
                            Model = common.Model, Variant = common.Variant, Color = common.Color,
                            ProductionLine = common.ProductionLine, ProductionDate = common.ProductionDate,
                            RunningNumber = common.RunningNumber, RunningNumberInt = common.RunningNumberInt,
                            PrintedAt = common.PrintedAt, PrintedBy = common.PrintedBy,
                            BatchId = common.BatchId, WorkOrder = common.WorkOrder,
                            Source = common.Source, FullSerial = common.FullSerial, PrintStatus = common.PrintStatus
                        });
                }

                _context.QrSnPrintLogs.AddRange(rows);
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                // Trả về dòng "sn" để controller build ZPL — "both" cũng chỉ cần "sn" vì FullSerial giống nhau.
                return rows.Where(r => r.Type == "sn").ToList();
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

        throw new SakuraConflictException("print.concurrencyFailed",
            "Không thể sinh serial do tranh chấp đồng thời, vui lòng thử lại.");
    }

    // Manual Middle (không WO): sinh serial mới từ snmiddle counter, độc lập với sn counter.
    private async Task<List<QrSnPrintLog>> GenerateMiddleManualAsync(
        string variant, string line, string color, int quantity, string? printedBy, string source, string? workOrder = null)
    {
        DateTime prodDate = VietnamNow().Date;
        const int maxRetries = 5;
        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                int lastRunning = await _context.QrSnPrintLogs
                    .Where(x => x.ProductionLine == line && x.Variant == variant
                                && x.Type == "snmiddle")
                    .Select(x => (int?)x.RunningNumberInt)
                    .MaxAsync() ?? -1;

                int startRunning = lastRunning + 1;
                if (startRunning + quantity - 1 > MaxRunningNumberInt)
                {
                    int remaining = Math.Max(0, MaxRunningNumberInt - startRunning + 1);
                    throw new SakuraConflictException("print.serialCapacityExceeded",
                        $"Không thể sinh serial: số thứ tự sẽ vượt quá ZZZ. Chỉ còn {remaining} serial khả dụng.",
                        new { remaining });
                }

                var batchId = Guid.NewGuid();
                var printedAt = VietnamNow().AddHours(1);
                var rows = new List<QrSnPrintLog>(quantity);

                for (int i = 0; i < quantity; i++)
                {
                    int runningInt = startRunning + i;
                    string runningStr = FormatRunning(runningInt);
                    string fullSerial = BuildSerial(variant, prodDate, line, runningStr);
                    rows.Add(new QrSnPrintLog
                    {
                        SerialNumber = ToMiddleSn(fullSerial),
                        Type = "snmiddle",
                        Model = Model, Variant = variant, Color = color,
                        ProductionLine = line, ProductionDate = prodDate,
                        RunningNumber = runningStr, RunningNumberInt = runningInt,
                        PrintedAt = printedAt, PrintedBy = printedBy,
                        BatchId = batchId, WorkOrder = workOrder,
                        Source = source, FullSerial = fullSerial,
                        PrintStatus = "printed"
                    });
                }

                _context.QrSnPrintLogs.AddRange(rows);
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return rows;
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
        throw new SakuraConflictException("print.concurrencyFailed",
            "Không thể sinh serial do tranh chấp đồng thời, vui lòng thử lại.");
    }

    // Sinh Middle SN bằng cách lấy lại từ Back rows đã in — không sinh serial mới.
    // Đảm bảo Middle SN luôn khớp với Back SN tương ứng (cùng FullSerial, chỉ bỏ "RM15").
    private async Task<List<QrSnPrintLog>> GenerateMiddleFromBackAsync(
        string? workOrder, int quantity, string? printedBy, string source)
    {
        if (string.IsNullOrWhiteSpace(workOrder))
            throw new SakuraValidationException("print.workOrderRequired",
                "In Middle SN yêu cầu Work Order.");

        await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            // Dọn pending Middle của WO này (batch trước bị interrupt)
            var stale = await _context.QrSnPrintLogs
                .Where(x => x.WorkOrder == workOrder && x.Type == "snmiddle" && x.PrintStatus == "pending")
                .ToListAsync();
            if (stale.Count > 0) _context.QrSnPrintLogs.RemoveRange(stale);

            // Tìm Back serials đã in nhưng chưa có Middle tương ứng
            var printedMiddleFullSerials = _context.QrSnPrintLogs
                .Where(x => x.WorkOrder == workOrder && x.Type == "snmiddle" && x.PrintStatus == "printed")
                .Select(x => x.FullSerial);

            var backRows = await _context.QrSnPrintLogs
                .Where(x => x.WorkOrder == workOrder && x.Type == "sn" && x.PrintStatus == "printed"
                             && x.Source != "Legacy"
                             && !printedMiddleFullSerials.Contains(x.FullSerial))
                .OrderBy(x => x.RunningNumberInt)
                .Take(quantity)
                .ToListAsync();

            if (backRows.Count == 0)
                throw new SakuraConflictException("print.noBackSerialFound",
                    $"Work Order '{workOrder}' không có Back SN nào chưa in Middle.",
                    new { wo = workOrder });

            if (backRows.Count < quantity)
                throw new SakuraConflictException("print.workOrderQuantityExceeded",
                    $"Work Order '{workOrder}' chỉ còn {backRows.Count} Back SN chưa in Middle (yêu cầu {quantity}).",
                    new { wo = workOrder, remaining = backRows.Count, requested = quantity });

            var batchId = Guid.NewGuid();
            var printedAt = VietnamNow().AddHours(1);
            var rows = backRows.Select(back => new QrSnPrintLog
            {
                SerialNumber = ToMiddleSn(back.FullSerial),
                Type = "snmiddle",
                Model = back.Model, Variant = back.Variant, Color = back.Color,
                ProductionLine = back.ProductionLine, ProductionDate = back.ProductionDate,
                RunningNumber = back.RunningNumber, RunningNumberInt = back.RunningNumberInt,
                PrintedAt = printedAt, PrintedBy = printedBy,
                BatchId = batchId, WorkOrder = workOrder,
                Source = source, FullSerial = back.FullSerial,
                PrintStatus = "pending"
            }).ToList();

            _context.QrSnPrintLogs.AddRange(rows);
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            return rows;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // ── ZPL ──────────────────────────────────────────────────────────────────

    // Middle SN = bỏ "RM15" (4 ký tự đầu), giữ từ "A" trở đi → 11 ký tự.
    public static string ToMiddleSn(string fullSerial) =>
        fullSerial.Length >= 4 ? fullSerial.Substring(4) : fullSerial;

    public async Task<string> GetZplAsync(string serialNumber)
    {
        var row = await _context.SakuraZplTemplates
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.TemplateKey == "QrSnLabel" && x.IsActive);
        string template = row?.ZplContent ?? ZplTemplates.DefaultQrSnLabel;
        return template.Replace("{sn}", serialNumber);
    }

    // Middle SN dùng chung template QrSnLabel, chỉ substitute middleSn thay vì fullSn.
    public async Task<string> GetMiddleZplAsync(string serialNumber)
    {
        var row = await _context.SakuraZplTemplates
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.TemplateKey == "QrSnLabel" && x.IsActive);
        string template = row?.ZplContent ?? ZplTemplates.DefaultQrSnLabel;
        return template.Replace("{sn}", ToMiddleSn(serialNumber));
    }

    // labelMode: "full" = Full SN only | "both" = Full + Middle | "middle" = Middle SN only
    public async Task<string> GetZplForModeAsync(string serialNumber, string labelMode)
    {
        var row = await _context.SakuraZplTemplates
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.TemplateKey == "QrSnLabel" && x.IsActive);
        string template = row?.ZplContent ?? ZplTemplates.DefaultQrSnLabel;
        return BuildZplForMode(template, serialNumber, labelMode);
    }

    // Fetch template một lần, rồi build ZPL cho nhiều serial tuần tự — tránh concurrent DbContext.
    public async Task<string[]> GetZplBatchForModeAsync(IEnumerable<string> serialNumbers, string labelMode)
    {
        var row = await _context.SakuraZplTemplates
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.TemplateKey == "QrSnLabel" && x.IsActive);
        string template = row?.ZplContent ?? ZplTemplates.DefaultQrSnLabel;
        return serialNumbers.Select(sn => BuildZplForMode(template, sn, labelMode)).ToArray();
    }

    // ~JA ở đầu mỗi ZPL job để clear printer cache, ngăn Zebra reuse QR code bitmap từ job trước.
    private const string ZplJobReset = "~JA";

    private static string BuildZplForMode(string template, string fullSn, string labelMode) => labelMode switch
    {
        "middle" => ZplJobReset + template.Replace("{sn}", ToMiddleSn(fullSn)),
        "full"   => ZplJobReset + template.Replace("{sn}", fullSn),
        _        => ZplJobReset + template.Replace("{sn}", fullSn) + ZplJobReset + template.Replace("{sn}", ToMiddleSn(fullSn))
    };

    // Giữ lại cho backward-compat nếu có chỗ nào gọi.
    public Task<string> GetZplBothAsync(string serialNumber, bool includeMiddle = true)
        => GetZplForModeAsync(serialNumber, includeMiddle ? "both" : "full");

    public Task<string[]> GetZplBothBatchAsync(IEnumerable<string> serialNumbers, bool includeMiddle = true)
        => GetZplBatchForModeAsync(serialNumbers, includeMiddle ? "both" : "full");

    // ── Reprint ───────────────────────────────────────────────────────────────

    public async Task MarkReprintedAsync(string serialNumber, string? reprintedBy)
    {
        string sn = serialNumber.Trim().ToUpperInvariant();
        var row = await _context.QrSnPrintLogs
            .FirstOrDefaultAsync(x => x.SerialNumber == sn);
        if (row == null)
            throw new SakuraValidationException("qrSn.serialNotFound",
                $"Không tìm thấy Serial Number '{sn}' trong lịch sử QR SN.", new { sn });

        row.ReprintCount++;
        row.LastReprintedAt = VietnamNow().AddHours(1);
        row.LastReprintedBy = reprintedBy;
        await _context.SaveChangesAsync();
    }

    public async Task<QrSnPrintLog?> FindBySerialAsync(string serialNumber)
    {
        string sn = serialNumber.Trim().ToUpperInvariant();
        return await _context.QrSnPrintLogs.AsNoTracking()
            .FirstOrDefaultAsync(x => x.SerialNumber == sn);
    }

    // ── History ───────────────────────────────────────────────────────────────

    // type: "sn" | "snmiddle" | "both" — chỉ confirm đúng loại đang in.
    public async Task ConfirmBatchAsync(IEnumerable<string> fullSerials, string type = "both")
    {
        var list = fullSerials.Select(s => s.Trim().ToUpperInvariant()).ToList();
        if (list.Count == 0) return;
        var q = _context.QrSnPrintLogs
            .Where(x => list.Contains(x.FullSerial) && x.PrintStatus == "pending");
        if (type != "both")
            q = q.Where(x => x.Type == type);
        await q.ExecuteUpdateAsync(s => s.SetProperty(x => x.PrintStatus, "printed"));
    }

    public async Task<QrSnHistoryPageDto> GetHistoryAsync(
        DateTime? dateFrom, DateTime? dateTo,
        string? workOrder, string? serialNumber,
        string? color, string? source, string? type,
        int page, int pageSize)
    {
        pageSize = Math.Clamp(pageSize, 1, 200);
        var q = _context.QrSnPrintLogs.AsNoTracking().AsQueryable();

        if (dateFrom.HasValue) q = q.Where(x => x.PrintedAt >= dateFrom.Value);
        if (dateTo.HasValue) q = q.Where(x => x.PrintedAt < dateTo.Value.AddDays(1));
        if (!string.IsNullOrWhiteSpace(workOrder)) q = q.Where(x => x.WorkOrder != null && x.WorkOrder.Contains(workOrder));
        if (!string.IsNullOrWhiteSpace(serialNumber)) q = q.Where(x => x.SerialNumber.Contains(serialNumber));
        if (!string.IsNullOrWhiteSpace(color)) q = q.Where(x => x.Color.Contains(color));
        if (!string.IsNullOrWhiteSpace(source)) q = q.Where(x => x.Source == source);
        if (!string.IsNullOrWhiteSpace(type)) q = q.Where(x => x.Type == type);

        int total = await q.CountAsync();
        var items = await q.OrderByDescending(x => x.PrintedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new QrSnHistoryItemDto
            {
                Id = x.Id,
                SerialNumber = x.SerialNumber,
                Variant = x.Variant,
                Color = x.Color,
                ProductionLine = x.ProductionLine,
                ProductionDate = x.ProductionDate,
                PrintedAt = x.PrintedAt,
                PrintedBy = x.PrintedBy,
                BatchId = x.BatchId,
                WorkOrder = x.WorkOrder,
                Source = x.Source,
                Type = x.Type,
                FullSerial = x.FullSerial,
                ReprintCount = x.ReprintCount,
                LastReprintedAt = x.LastReprintedAt
            })
            .ToListAsync();

        return new QrSnHistoryPageDto { Items = items, TotalCount = total, Page = page, PageSize = pageSize };
    }
}
