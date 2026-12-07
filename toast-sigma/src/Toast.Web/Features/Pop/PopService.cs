using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Toast.Web.Data;
using Toast.Web.Features.LabelPrint;
using Toast.Web.Features.LabelTemplate;
using Toast.Web.Features.Package;
using Toast.Web.Features.Printer;
using Toast.Web.Features.Station;
using Toast.Web.Features.WalterInbox;

namespace Toast.Web.Features.Pop;

// 1 biến trên màn POP. Source: template (lưu trong mẫu) | wo | input (PO, mã tuần: người in nhập) | manual (không có nguồn, nhập tay)
public sealed record PopVariable(string Key, string Label, string Source, string Value, bool Optional);

/// <summary>
/// Màn POP (/pop, 01/12/2026, người dùng chốt): in tem thùng POP bằng tay, clone từ Walter Inbox. Chọn mẫu tem (Công đoạn POP), WO không bắt buộc
/// (mở WO thì tự chọn mẫu theo mã sản phẩm: đúng mã, không có thì theo phần trước dấu cách, VD WO "F8W974btPNK AP1" → mẫu "F8W974btPNK").
/// Giá trị sản phẩm (Part Number, Description, UPC, CP QTY) lưu trong mẫu; người in nhập PO (chỉ số) và chọn ngày → mã tuần WWYY ({WEEK_CODE}).
/// Mỗi lần in 1 dòng Toast_LabelPrintLog (Project = Công đoạn, DateCode = mã tuần). Không nhập KQSX, không log dashboard, không phiên.
/// </summary>
public sealed partial class PopService(
    ToastDbContext db,
    WorkOrderReader workOrders,
    EmployeeDirectory employees,
    PackageService packages,
    PrinterLookup printers,
    IOptionsMonitor<PopOptions> options,
    IOptionsMonitor<LabelVariablesOptions> variables)
{
    public const string KeyPo = "PO", KeyWeek = "WEEK_CODE", KeyCpQty = "CP_QTY";
    public const string SourceInput = "input";
    public const int MaxCopies = 200;
    static readonly string[] InputKeys = [KeyPo, KeyWeek];
    const int MaxPoLength = 100;

    [GeneratedRegex(@"^\d+$")]
    private static partial Regex DigitsRegex();
    [GeneratedRegex(@"^\d{4}$")]
    private static partial Regex WeekRegex();

    string Operation => options.CurrentValue.Operation;

    // ===== Mẫu tem =====

    public async Task<List<object>> TemplatesAsync()
    {
        string op = Operation;
        var rows = await db.LabelTemplates.AsNoTracking().Where(t => t.Operation == op)
            .OrderBy(t => t.DefaultCode).Select(t => new { t.Id, t.DefaultCode, t.Type, t.Size, t.Dpi }).ToListAsync();
        return rows.Cast<object>().ToList();
    }

    // Mẫu theo mã sản phẩm của WO: đúng mã, không có thì phần trước dấu cách (Viindoo có biến thể "F8W974btPNK AP1 / AU1 / EMEA / Normal")
    public async Task<LabelTemplate.LabelTemplate?> FindTemplateAsync(string code)
    {
        string op = Operation;
        var exact = await db.LabelTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.DefaultCode == code && t.Operation == op);
        if (exact != null) return exact;
        string head = code.Split(' ', 2)[0];
        return head == code ? null : await db.LabelTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.DefaultCode == head && t.Operation == op);
    }

    // ===== Mở WO =====

    public async Task<object> OpenAsync(string? wo)
    {
        string name = SessionService.NormalizeWo(wo);
        if (name.Length == 0) return new { success = false, error = "Vui lòng nhập mã WO." };
        Dictionary<string, string>? info;
        string? error;
        try { (info, error) = await workOrders.ReadAsync(name, allowClosed: true); }
        catch (Exception ex) { return new { success = false, error = "Không đọc được WO trên Viindoo: " + ex.Message }; }
        if (info == null) return new { success = false, error };

        // Không hiện cảnh báo PO / Lot của đơn bán: màn này PO nhập tay
        var woWarnings = new List<string>();
        if (info.GetValueOrDefault("requested_name") is { Length: > 0 } requested && !string.Equals(requested, info["name"], StringComparison.OrdinalIgnoreCase))
            woWarnings.Add($"WO {requested} đã tách backorder, đang dùng lệnh {info["name"]}.");
        if (info.GetValueOrDefault("state") is "done" or "cancel")
            woWarnings.Insert(0, $"Lệnh {info["name"]} {(info["state"] == "done" ? "đã hoàn thành" : "đã huỷ")}.");

        var woData = info.Where(kv => kv.Key != WorkOrderReader.WarningsKey).ToDictionary(kv => kv.Key, kv => kv.Value);
        string code = (info.GetValueOrDefault("product_code") ?? "").Trim();
        var template = code.Length == 0 ? null : await FindTemplateAsync(code);
        string head = code.Split(' ', 2)[0];
        string? problem = template != null ? null
            : $"Chưa có mẫu tem cho mã sản phẩm {code}. Vào Quản trị → Mẫu tem, thêm mẫu có Mã sản phẩm = {head}, Công đoạn = {Operation}. Hoặc chọn mẫu khác ở danh sách.";

        return new
        {
            success = true,
            wo = new
            {
                name = info["name"],
                productCode = code,
                productName = info.GetValueOrDefault("product_name") ?? "",
                productQty = info.GetValueOrDefault("product_qty") ?? "",
                state = info.GetValueOrDefault("state") ?? "",
                saleOrder = info.GetValueOrDefault("sale_order") ?? ""
            },
            woData,
            woWarnings,
            problem,
            context = template == null ? null : await BuildContextAsync(template, woData, [])
        };
    }

    // ===== Chọn mẫu (có / không có WO) =====

    public async Task<object> ContextAsync(int templateId, Dictionary<string, string>? wo)
    {
        var template = await db.LabelTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == templateId);
        if (template == null || template.Operation != Operation) return new { success = false, error = "Không tìm thấy mẫu tem." };
        var warnings = new List<string>();
        Dictionary<string, string> info;
        if (wo is { Count: > 0 })
        {
            info = wo;
            string woCode = (wo.GetValueOrDefault("product_code") ?? "").Trim();
            if (!string.Equals(woCode, template.DefaultCode, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(woCode.Split(' ', 2)[0], template.DefaultCode, StringComparison.OrdinalIgnoreCase))
                warnings.Add($"Mẫu tem {template.DefaultCode} khác sản phẩm của WO ({woCode}). Kiểm tra lại trước khi in.");
        }
        // Không WO: giá trị sản phẩm lưu trong mẫu, không cần đọc Viindoo
        else info = new Dictionary<string, string> { ["product_code"] = template.DefaultCode };
        return await BuildContextAsync(template, info, warnings);
    }

    async Task<object> BuildContextAsync(LabelTemplate.LabelTemplate template, Dictionary<string, string> info, List<string> warnings) => new
    {
        success = true,
        template = new { template.Id, template.DefaultCode, template.Type, template.Operation, template.Size, template.Dpi, template.ZplData },
        variables = Variables(template, info),
        warnings,
        recent = await RecentAsync(template.DefaultCode)
    };

    List<PopVariable> Variables(LabelTemplate.LabelTemplate template, Dictionary<string, string> info)
    {
        var list = new List<PopVariable>();
        foreach (var v in LabelVariableResolver.Resolve(template, variables.CurrentValue, new LabelContext(info)))
        {
            string source = v.Source, value = v.Value.Trim();
            if (source != LabelVariableResolver.SourceTemplate)
            {
                // PO / mã tuần: người in nhập (không lấy PO của đơn bán); mã tuần trình duyệt tính theo ngày chọn
                if (InputKeys.Any(k => Same(k, v.Key))) (source, value) = (SourceInput, "");
                else if (value.Length == 0) source = LabelVariableResolver.SourceManual;
            }
            list.Add(new PopVariable(v.Key, v.Label, source, value, v.Optional));
        }
        return list;
    }

    // ===== In =====

    public async Task<PopPrintResult> PrintAsync(PopPrintRequest req)
    {
        if (req.Copies < 1 || req.Copies > MaxCopies) return new(false, $"Số bản phải từ 1 đến {MaxCopies}.");
        var (employee, employeeName, employeeError) = await CheckEmployeeAsync(req.EmployeeCode);
        if (employeeError != null) return new(false, employeeError, Field: "employee");

        var template = await db.LabelTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.TemplateId);
        if (template == null) return new(false, "Không tìm thấy mẫu tem.");
        if (template.Operation != Operation) return new(false, $"Mẫu tem {template.DefaultCode} không thuộc công đoạn {Operation}.");

        var values = Clean(template, req.Values);
        if (values.TryGetValue(KeyPo, out string? po) && po.Length > 0)
        {
            if (!DigitsRegex().IsMatch(po)) return new(false, "PO chỉ nhập số (tem tự thêm P.O.#).", Field: KeyPo);
            if (po.Length > MaxPoLength) return new(false, $"PO tối đa {MaxPoLength} số.", Field: KeyPo);
        }
        if (values.TryGetValue(KeyWeek, out string? week) && week.Length > 0 && !IsWeekCode(week))
            return new(false, "Mã tuần phải là 4 số: tuần (01–54) + 2 số cuối năm, VD 4926.", Field: KeyWeek);
        // Mọi biến bắt buộc có giá trị
        if (LabelVariableResolver.Fill(template.ZplData, values, out _, new HashSet<string>()) is { } fillError) return new(false, fillError);

        var log = new LabelPrintLog
        {
            Project = Operation,
            WoName = string.IsNullOrWhiteSpace(req.Wo) ? null : Truncate(req.Wo.Trim(), 50),
            DefaultCode = template.DefaultCode,
            TemplateId = template.Id,
            TemplateVersion = PackageService.TemplateVersion(template),
            DateCode = values.GetValueOrDefault(KeyWeek) is { Length: > 0 } w ? w : null,
            Qty = int.TryParse(values.GetValueOrDefault(KeyCpQty), NumberStyles.None, CultureInfo.InvariantCulture, out int q) ? q : null,
            Po = values.GetValueOrDefault(KeyPo) is { Length: > 0 } p ? p : null,
            Copies = req.Copies,
            EmployeeCode = employee,
            EmployeeName = employeeName,
            Values = values,
            PrintedAt = ToastClock.Now
        };
        db.LabelPrintLogs.Add(log);
        await db.SaveChangesAsync();

        // Server TCP lỗi: xoá dòng. Agent / HTTP: trình duyệt gửi rồi báo kết quả
        var printed = await packages.PrintValuesAsync(template, values, req.Printer, req.Copies, quantityCommand: true);
        log.PrintTarget = Truncate(printed.Target ?? printed.PrinterName, 200);
        if (printed.Agent != null) log.Status = LabelPrintStatus.Pending;
        else if (!printed.Ok)
        {
            db.LabelPrintLogs.Remove(log);
            await db.SaveChangesAsync();
            return new(false, printed.Error ?? "Không in được.");
        }
        else log.Status = LabelPrintStatus.Printed;
        await db.SaveChangesAsync();
        return new(true, null, LogId: log.Id, Printed: printed);
    }

    // In lại đúng tem đã in (giá trị đã lưu), mẫu tem hiện tại.
    // admin == null: nút In lại ở /pop (đang ẩn), không ghi log như trước. admin != null: màn /admin/pop (07/12/2026, người dùng chốt) → ghi 1 dòng log
    // ReprintOfId = dòng gốc, người in "Admin" / "Admin <tài khoản>" (giống Walter Inbox), không tính vào sản lượng PO.
    public async Task<PopPrintResult> ReprintAsync(int id, PopReprintRequest req, string? admin = null)
    {
        if (req.Copies < 1 || req.Copies > MaxCopies) return new(false, $"Số bản phải từ 1 đến {MaxCopies}.");
        if (admin == null)
        {
            var (_, _, employeeError) = await CheckEmployeeAsync(req.EmployeeCode);
            if (employeeError != null) return new(false, employeeError, Field: "employee");
        }

        var (source, template, values, error) = await ReprintSourceAsync(id);
        if (error != null) return new(false, error);

        var printed = await packages.PrintValuesAsync(template, values, req.Printer, req.Copies, quantityCommand: true);
        if (!printed.Ok && printed.Agent == null) return new(false, printed.Error ?? "Không in được.");
        if (admin == null) return new(true, null, Printed: printed);
        var row = new LabelPrintLog
        {
            Project = source.Project, WoName = source.WoName, DefaultCode = source.DefaultCode, TemplateId = template.Id,
            TemplateVersion = PackageService.TemplateVersion(template), DateCode = source.DateCode, Qty = source.Qty, Po = source.Po,
            Copies = req.Copies, EmployeeCode = AdminEmployee, EmployeeName = Truncate("Admin " + admin, 200), Values = values,
            PrintedAt = ToastClock.Now, ReprintOfId = source.Id, PrintTarget = Truncate(printed.Target ?? printed.PrinterName, 200),
            Status = printed.Agent != null ? LabelPrintStatus.Pending : LabelPrintStatus.Printed
        };
        db.LabelPrintLogs.Add(row);
        await db.SaveChangesAsync();
        return new(true, null, LogId: row.Id, Printed: printed);
    }

    public const string AdminEmployee = WalterInboxService.AdminEmployee;

    // Lần in gốc (id là dòng in lại thì lấy dòng gốc) + mẫu tem hiện tại + giá trị đã lưu (đã kiểm điền đủ biến); lỗi = không in lại được
    async Task<(LabelPrintLog source, LabelTemplate.LabelTemplate template, Dictionary<string, string> values, string? error)> ReprintSourceAsync(int id)
    {
        string project = Operation;
        var source = await db.LabelPrintLogs.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id && l.Project == project);
        if (source == null) return (null!, null!, null!, "Không tìm thấy lần in.");
        if (source.ReprintOfId is { } originalId)
            source = await db.LabelPrintLogs.AsNoTracking().FirstOrDefaultAsync(l => l.Id == originalId) ?? source;
        var template = await db.LabelTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == source.TemplateId);
        if (template == null) return (source, null!, null!, $"Mẫu tem của lần in này ({source.DefaultCode}) đã bị xoá, không in lại được.");
        var values = new Dictionary<string, string>(source.Values, StringComparer.OrdinalIgnoreCase);
        if (LabelVariableResolver.Fill(template.ZplData, values, out _, new HashSet<string>()) is { } fillError)
            return (source, template, values, $"Mẫu tem {template.DefaultCode} đã đổi so với lúc in: {fillError}");
        return (source, template, values, null);
    }

    // Số tem đã in thật của lần in gốc: Printed = Copies, Cancelled = Copies (đã sửa về số in thật lúc huỷ), Pending / Error = 0
    public static int PrintedCopies(LabelPrintLog l) => l.Status is LabelPrintStatus.Printed or LabelPrintStatus.Cancelled ? l.Copies : 0;

    // Modal In lại (admin): lần in, số tem đã in, lịch sử in, mẫu tem đã sửa sau lần in chưa, hình tem (mẫu hiện tại + giá trị đã lưu)
    public async Task<object> ReprintInfoAsync(int id)
    {
        var (source, template, values, error) = await ReprintSourceAsync(id);
        if (source == null) return new { success = false, error };
        bool changed = template != null && source.TemplateVersion != PackageService.TemplateVersion(template);
        object? preview = null;
        if (error == null)
            preview = ZplPreviewService.PreviewResponse(new ZplPreviewRequest
            {
                ZplData = template!.ZplData, Size = template.Size, Dpmm = ZplPreviewService.DpmmByDpi.GetValueOrDefault(template.Dpi, ZplPreviewService.DefaultDpmm),
                Variables = values.Select(kv => new LabelVariable { Key = kv.Key, Value = kv.Value }).ToList()
            });
        var history = await db.LabelPrintLogs.AsNoTracking()
            .Where(l => l.Id == source.Id || l.ReprintOfId == source.Id).OrderBy(l => l.Id)
            .Select(l => new { l.Id, l.ReprintOfId, l.PrintedAt, l.EmployeeCode, l.EmployeeName, l.Copies, l.PrintTarget, l.Status, l.PrintError })
            .ToListAsync();
        int first = PrintedCopies(source);
        var more = history.Where(h => h.ReprintOfId != null && h.Status == LabelPrintStatus.Printed).Select(h => h.Copies).ToList();
        return new
        {
            success = true,
            error,
            history,
            row = new
            {
                source.Id, source.Po, source.DateCode, source.Qty, source.DefaultCode, source.WoName, source.Copies,
                source.PrintedAt, source.EmployeeCode, source.EmployeeName, source.Status, source.PrintError, source.PrintTarget
            },
            copies = new { total = first + more.Sum(), first, reprints = more.Count, reprintCopies = more },
            templateChanged = changed,
            templateUpdatedAt = changed ? template!.UpdatedAt ?? template.CreatedAt : (DateTime?)null,
            preview
        };
    }

    public async Task<bool> ReportResultAsync(int id, bool ok, string? error)
    {
        string project = Operation;
        var log = await db.LabelPrintLogs.FirstOrDefaultAsync(l => l.Id == id && l.Project == project);
        if (log == null) return false;
        log.Status = ok ? LabelPrintStatus.Printed : LabelPrintStatus.Error;
        log.PrintError = ok ? null : Truncate(error ?? "Không gửi được tới máy in.", 500);
        await db.SaveChangesAsync();
        return true;
    }

    public async Task<List<object>> RecentAsync(string defaultCode, int take = 10)
    {
        string project = Operation;
        var rows = await db.LabelPrintLogs.AsNoTracking()
            .Where(l => l.Project == project && l.DefaultCode == defaultCode && l.ReprintOfId == null)
            .OrderByDescending(l => l.Id).Take(take)
            .Select(l => new { l.Id, l.PrintedAt, l.WoName, l.DateCode, l.Qty, l.Po, l.Copies, l.EmployeeCode, l.EmployeeName, l.Status, l.PrintError, l.PrintTarget })
            .ToListAsync();
        return rows.Cast<object>().ToList();
    }

    // ===== Tiến độ in (chỉ Server TCP, 02/12/2026, người dùng chốt; máy in POP dùng riêng) =====

    // Máy in đọc được trạng thái: Server TCP có IP (agent / HTTP: trình duyệt gửi, không đọc được trả lời)
    async Task<(string ip, int port)?> TcpPrinterAsync(PrintTarget? target)
    {
        var (printer, _) = await printers.ResolveAsync(target);
        return printer is { ViaAgent: false, Ip: { Length: > 0 } ip } ? (ip, printer.Port) : null;
    }

    public async Task<object> PrinterStatusAsync(PrintTarget? target)
    {
        if (await TcpPrinterAsync(target) is not var (ip, port)) return new { success = false, error = "Chỉ xem được tiến độ khi in qua Server TCP." };
        var (status, error) = await ZebraStatus.ReadAsync(ip, port);
        return status == null ? new { success = false, error }
            : new
            {
                success = true, status.Paused, status.PaperOut, status.HeadUp, status.RibbonOut, status.LabelWaiting,
                formats = status.Formats, remaining = status.Remaining
            };
    }

    // Dừng (~PP: máy in dừng sau tem đang in) / chạy tiếp (~PS)
    public async Task<string?> PrinterControlAsync(PrintTarget? target, bool pause)
    {
        if (await TcpPrinterAsync(target) is not var (ip, port)) return "Chỉ dừng / chạy tiếp được khi in qua Server TCP.";
        return await ZebraStatus.SendAsync(ip, port, pause ? ZebraStatus.Pause : ZebraStatus.Resume);
    }

    /// <summary>
    /// Huỷ lô đang in: dừng (~PP), chờ máy in dừng hẳn, đọc số tem còn lại → đã in = số bản − còn lại (còn format chưa xử lý = chưa in tem nào;
    /// không còn gì = đã in xong), huỷ (~JA xoá cả bộ đệm, máy in POP dùng riêng) rồi ~PS để máy in không kẹt ở trạng thái dừng.
    /// Log: Status Cancelled, Copies = số tem đã in thật, PrintError ghi "Huỷ: in x/n".
    /// </summary>
    public async Task<(int printed, int copies, string? error)> CancelAsync(int logId, PrintTarget? target, TimeSpan? settle = null)
    {
        string project = Operation;
        var log = await db.LabelPrintLogs.FirstOrDefaultAsync(l => l.Id == logId && l.Project == project);
        if (log == null) return (0, 0, "Không tìm thấy lần in.");
        if (log.Status == LabelPrintStatus.Cancelled) return (log.Copies, log.Copies, "Lần in này đã huỷ rồi.");
        if (await TcpPrinterAsync(target) is not var (ip, port)) return (0, log.Copies, "Chỉ huỷ được khi in qua Server TCP.");
        if (await ZebraStatus.SendAsync(ip, port, ZebraStatus.Pause) is { } pauseError) return (0, log.Copies, pauseError);
        await Task.Delay(settle ?? TimeSpan.FromMilliseconds(1500));
        var (status, statusError) = await ZebraStatus.ReadAsync(ip, port);
        if (status == null) return (0, log.Copies, statusError);
        int copies = log.Copies;
        int printed = status.Remaining > 0 ? Math.Max(copies - status.Remaining, 0) : status.Formats > 0 ? 0 : copies;
        string? error = await ZebraStatus.SendAsync(ip, port, ZebraStatus.CancelAll)
            ?? await ZebraStatus.SendAsync(ip, port, ZebraStatus.Resume);
        if (error != null) return (printed, copies, error);
        log.Status = LabelPrintStatus.Cancelled;
        log.PrintError = $"Huỷ: in {printed}/{copies}";
        log.Copies = printed;
        await db.SaveChangesAsync();
        return (printed, copies, null);
    }

    // ===== In khi mất kết nối server (02/12/2026, người dùng chốt) =====

    /// <summary>
    /// Mọi mẫu POP để trình duyệt lưu sẵn, in khi mất kết nối server: ZPL theo từng DPI máy in (đổi DPI trước rồi điền biến như lúc in thường,
    /// ^FXFIT căn theo giá trị thật), đã điền mọi giá trị lưu trong mẫu, chỉ còn {PO} / {WEEK_CODE} để trình duyệt điền.
    /// Mẫu còn biến không có giá trị: error (không in được khi mất kết nối, như lúc có mạng).
    /// </summary>
    public async Task<List<object>> OfflineTemplatesAsync()
    {
        string op = Operation;
        var templates = await db.LabelTemplates.AsNoTracking().Where(t => t.Operation == op).OrderBy(t => t.DefaultCode).ToListAsync();
        var list = new List<object>();
        foreach (var t in templates)
        {
            var vars = Variables(t, new Dictionary<string, string> { ["product_code"] = t.DefaultCode });
            var fixedValues = vars.Where(v => v.Source != SourceInput).Select(v => new LabelVariable { Key = v.Key, Value = v.Value }).ToList();
            string? error = vars.FirstOrDefault(v => v.Source != SourceInput && v.Value.Length == 0) is { } miss
                ? $"Biến {{{miss.Key}}} chưa có giá trị trong mẫu tem." : null;
            var byDpi = error != null ? null : ZplDpi.Supported
                .Select(d => (dpi: d, zpl: ZplDpi.Convert(t.ZplData, t.Dpi, d).zpl))
                .Where(x => x.zpl != null)
                .ToDictionary(x => x.dpi.ToString(CultureInfo.InvariantCulture), x => ZplVariables.Apply(x.zpl!, fixedValues, blankEmpty: true));
            list.Add(new
            {
                t.Id, t.DefaultCode, t.Type, t.Size, t.Dpi,
                version = PackageService.TemplateVersion(t),
                variables = vars,
                zplByDpi = byDpi,
                error
            });
        }
        return list;
    }

    /// <summary>
    /// Ghi log các lần in lúc mất kết nối (trình duyệt gửi khi có kết nối lại). Gửi lại (mất trả lời) không ghi đôi: bỏ dòng đã có cùng mẫu + mã NV + giờ in.
    /// Giờ in = giờ máy trạm. Mẫu đã sửa sau khi lưu trên máy: thêm "⚠ in bằng mẫu tem cũ" vào máy in. Trả số dòng ghi mới.
    /// </summary>
    public async Task<int> SyncOfflineAsync(List<PopOfflinePrint> items)
    {
        string project = Operation;
        int added = 0;
        foreach (var item in items)
        {
            var at = item.PrintedAt is DateTime t ? t.AddTicks(-(t.Ticks % TimeSpan.TicksPerSecond)) : ToastClock.Now;
            string employee = Truncate(SessionService.NormalizeEmployeeCode(item.EmployeeCode), 20)!;
            if (await db.LabelPrintLogs.AnyAsync(l => l.Project == project && l.TemplateId == item.TemplateId && l.EmployeeCode == employee && l.PrintedAt == at))
                continue;

            var template = await db.LabelTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == item.TemplateId);
            var values = (item.Values ?? []).ToDictionary(kv => kv.Key, kv => (kv.Value ?? "").Trim(), StringComparer.OrdinalIgnoreCase);
            var (_, name, _) = await CheckEmployeeAsync(employee);
            var notes = new List<string> { PackageService.OfflineTargetPrefix, item.PrintTarget ?? "" };
            if (template != null && item.Version != PackageService.TemplateVersion(template)) notes.Add($"{PackageService.OfflineCheckMark} in bằng mẫu tem cũ");
            if (item.Uncertain) notes.Add("không rõ đã in");
            db.LabelPrintLogs.Add(new LabelPrintLog
            {
                Project = project,
                WoName = string.IsNullOrWhiteSpace(item.Wo) ? null : Truncate(item.Wo.Trim(), 50),
                DefaultCode = template?.DefaultCode ?? Truncate(item.DefaultCode ?? "", 50)!,
                TemplateId = item.TemplateId,
                TemplateVersion = Truncate(item.Version ?? "", 50)!,
                DateCode = values.GetValueOrDefault(KeyWeek) is { Length: > 0 } w ? Truncate(w, 10) : null,
                Qty = int.TryParse(values.GetValueOrDefault(KeyCpQty), NumberStyles.None, CultureInfo.InvariantCulture, out int q) ? q : null,
                Po = values.GetValueOrDefault(KeyPo) is { Length: > 0 } p ? Truncate(p, MaxPoLength) : null,
                Copies = Math.Clamp(item.Copies, 1, MaxCopies),
                EmployeeCode = employee,
                EmployeeName = name,
                PrintTarget = Truncate(string.Join(" · ", notes.Where(x => x.Length > 0)), 200),
                Status = LabelPrintStatus.Printed,
                Values = values,
                PrintedAt = at
            });
            await db.SaveChangesAsync();
            added++;
        }
        return added;
    }

    // ===== Nhân viên =====

    public async Task<(string code, string? name, string? error)> CheckEmployeeAsync(string? code)
    {
        string employee = SessionService.NormalizeEmployeeCode(code);
        if (!SessionService.IsValidEmployeeCode(employee)) return (employee, null, "Mã nhân viên phải có dạng SVNxxxx (x là số), VD SVN0215.");
        var (info, listAvailable) = await employees.FindAsync(employee);
        if (info == null && listAvailable) return (employee, null, SessionService.UnknownEmployeeError);
        return (employee, info?.Name is { Length: > 0 } n ? n : null, null);
    }

    // ===== Tiện ích =====

    /// <summary>
    /// Mã tuần WWYY = Excel <c>WEEKNUM(ngày, 2)</c> (khách dùng hàm này, người dùng xác nhận 01/12/2026) + 2 số cuối năm của ngày:
    /// tuần bắt đầu thứ Hai, tuần 1 = tuần chứa 1/1 (có thể chỉ vài ngày), không lấn sang năm khác → 01..54.
    /// VD 30/11/2026 (thứ Hai) → 4926, 29/11/2026 → 4826. Trình duyệt tính giống hệt (pop.js weekCode).
    /// </summary>
    public static string WeekCode(DateTime date)
    {
        int jan1Offset = ((int)new DateTime(date.Year, 1, 1).DayOfWeek + 6) % 7; // thứ Hai = 0 … Chủ nhật = 6
        int week = (date.DayOfYear - 1 + jan1Offset) / 7 + 1;
        return week.ToString("D2", CultureInfo.InvariantCulture) + (date.Year % 100).ToString("D2", CultureInfo.InvariantCulture);
    }

    static bool IsWeekCode(string s) =>
        WeekRegex().IsMatch(s) && int.Parse(s[..2], CultureInfo.InvariantCulture) is >= 1 and <= 54;

    // Chỉ giữ biến có trong mẫu, giá trị đã trim
    static Dictionary<string, string> Clean(LabelTemplate.LabelTemplate template, Dictionary<string, string>? input)
    {
        var src = (input ?? []).ToDictionary(kv => kv.Key, kv => (kv.Value ?? "").Trim(), StringComparer.OrdinalIgnoreCase);
        return ZplVariables.ExtractKeys(template.ZplData)
            .ToDictionary(k => k, k => src.GetValueOrDefault(k) ?? "", StringComparer.OrdinalIgnoreCase);
    }

    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    static string? Truncate(string? s, int max) => s == null || s.Length <= max ? s : s[..max];
}

