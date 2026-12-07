using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Toast.Web.Data;
using Toast.Web.Features.LabelPrint;
using Toast.Web.Features.LabelTemplate;
using Toast.Web.Features.Printer;
using Toast.Web.Features.Station;

namespace Toast.Web.Features.Package;

// Kết quả in tem: Ok = máy in đã nhận dữ liệu. Target = mô tả máy in (ghi vào box).
// Agent khác null (chế độ TCP / USB qua Node): server chỉ điền biến, trình duyệt phải gửi Agent tới agent trên máy trạm rồi
// báo kết quả (box: /toast/api/box/{id}/print-result). Lúc đó Ok = false, Error = null.
public record PrintOutcome(bool Ok, string? Error, string? PrinterName, string? Target = null, AgentPrintJob? Agent = null)
{
    public bool Pending => Agent != null;
}

/// <summary>Xử lý kiện dùng chung cho màn công nhân: tìm mẫu tem Box theo mã sản phẩm, mở kiện, đóng kiện + ghi log dashboard + in tem.</summary>
public sealed class PackageService(
    ToastDbContext db,
    PrinterLookup printers,
    WorkOrderReader workOrders,
    IOptionsMonitor<LabelTemplateOptions> templateOptions,
    IOptionsMonitor<LabelVariablesOptions> variables,
    IOptionsMonitor<PackageOptions> packageOptions,
    IOptionsMonitor<StationOptions> stationOptions)
{
    public const string BoxType = "Box";
    // Box in qua agent: lưu tạm lỗi này đến khi trình duyệt báo kết quả (trình duyệt tắt giữa chừng thì box hiện Lỗi in để in lại)
    public const string AgentPendingError = "Chưa nhận được kết quả in từ máy trạm (agent / HTTP trực tiếp). Kiểm tra tem, thiếu thì in lại.";

    // Công đoạn / dự án mặc định của mẫu tem (LabelTemplateOptions.Operations, mục IsDefault)
    string Operation => templateOptions.CurrentValue.Operations.FirstOrDefault(o => o.IsDefault)?.Value ?? "Toast";

    // Mẫu tem Box của sản phẩm: DefaultCode (mã sản phẩm) + Type = Box + Operation mặc định (unique index nên chỉ có 1)
    public Task<LabelTemplate.LabelTemplate?> FindBoxTemplateAsync(string defaultCode) => FindTemplateAsync(defaultCode, BoxType);

    // Mẫu tem của sản phẩm theo loại (Box / Plate / Carton), công đoạn mặc định: mỗi sản phẩm 1 mẫu / loại
    public Task<LabelTemplate.LabelTemplate?> FindTemplateAsync(string defaultCode, string type) =>
        db.LabelTemplates.AsNoTracking()
            .FirstOrDefaultAsync(t => t.DefaultCode == defaultCode && t.Type == type && t.Operation == Operation);

    // Biến của mẫu không có nguồn nào (không có giá trị trong mẫu, không tự điền được): còn biến này thì chưa cho quét
    public List<string> MissingVariables(LabelTemplate.LabelTemplate template) =>
        LabelVariableResolver.MissingKeys(template, variables.CurrentValue);

    public Task<Package?> FindOpenPackageAsync(string woName) =>
        db.Packages.FirstOrDefaultAsync(p => p.WoName == woName && p.Status == PackageStatus.Open);

    // Box dở mang sang lệnh mới của nhóm (phiên lệnh trước để dở): chỉ xét box mới nhất của nhóm (số box lớn nhất).
    // Box đó đã đóng, hoặc đang mở nhưng đã đủ / vượt pcs/box thì không mang sang (null): lệnh mới mở box mới.
    public async Task<Package?> FindCarryOverPackageAsync(string woGroup)
    {
        if (woGroup.Length == 0) return null;
        var latest = await db.Packages.Where(p => p.WoGroup == woGroup)
            .OrderByDescending(p => p.PackageNo).ThenByDescending(p => p.Id).FirstOrDefaultAsync();
        return latest is { Status: PackageStatus.Open } && latest.Qty < latest.Capacity ? latest : null;
    }

    // Kiện đang mở của WO, chưa có thì mở kiện mới với số thứ tự = số lớn nhất hiện có của nhóm lệnh + 1
    public async Task<Package> GetOrCreateOpenPackageAsync(string woName, string woGroup, Product.Product product)
    {
        var package = await FindOpenPackageAsync(woName);
        if (package != null) return package;

        int lastNo = await db.Packages.Where(p => p.WoGroup == woGroup || p.WoName == woName).MaxAsync(p => (int?)p.PackageNo) ?? 0;
        package = new Package
        {
            WoName = woName,
            WoGroup = woGroup,
            ProductId = product.ProductId,
            DefaultCode = product.DefaultCode,
            PackageNo = lastNo + 1,
            Capacity = product.PcsPerBox,
            Status = PackageStatus.Open,
            CreatedAt = ToastClock.Now
        };
        db.Packages.Add(package);
        return package;
    }

    // Đóng kiện, ghi log dashboard (nếu bật, trừ WO thử) rồi in tem. Đóng + log lưu trước khi in (1 lần SaveChanges = 1 transaction)
    // để chờ máy in không giữ transaction. In lỗi kiện vẫn đóng (đã đủ hàng), lỗi lưu vào PrintError để in lại ở Menu → Box.
    // copies = số bản tem (trạm chọn ở Menu → Số bản)
    public async Task<PrintOutcome> CloseAndPrintAsync(Package package, PrintTarget? target, int copies = 1)
    {
        package.Status = PackageStatus.Closed;
        package.ClosedAt = ToastClock.Now;
        package.UpdatedAt = ToastClock.Now;
        package.SessionId = await OpenSessionIdAsync(package);
        await SyncDashboardLogAsync(package, touchedAt: package.ClosedAt);
        await db.SaveChangesAsync();

        var outcome = await PrintAsync(package, target, copies);
        SaveOutcome(package, outcome);
        await db.SaveChangesAsync();
        return outcome;
    }

    // Ghi kết quả in vào box. In qua agent: chưa biết kết quả, lưu tạm AgentPendingError
    static void SaveOutcome(Package package, PrintOutcome outcome)
    {
        if (outcome.Target != null) { package.PrintTarget = Truncate(outcome.Target, 200); }
        package.PrintedAt = outcome.Ok ? ToastClock.Now : null;
        package.PrintError = outcome.Ok ? null : outcome.Pending ? AgentPendingError : Truncate(outcome.Error, 500);
        package.UpdatedAt = ToastClock.Now;
    }

    // Giá trị tem đã xác nhận của phiên: lần xác nhận mới nhất (KEY -> giá trị), null = không có
    public Task<Dictionary<string, string>?> ConfirmedValuesAsync(int? sessionId) => sessionId is int id
        ? db.SessionConfirms.AsNoTracking().Where(c => c.SessionId == id).OrderByDescending(c => c.Id)
            .Select(c => (Dictionary<string, string>?)c.Values).FirstOrDefaultAsync()
        : Task.FromResult<Dictionary<string, string>?>(null);

    // ===== In khi mất mạng (trạm in qua agent USB / TCP qua Node, máy in đang chọn, bằng mẫu lưu trên trình duyệt) =====

    public const string OfflineTargetPrefix = "In khi mất mạng (offline)";
    // Đánh dấu box in offline cần leader kiểm tra (số box / mẫu tem lệch): nằm trong PrintTarget
    public const string OfflineCheckMark = "⚠";

    // Phiên bản mẫu tem: đổi khi mẫu được sửa (trạm so để tải lại mẫu lưu trên trình duyệt)
    public static string TemplateVersion(LabelTemplate.LabelTemplate t) =>
        t.Id + "-" + (t.UpdatedAt ?? t.CreatedAt).Ticks;

    // Mẫu tem Box để trạm lưu trên trình duyệt: ZPL đã điền sẵn các biến không đổi trong phiên (WO, sản phẩm, giá trị đã xác nhận),
    // còn lại các biến theo box (số box, số pcs, ngày giờ đóng) để trạm tự điền lúc in offline. Thiếu biến bắt buộc: trả lỗi.
    public async Task<(object? label, string? error)> OfflineLabelAsync(string woName, int sessionId, Product.Product product, LabelTemplate.LabelTemplate template)
    {
        var config = variables.CurrentValue;
        var wo = await workOrders.GetAsync(woName) ?? new Dictionary<string, string>
        {
            ["name"] = woName, ["product_code"] = product.DefaultCode, ["product_name"] = product.Name
        };
        var confirmed = await ConfirmedValuesAsync(sessionId) ?? [];
        var dynamic = new List<object>();
        var fixedValues = new List<LabelVariable>();
        foreach (var v in LabelVariableResolver.Resolve(template, config, new LabelContext(wo, product)))
        {
            var def = config.Variables.FirstOrDefault(d => string.Equals(d.Key, v.Key, StringComparison.OrdinalIgnoreCase));
            if (def is { Source: "package" } || def is { Source: "system", Field: "now" })
            {
                dynamic.Add(new { key = v.Key, source = def.Source, field = def.Field, format = def.Format });
                continue;
            }
            string value = confirmed.TryGetValue(v.Key, out var c) && c.Length > 0 ? c : v.Value;
            if (value.Length == 0 && !v.Optional) return (null, $"Biến {{{v.Key}}} chưa có giá trị.");
            fixedValues.Add(new LabelVariable { Key = v.Key, Value = value });
        }
        if (ZplVariables.Normalize(template.ZplData, fixedValues, out _) is { } invalid) return (null, invalid);
        // Bản ZPL theo từng DPI máy in (mất kết nối có thể đổi sang máy in khác DPI): đổi DPI mẫu trước rồi điền biến
        string zpl = ZplVariables.Apply(template.ZplData, fixedValues, blankEmpty: true);
        var byDpi = ZplDpi.Supported
            .Select(d => (dpi: d, zpl: ZplDpi.Convert(template.ZplData, template.Dpi, d).zpl))
            .Where(x => x.zpl != null)
            .ToDictionary(x => x.dpi.ToString(), x => ZplVariables.Apply(x.zpl!, fixedValues, blankEmpty: true));
        return (new
        {
            templateId = template.Id,
            version = TemplateVersion(template),
            dpi = template.Dpi,
            zpl,
            zplByDpi = byDpi,
            dynamic
        }, null);
    }

    // Box đã in offline ở trạm (gửi lên khi có mạng lại): đóng box theo giờ in offline, ghi đã in, không in lại.
    // Số box trên tem khác số server đánh, hoặc in bằng mẫu cũ: thêm dấu ⚠ vào PrintTarget để leader kiểm tra / in lại.
    public async Task CloseOfflineAsync(Package package, OfflinePrintedBox printedBox, string? currentVersion)
    {
        var now = ToastClock.Now;
        // Giờ máy trạm vô lý (tương lai / quá cũ): dùng giờ server
        var closedAt = printedBox.ClosedAt is DateTime t && t <= now.AddMinutes(10) && t >= now.AddDays(-7) ? t : now;
        var notes = new List<string>();
        if (printedBox.BoxNo != package.PackageNo) notes.Add($"{OfflineCheckMark} tem in số box {printedBox.BoxNo}, server đánh số {package.PackageNo}");
        if (currentVersion != null && printedBox.Version != currentVersion) notes.Add($"{OfflineCheckMark} in bằng mẫu tem cũ");

        package.Status = PackageStatus.Closed;
        package.ClosedAt = closedAt;
        package.UpdatedAt = now;
        package.SessionId = await OpenSessionIdAsync(package);
        package.PrintTarget = Truncate(string.Join(" · ", new[] { OfflineTargetPrefix, printedBox.Printer ?? "" }.Concat(notes).Where(x => x.Length > 0)), 200);
        package.PrintedAt = closedAt;
        package.PrintError = null;
        await SyncDashboardLogAsync(package, touchedAt: closedAt);
        await db.SaveChangesAsync();
    }

    // Trình duyệt báo kết quả gửi tem tới agent (chế độ TCP / USB qua Node)
    public async Task ReportAgentResultAsync(Package package, bool ok, string? error)
    {
        package.PrintedAt = ok ? ToastClock.Now : null;
        package.PrintError = ok ? null : Truncate(string.IsNullOrWhiteSpace(error) ? "Agent báo in lỗi." : error, 500);
        package.UpdatedAt = ToastClock.Now;
        await db.SaveChangesAsync();
    }

    // Phiên đang mở của lệnh (không có thì của nhóm lệnh) lúc đóng kiện. Không có phiên mở: null
    public Task<int?> OpenSessionIdAsync(Package package) => db.Sessions
        .Where(s => s.Status == SessionStatus.Open && (s.WoName == package.WoName || (package.WoGroup != "" && s.WoGroup == package.WoGroup)))
        .OrderByDescending(s => s.WoName == package.WoName).ThenByDescending(s => s.Id)
        .Select(s => (int?)s.Id).FirstOrDefaultAsync();

    // Dòng SVN_ProductionInputLogs đi theo kiện (người dùng chốt 21/11/2026, dashboard = đúng số pcs đã quét, kể cả box đang dở).
    // Gọi sau mỗi lần số pcs / trạng thái kiện đổi, trước SaveChanges (lưu cùng lần với kiện):
    //   touchedAt = trạm vừa gửi pcs / đóng kiện: dòng hiện tại lấy giờ này (date_finished). Kiện chưa có dòng thì tạo (bật
    //   Toast:WriteDashboardLog, không phải WO thử). Lần vào làm khác làm tiếp kiện (phiên hôm sau, mở lại phiên chưa đẩy KQSX, lệnh
    //   backorder; theo lần xác nhận vào làm vì mở lại phiên giữ id phiên): chốt dòng cũ, phần pcs mới vào dòng mới, giờ mới.
    //   touchedAt null = sửa tay (Menu → Box, màn Đóng gói): chỉ sửa số pcs, giữ giờ.
    // Số pcs dòng hiện tại = Qty − tổng các dòng đã chốt; giảm quá phần đó thì bớt dần các dòng đã chốt (mới trước), dòng về 0 thì xoá.
    // deleted = xoá kiện: xoá hết các dòng của kiện.
    public async Task SyncDashboardLogAsync(Package package, bool deleted = false, DateTime? touchedAt = null)
    {
        var prevIds = ParseIds(package.InputLogPrevIds);
        var current = package.InputLogId is int id ? await db.ProductionInputLogs.FirstOrDefaultAsync(l => l.Id == id) : null;
        if (deleted)
        {
            if (current != null) db.ProductionInputLogs.Remove(current);
            if (prevIds.Count > 0) db.ProductionInputLogs.RemoveRange(await db.ProductionInputLogs.Where(l => prevIds.Contains(l.Id)).ToListAsync());
            package.InputLogId = null;
            package.InputLogConfirmId = null;
            package.InputLogPrevIds = null;
            return;
        }

        int? confirmId = touchedAt == null ? null : await CurrentConfirmIdAsync(package);
        // Lần vào làm khác làm tiếp kiện: dòng cũ giữ nguyên (số + giờ của lần trước)
        if (current != null && confirmId != null && confirmId != package.InputLogConfirmId)
        {
            prevIds.Add(current.Id);
            current = null;
            package.InputLogId = null;
        }
        var prev = prevIds.Count == 0 ? [] : await db.ProductionInputLogs.Where(l => prevIds.Contains(l.Id)).OrderBy(l => l.Id).ToListAsync();
        prevIds = prev.Select(l => l.Id).ToList(); // dòng bị xoá tay ngoài Toast thì bỏ
        int qty = package.Qty - (int)prev.Sum(l => l.ProductQty ?? 0);
        // Giảm xuống dưới phần đã chốt: bớt các dòng đã chốt từ mới về cũ
        for (int i = prev.Count - 1; i >= 0 && qty < 0; i--)
        {
            int rowQty = (int)(prev[i].ProductQty ?? 0);
            int take = Math.Min(rowQty, -qty);
            qty += take;
            if (rowQty - take > 0) prev[i].ProductQty = rowQty - take;
            else { db.ProductionInputLogs.Remove(prev[i]); prevIds.Remove(prev[i].Id); }
        }
        package.InputLogPrevIds = prevIds.Count > 0 ? string.Join(",", prevIds) : null;

        if (current != null)
        {
            if (qty <= 0)
            {
                db.ProductionInputLogs.Remove(current);
                package.InputLogId = null;
                return;
            }
            current.ProductQty = qty;
            if (touchedAt != null)
            {
                current.DateFinished = touchedAt;
                current.WoCode = package.WoName;
            }
            return;
        }
        if (touchedAt == null || qty <= 0 || !packageOptions.CurrentValue.WriteDashboardLog || stationOptions.CurrentValue.IsTestWo(package.WoName))
            return;
        var log = new ProductionInputLog
        {
            ProductId = package.ProductId,
            ProductQty = qty,
            DateFinished = touchedAt,
            ProductType = "none",
            SerialCode = "",
            State = "Used",
            Status = ProductionInputLog.ToastStatus,
            WoCode = package.WoName,
            MasterWoCode = package.WoGroup.Length > 0 ? package.WoGroup : package.WoName
        };
        db.ProductionInputLogs.Add(log);
        db.PendingInputLogs.Add((package, log)); // lưu xong mới có id (ToastDbContext gán InputLogId)
        package.InputLogConfirmId = confirmId;
    }

    // Lần xác nhận vào làm mới nhất của phiên đang mở của lệnh (không có phiên mở: phiên của kiện)
    async Task<int?> CurrentConfirmIdAsync(Package package)
    {
        int? sessionId = await OpenSessionIdAsync(package) ?? package.SessionId;
        return sessionId == null ? null : await db.SessionConfirms.Where(c => c.SessionId == sessionId)
            .OrderByDescending(c => c.Id).Select(c => (int?)c.Id).FirstOrDefaultAsync();
    }

    static List<int> ParseIds(string? ids) =>
        (ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => int.TryParse(x, out int v) ? v : 0).Where(v => v > 0).ToList();

    // In lại tem box đã đóng (menu F2 → Box → In lại): mẫu tem hiện tại + giá trị của lần xác nhận phiên lúc đóng box
    // Lỗi (VD máy in tắt) thì giữ nguyên trạng thái in trước đó của box.
    public async Task<PrintOutcome> ReprintAsync(Package package, PrintTarget? target)
    {
        var outcome = await PrintAsync(package, target);
        if (outcome.Ok || outcome.Pending)
        {
            SaveOutcome(package, outcome);
            await db.SaveChangesAsync();
        }
        return outcome;
    }

    // Tem box: mẫu theo mã sản phẩm, biến điền theo sản phẩm + WO + kiện. Box có lần xác nhận phiên thì giá trị đã xác nhận
    // (PO, Lot, Part...) thắng giá trị đọc lại; ngày giờ theo giờ đóng box (in lại ra giống bản đầu).
    async Task<PrintOutcome> PrintAsync(Package package, PrintTarget? target, int copies = 1)
    {
        var product = await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.ProductId == package.ProductId);
        var template = await FindBoxTemplateAsync(package.DefaultCode);
        if (template == null) return new(false, $"Chưa có mẫu tem Box cho {package.DefaultCode}.", null);

        // Không đọc được WO (Viindoo lỗi) thì vẫn có tên WO / mã / tên sản phẩm
        var wo = await workOrders.GetAsync(package.WoName) ?? new Dictionary<string, string>
        {
            ["name"] = package.WoName,
            ["product_code"] = package.DefaultCode,
            ["product_name"] = product?.Name ?? ""
        };
        // Giá trị tem đã xác nhận: lần xác nhận mới nhất của phiên đóng kiện (thắng giá trị đọc lại)
        var confirmed = await ConfirmedValuesAsync(package.SessionId);
        return await PrintTemplateAsync(template, target, copies, new LabelContext(wo, product, package, Now: package.ClosedAt), confirmed);
    }

    // In 1 mẫu tem. Biến điền theo ngữ cảnh (null = chỉ giá trị lưu trong mẫu + hệ thống, dùng cho in thủ công)
    // confirmed: giá trị đã xác nhận ở phiên (KEY -> giá trị), thắng giá trị tính lại
    // Server TCP: server gửi luôn. TCP / USB qua Node: trả ZPL (đã nhân số bản) trong Agent để trình duyệt gửi.
    public async Task<PrintOutcome> PrintTemplateAsync(LabelTemplate.LabelTemplate template, PrintTarget? target, int copies, LabelContext? context = null,
        IReadOnlyDictionary<string, string>? confirmed = null)
    {
        var values = LabelVariableResolver.Values(template, variables.CurrentValue, context ?? new LabelContext());
        foreach (var (key, value) in confirmed ?? new Dictionary<string, string>())
            if (values.ContainsKey(key) && value.Length > 0) values[key] = value;
        return await PrintValuesAsync(template, values, target, copies);
    }

    // In mẫu tem với giá trị biến cho sẵn (KEY -> giá trị). Biến bắt buộc còn trống: báo lỗi, không in.
    // quantityCommand: n bản = 1 format + ^PQ n (máy in tự đếm, POP xem tiến độ / huỷ được) thay vì gửi lặp ZPL n lần
    public async Task<PrintOutcome> PrintValuesAsync(LabelTemplate.LabelTemplate template, Dictionary<string, string> values, PrintTarget? target, int copies,
        bool quantityCommand = false)
    {
        return await PrintAsync(template, [values], target, copies, quantityCommand);
    }

    /// <summary>
    /// In nhiều tem khác nhau cùng mẫu (Walter Inbox: mỗi thùng 1 Carton ID) trong 1 lần gửi: mỗi tem 1 format + ^PQ{copies} (không lặp ZPL),
    /// theo đúng thứ tự danh sách (máy in in lần lượt → tiến độ = số format đã xử lý).
    /// </summary>
    public Task<PrintOutcome> PrintManyAsync(LabelTemplate.LabelTemplate template, IReadOnlyList<Dictionary<string, string>> labels, PrintTarget? target, int copiesEach) =>
        PrintAsync(template, labels, target, copiesEach, quantity: true);

    async Task<PrintOutcome> PrintAsync(LabelTemplate.LabelTemplate template, IReadOnlyList<Dictionary<string, string>> labels, PrintTarget? target, int copies, bool quantity)
    {
        var (printer, printerError) = await printers.ResolveAsync(target);
        if (printer == null) return new(false, printerError, null);
        // DPI mẫu khác máy in: đổi ZPL mẫu (300 -> 600 nhân đôi, 600 -> 300 chia đôi) trước khi điền biến để ^FXFIT căn theo DPI máy in
        var (converted, dpiError) = ZplDpi.Convert(template.ZplData, template.Dpi, printer.Dpi);
        if (converted == null) return new(false, $"Mẫu tem {template.DefaultCode} · {template.Type}: {dpiError}", printer.Name, printer.Describe());
        var optional = LabelVariableResolver.OptionalKeys(variables.CurrentValue, template.Operation);
        var parts = new List<string>();
        foreach (var values in labels)
        {
            string? fillError = LabelVariableResolver.Fill(converted, values, out string one, optional);
            if (fillError != null) return new(false, $"Mẫu tem {template.DefaultCode} · {template.Type}: {fillError}", printer.Name, printer.Describe());
            parts.Add(quantity ? ZplQuantity.Set(one, copies) : one);
        }
        string zpl = string.Concat(parts);
        if (quantity) copies = 1;
        string describe = printer.Describe() + (template.Dpi != printer.Dpi ? $" · {template.Dpi}→{printer.Dpi} dpi" : "");

        if (printer.ViaAgent)
        {
            string all = string.Concat(Enumerable.Repeat(zpl, Math.Max(copies, 1)));
            var job = printer.Mode switch
            {
                PrintTarget.ModeUsb => new AgentPrintJob("/print-usb", all, null, null, printer.UsbName),
                PrintTarget.ModeHttp => new AgentPrintJob("/pstprnt", all, printer.Ip, null, null),
                _ => new AgentPrintJob("/print", all, printer.Ip, printer.Port, null)
            };
            return new(false, null, printer.Name, describe, job);
        }
        var result = await TcpPrintService.SendAsync(printer.Ip!, printer.Port, zpl, copies);
        return new(result.Ok, result.Error, printer.Name, describe);
    }

    static string? Truncate(string? s, int max) => s == null || s.Length <= max ? s : s[..max];
}