public class PopPrintRequest
{
    public int TemplateId { get; set; }
    public string? Wo { get; set; }
    public Dictionary<string, string>? Values { get; set; }
    public int Copies { get; set; } = 1;
    public PrintTarget? Printer { get; set; }
    public string? EmployeeCode { get; set; }
}

// 1 lần in lúc mất kết nối server (trình duyệt lưu trên máy, gửi khi có kết nối lại)
public class PopOfflinePrint
{
    public int TemplateId { get; set; }
    public string? DefaultCode { get; set; }
    // PackageService.TemplateVersion của mẫu đã lưu trên máy
    public string? Version { get; set; }
    public string? Wo { get; set; }
    public Dictionary<string, string>? Values { get; set; }
    public int Copies { get; set; } = 1;
    public string? EmployeeCode { get; set; }
    // Giờ máy trạm lúc in (giờ địa phương, không múi giờ)
    public DateTime? PrintedAt { get; set; }
    public string? PrintTarget { get; set; }
    // Gửi HTTP tới máy in quá giờ chờ: máy in có thể đã nhận
    public bool Uncertain { get; set; }
}

public class PopOfflineSyncRequest
{
    public List<PopOfflinePrint>? Items { get; set; }
}

public class PopReprintRequest
{
    public int Copies { get; set; } = 1;
    public PrintTarget? Printer { get; set; }
    public string? EmployeeCode { get; set; }
}

public sealed record PopPrintResult(bool Success, string? Error, int? LogId = null, PrintOutcome? Printed = null, string? Field = null);

public class PopResultRequest
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
}
