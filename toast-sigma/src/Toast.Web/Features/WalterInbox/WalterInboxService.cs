using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Toast.Web.Data;
using Toast.Web.Features.LabelPrint;
using Toast.Web.Features.LabelTemplate;
using Toast.Web.Features.Package;
using Toast.Web.Features.Printer;
using Toast.Web.Features.Station;

namespace Toast.Web.Features.WalterInbox;

// 1 biến trên màn Walter Inbox. Source: template (lưu trong mẫu) | wo | input (D/C, QTY, PO, Lot Code: người in nhập) | auto (Toast tự sinh:
// Carton ID, Pallet ID, QR) | manual (không có nguồn, nhập tay)
public sealed record WalterVariable(string Key, string Label, string Source, string Value, bool Optional);

/// <summary>
/// Màn Walter Inbox (/walter-inbox): in tem carton Flex bằng tay. Chọn mẫu tem (Công đoạn + Loại ở WalterInboxOptions), có hoặc không có WO:
/// nhập WO thì tự chọn mẫu theo mã sản phẩm của WO; không có WO thì đọc sản phẩm Viindoo theo mã của mẫu (default_code = Flex PN)
/// → biến: giá trị lưu trong mẫu > Viindoo (label-variables.json, biến riêng dự án) > người in nhập. ID duy nhất theo ngày (04/12/2026, người dùng chốt):
/// Carton ID C-{D/C}-{số trong ngày}, Pallet ID P-{D/C thùng đầu}-{số}, không phụ thuộc PO / tổng thùng; mỗi PO + mã SP 1 pallet đang mở, đủ số thùng / pallet
/// thì tự sang pallet mới. 1 lần In = n thùng (nhập số pcs thì tự chia thùng lẻ). ID đã cấp không cấp lại (in lỗi / huỷ thì bỏ). Lot = yyMM của D/C + số lô.
/// QR = JSON giá trị trên tem (khoá = mã biến, VD P_NUMBER). Mỗi thùng 1 dòng Toast_LabelPrintLog.
/// Không nhập KQSX, không ghi log dashboard, không dùng phiên (Toast_Session).
/// </summary>
public sealed partial class WalterInboxService(
    ToastDbContext db,
    WorkOrderReader workOrders,
    EmployeeDirectory employees,
    PackageService packages,
    PrinterLookup printerLookup,
    Viindoo.ViindooRpc viindoo,
    IOptionsMonitor<WalterInboxOptions> options,
    IOptionsMonitor<LabelVariablesOptions> variables,
    ILogger<WalterInboxService> logger)
{
    public const string KeyDc = "DC", KeyQty = "QTY", KeyPo = "PO", KeyLot = "LOT_ID", KeyCarton = "CARTON_ID", KeyPallet = "PALLET_ID", KeyQr = "QR";
    public const string SourceInput = "input", SourceAuto = "auto";
    // 1 lần bấm In: tối đa 200 thùng, mỗi thùng tối đa 10 bản
    public const int MaxCartons = 200, MaxCopies = 10, MaxCapacity = 9999;
    static readonly string[] InputKeys = [KeyDc, KeyQty, KeyPo, KeyLot];
    static readonly string[] AutoKeys = [KeyCarton, KeyPallet, KeyQr];
    static readonly string[] Holding = LabelPrintStatus.Holding;
    const int MaxAttempts = 20;
    const int MaxPoLength = 100;

    static readonly JsonSerializerOptions QrJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    [GeneratedRegex(@"^\d{6}$")]
    private static partial Regex DateCodeRegex();
    [GeneratedRegex(@"\{([A-Za-z_][A-Za-z0-9_]*)\}")]
    private static partial Regex PlaceholderRegex();
    [GeneratedRegex(@"\{SEQ\}", RegexOptions.IgnoreCase)]
    private static partial Regex SeqRegex();

    WalterInboxOptions Opt => options.CurrentValue;

    // ===== Mẫu tem =====

    // Mọi mẫu của dự án (Công đoạn + Loại), để chọn không cần WO
    public async Task<List<object>> TemplatesAsync()
    {
        string op = Opt.Operation, type = Opt.TemplateType;
        var rows = await db.LabelTemplates.AsNoTracking().Where(t => t.Operation == op && t.Type == type)
            .OrderBy(t => t.DefaultCode).Select(t => new { t.Id, t.DefaultCode, t.Type, t.Size, t.Dpi }).ToListAsync();
        return rows.Cast<object>().ToList();
    }

    public Task<LabelTemplate.LabelTemplate?> FindTemplateAsync(string code) => db.LabelTemplates.AsNoTracking()
        .FirstOrDefaultAsync(t => t.DefaultCode == code && t.Type == Opt.TemplateType && t.Operation == Opt.Operation);

    // ===== Mở WO =====

    // Đọc WO (Viindoo) + tự chọn mẫu theo mã sản phẩm. woData = dữ liệu WO để trình duyệt gửi lại khi chọn mẫu khác (ContextAsync)
    public async Task<object> OpenAsync(string? wo)
    {
        string name = SessionService.NormalizeWo(wo);
        if (name.Length == 0) return new { success = false, error = "Vui lòng nhập mã WO." };
        Dictionary<string, string>? info;
        string? error;
        try { (info, error) = await workOrders.ReadAsync(name, allowClosed: true); }
        catch (Exception ex) { return new { success = false, error = "Không đọc được WO trên Viindoo: " + ex.Message }; }
        if (info == null) return new { success = false, error };

        // Không hiện cảnh báo PO / Lot của đơn bán (WorkOrderReader): màn này PO, Lot Code nhập tay
        var woWarnings = new List<string>();
        if (info.GetValueOrDefault("requested_name") is { Length: > 0 } requested && !string.Equals(requested, info["name"], StringComparison.OrdinalIgnoreCase))
            woWarnings.Add($"WO {requested} đã tách backorder, đang dùng lệnh {info["name"]}.");
        if (info.GetValueOrDefault("state") is "done" or "cancel")
            woWarnings.Insert(0, $"Lệnh {info["name"]} {(info["state"] == "done" ? "đã hoàn thành" : "đã huỷ")}.");

        var woData = info.Where(kv => kv.Key != WorkOrderReader.WarningsKey).ToDictionary(kv => kv.Key, kv => kv.Value);
        string code = (info.GetValueOrDefault("product_code") ?? "").Trim();
        var template = code.Length == 0 ? null : await FindTemplateAsync(code);
        string? problem = template != null ? null
            : $"Chưa có mẫu tem cho mã sản phẩm {code}. Vào Quản trị → Mẫu tem, thêm mẫu có Mã sản phẩm = {code}, Loại tem = {Opt.TemplateType}, Công đoạn = {Opt.Operation}. Hoặc chọn mẫu khác ở danh sách.";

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
                saleOrder = info.GetValueOrDefault("sale_order") ?? "",
                customerPartNumber = (info.GetValueOrDefault("customer_part_number") ?? "").Trim(),
                qtyPerCode = info.GetValueOrDefault("qty_per_code") ?? ""
            },
            woData,
            woWarnings,
            // PO đã in gần nhất với WO này: mở lại WO thì tự điền PO
            lastPo = code.Length == 0 ? null : await db.LabelPrintLogs.AsNoTracking()
                .Where(l => l.Project == Opt.Operation && l.LabelPalletId != null && l.DefaultCode == code && l.WoName == (string)info["name"])
                .OrderByDescending(l => l.Id).Select(l => l.Po).FirstOrDefaultAsync(),
            problem,
            context = template == null ? null : await BuildContextAsync(template, woData, [])
        };
    }

    // ===== Chọn mẫu (có / không có WO) =====

    // wo = woData của OpenAsync (null = không theo WO: đọc sản phẩm Viindoo theo mã của mẫu)
    public async Task<object> ContextAsync(int templateId, Dictionary<string, string>? wo)
    {
        var template = await db.LabelTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == templateId);
        if (template == null || template.Operation != Opt.Operation) return new { success = false, error = "Không tìm thấy mẫu tem." };
        var warnings = new List<string>();
        Dictionary<string, string> info;
        if (wo is { Count: > 0 })
        {
            info = wo;
            string woCode = (wo.GetValueOrDefault("product_code") ?? "").Trim();
            if (!string.Equals(woCode, template.DefaultCode, StringComparison.OrdinalIgnoreCase))
                warnings.Add($"Mẫu tem {template.DefaultCode} khác sản phẩm của WO ({woCode}). Kiểm tra lại trước khi in.");
        }
        else info = await ProductInfoAsync(template.DefaultCode, warnings);
        return await BuildContextAsync(template, info, warnings);
    }

    // Không có WO: sản phẩm Viindoo theo đúng mã của mẫu (chỉ đọc, limit 2): tên, x_custcode, x_quantity_per_code.
    // Đọc lỗi thì để trống cho nhập tay
    async Task<Dictionary<string, string>> ProductInfoAsync(string code, List<string> warnings)
    {
        var info = new Dictionary<string, string> { ["product_code"] = code };
        string? warning = null;
        try
        {
            var (product, error) = await viindoo.FindProductByCodeAsync(code);
            if (product == null) warning = error;
            else
            {
                info["product_id"] = product.ProductId.ToString(CultureInfo.InvariantCulture);
                info["product_name"] = product.Name;
                info["customer_part_number"] = product.CustomerPartNumber;
                info["qty_per_code"] = product.QtyPerCode?.ToString(CultureInfo.InvariantCulture) ?? "";
            }
        }
        catch (Exception ex) { warning = "Không đọc được Viindoo: " + ex.Message; }
        if (warning != null) warnings.Add(warning + " Nhập tay các giá trị còn trống.");
        return info;
    }

    async Task<object> BuildContextAsync(LabelTemplate.LabelTemplate template, Dictionary<string, string> info, List<string> warnings) => new
    {
        success = true,
        template = new { template.Id, template.DefaultCode, template.Type, template.Operation, template.Size, template.Dpi, template.ZplData },
        product = new
        {
            code = info.GetValueOrDefault("product_code") ?? template.DefaultCode,
            name = info.GetValueOrDefault("product_name") ?? "",
            customerPartNumber = (info.GetValueOrDefault("customer_part_number") ?? "").Trim(),
            qtyPerCode = info.GetValueOrDefault("qty_per_code") ?? ""
        },
        variables = Variables(template, info),
        warnings,
        recent = await RecentAsync(template.DefaultCode)
    };

    List<WalterVariable> Variables(LabelTemplate.LabelTemplate template, Dictionary<string, string> info)
    {
        var list = new List<WalterVariable>();
        foreach (var v in LabelVariableResolver.Resolve(template, variables.CurrentValue, new LabelContext(info)))
        {
            string source = v.Source, value = v.Value.Trim();
            // Lot Code hiện ở card Thông tin in, luôn = mã tuần WWYY của D/C (04/12/2026), giá trị lưu trong mẫu bỏ qua
            if (Same(v.Key, KeyLot)) source = SourceInput;
            else if (Is(AutoKeys, v.Key)) (source, value) = (SourceAuto, "");
            else if (source != LabelVariableResolver.SourceTemplate)
            {
                if (Is(InputKeys, v.Key))
                {
                    source = SourceInput;
                    if (Same(v.Key, KeyDc) && value.Length == 0) value = ToastClock.Now.ToString("yyMMdd", CultureInfo.InvariantCulture);
                }
                else if (value.Length == 0) source = LabelVariableResolver.SourceManual;
            }
            list.Add(new WalterVariable(v.Key, v.Label, source, value, v.Optional));
        }
        return list;
    }

    // ===== PO: pallet đang mở + gợi ý =====

    Task<LabelPallet?> OpenPalletAsync(string code, string po, bool tracked)
    {
        string project = Opt.Operation;
        var q = db.LabelPallets.Where(p => p.Project == project && p.DefaultCode == code && p.Po == po && p.ClosedAt == null);
        return (tracked ? q : q.AsNoTracking()).FirstOrDefaultAsync();
    }

    static object PalletInfo(LabelPallet p) => new { p.Id, p.PalletId, p.Cartons, p.Capacity, p.DateCode, p.CreatedAt, p.CreatedBy };

    /// <summary>
    /// Thông tin PO + mã SP cho màn in: pallet đang mở (Pallet ID, số thùng / sức chứa), số thùng / pallet và số lô lần trước (tự điền),
    /// số thùng / pcs đã in, số pallet.
    /// </summary>
    public async Task<object> PoAsync(string? code, string? po)
    {
        code = (code ?? "").Trim();
        po = (po ?? "").Trim();
        if (code.Length == 0 || po.Length == 0) return new { success = false, error = "Thiếu mã sản phẩm hoặc PO." };
        return new { success = true, info = await PoInfoAsync(code, po) };
    }

    async Task<object> PoInfoAsync(string code, string po)
    {
        string project = Opt.Operation;
        var holding = Holding;
        var open = await OpenPalletAsync(code, po, tracked: false);
        var cartons = db.LabelPrintLogs.AsNoTracking().Where(l => l.Project == project && l.LabelPalletId != null && l.ReprintOfId == null
            && l.DefaultCode == code && l.Po == po);
        string? lastLot = await cartons.OrderByDescending(l => l.Id).Select(l => l.LotCode).FirstOrDefaultAsync();
        var printed = cartons.Where(l => holding.Contains(l.Status));
        var pallets = db.LabelPallets.AsNoTracking().Where(p => p.Project == project && p.DefaultCode == code);
        // Số thùng / pallet: pallet đang mở > pallet gần nhất của PO > pallet gần nhất của sản phẩm
        int? capacity = open?.Capacity
            ?? await pallets.Where(p => p.Po == po).OrderByDescending(p => p.Id).Select(p => (int?)p.Capacity).FirstOrDefaultAsync()
            ?? await pallets.OrderByDescending(p => p.Id).Select(p => (int?)p.Capacity).FirstOrDefaultAsync();
        return new
        {
            po, code, pallet = open == null ? null : PalletInfo(open), capacity, lot = lastLot, lotCode = lastLot,
            printed = await printed.CountAsync(), printedPcs = await printed.SumAsync(l => l.Qty ?? 0),
            pallets = await pallets.CountAsync(p => p.Po == po && p.Cartons > 0)
        };
    }

    /// <summary>
    /// Bấm "Pallet mới": chốt pallet đang mở của PO (dù chưa đủ thùng), thùng in sau sang pallet mới. Pallet chưa có thùng nào thì không chốt.
    /// </summary>
    public async Task<object> ClosePalletAsync(WalterInboxPalletRequest req)
    {
        var (employee, _, employeeError) = await CheckEmployeeAsync(req.EmployeeCode);
        if (employeeError != null) return new { success = false, error = employeeError, field = "employee" };
        string code = (req.Code ?? "").Trim(), po = (req.Po ?? "").Trim();
        if (code.Length == 0 || po.Length == 0) return new { success = false, error = "Thiếu mã sản phẩm hoặc PO." };
        var open = await OpenPalletAsync(code, po, tracked: true);
        if (open == null) return new { success = false, error = $"PO {po} chưa có pallet đang mở: lần In tới tự tạo pallet mới." };
        if (req.PalletId != null && req.PalletId != open.PalletId)
            return new { success = false, error = $"Pallet đang mở đã đổi thành {open.PalletId} (máy khác vừa in). Xem lại rồi bấm lần nữa." };
        if (open.Cartons == 0) return new { success = false, error = $"Pallet {open.PalletId} chưa có thùng nào." };
        open.ClosedAt = ToastClock.Now;
        open.ClosedBy = employee;
        open.Version++;
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { return new { success = false, error = "Pallet vừa có thùng mới (máy khác đang in). Bấm lần nữa." }; }
        return new { success = true, closed = open.PalletId, cartons = open.Cartons, info = await PoInfoAsync(code, po) };
    }

    // ===== Tự sinh Carton ID / Pallet ID / Lot / QR =====

    const string SeqMark = "{SEQ}";
    int SeqDigits => Math.Clamp(Opt.SeqDigits, 1, 9);
    int MaxSeq => (int)Math.Pow(10, SeqDigits) - 1;

    // Tiền tố của ID = mẫu đã điền D/C + biến trên tem, giữ nguyên {SEQ} (VD "C-261204-{SEQ}") = khoá bộ đếm: D/C khác là đếm lại từ 1
    (string? prefix, string? error) PrefixOf(string format, Dictionary<string, string> values, string dc)
    {
        if (SeqRegex().Matches(format).Count != 1) return (null, $"Mẫu ID {format} phải có đúng 1 lần {SeqMark} (cấu hình WalterInbox).");
        string prefix = FormatId(format, values, new() { ["DC"] = dc, ["SEQ"] = SeqMark });
        if (prefix.Length == 0) return (null, $"Không tạo được ID theo mẫu {format} (thiếu giá trị).");
        if (prefix.Length - SeqMark.Length + SeqDigits > 100) return (null, $"ID theo mẫu {format} dài quá 100 ký tự.");
        return (prefix, null);
    }

    string IdOf(string prefix, int seq) => prefix.Replace(SeqMark, seq.ToString("D" + SeqDigits, CultureInfo.InvariantCulture));

    Task<int> LastSeqAsync(string prefix)
    {
        string project = Opt.Operation;
        return db.LabelCounters.AsNoTracking().Where(c => c.Project == project && c.Prefix == prefix).Select(c => c.Last).FirstOrDefaultAsync();
    }

    async Task<LabelCounter> CounterAsync(string prefix, Dictionary<string, LabelCounter> cache)
    {
        if (cache.TryGetValue(prefix, out var cached)) return cached;
        string project = Opt.Operation;
        var counter = await db.LabelCounters.FirstOrDefaultAsync(c => c.Project == project && c.Prefix == prefix);
        if (counter == null)
        {
            counter = new LabelCounter { Project = project, Prefix = prefix };
            db.LabelCounters.Add(counter);
        }
        return cache[prefix] = counter;
    }

    /// <summary>
    /// Lot Code = mã tuần WWYY của D/C (04/12/2026, người dùng chốt: khoá cứng theo D/C, không nhập tay). Cách tính giống POP
    /// (Excel WEEKNUM(ngày, 2): tuần bắt đầu thứ Hai, tuần 1 = tuần chứa 1/1, 01..54), VD D/C 261204 → 4926. dc phải đúng dạng yyMMdd.
    /// </summary>
    public static string LotOf(string dc) =>
        Pop.PopService.WeekCode(DateTime.ParseExact(dc, "yyMMdd", CultureInfo.InvariantCulture));

    // Pallet đang mở còn nhận thùng D/C này: chưa đủ sức chứa, và pallet trống (thùng đầu bị huỷ) thì phải cùng D/C (ngày nằm trong Pallet ID)
    static bool Accepts(LabelPallet p, int capacity, string dc) => p.Cartons < capacity && (p.Cartons > 0 || p.DateCode == dc);

    // Xem trước: Carton ID / Pallet ID dự kiến của thùng kế tiếp (số thật cấp lúc in), Lot đủ, QTY thùng đầu, QR
    public async Task<object> GenerateAsync(int templateId, Dictionary<string, string>? input, int? capacity, int? pcs)
    {
        var template = await db.LabelTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == templateId);
        if (template == null) return new { success = false, error = "Không tìm thấy mẫu tem." };
        var values = Clean(template, input);
        string po = values.GetValueOrDefault(KeyPo) ?? "", dc = values.GetValueOrDefault(KeyDc) ?? ToastClock.Now.ToString("yyMMdd", CultureInfo.InvariantCulture);
        string carton = "", pallet = "";
        if (IsDateCode(dc))
        {
            if (values.ContainsKey(KeyLot)) values[KeyLot] = LotOf(dc);
            if (pcs is > 0 && int.TryParse(values.GetValueOrDefault(KeyQty), NumberStyles.None, CultureInfo.InvariantCulture, out int qty) && qty > 0)
                values[KeyQty] = Math.Min(qty, pcs.Value).ToString(CultureInfo.InvariantCulture);
            if (PrefixOf(Opt.CartonIdFormat, values, dc).prefix is { } cartonPrefix && await LastSeqAsync(cartonPrefix) is var last && last < MaxSeq)
                carton = IdOf(cartonPrefix, last + 1);
            if (po.Length > 0)
            {
                var open = await OpenPalletAsync(template.DefaultCode, po, tracked: false);
                if (open != null && Accepts(open, capacity is > 0 ? capacity.Value : open.Capacity, dc)) pallet = open.PalletId;
                else if (PrefixOf(Opt.PalletIdFormat, values, dc).prefix is { } palletPrefix && await LastSeqAsync(palletPrefix) is var lastPallet && lastPallet < MaxSeq)
                    pallet = IdOf(palletPrefix, lastPallet + 1);
            }
        }
        Complete(values, carton, pallet);
        return new { success = true, values = AutoKeys.Append(KeyQty).Append(KeyLot).Where(values.ContainsKey).ToDictionary(k => k, k => values[k]) };
    }

    // Chỉ giữ biến có trong mẫu, giá trị đã trim; Carton ID / Pallet ID / QR luôn tự sinh (bỏ giá trị trình duyệt gửi)
    static Dictionary<string, string> Clean(LabelTemplate.LabelTemplate template, Dictionary<string, string>? input)
    {
        var src = (input ?? []).ToDictionary(kv => kv.Key, kv => (kv.Value ?? "").Trim(), StringComparer.OrdinalIgnoreCase);
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string key in ZplVariables.ExtractKeys(template.ZplData))
            values[key] = Is(AutoKeys, key) ? "" : src.GetValueOrDefault(key) ?? "";
        return values;
    }

    // Điền Carton ID / Pallet ID, rồi QR = JSON mọi giá trị khác theo thứ tự trên tem, khoá = mã biến trong mẫu (VD "P_NUMBER", "CARTON_ID").
    // 04/12/2026 người dùng chốt quay lại khoá mã biến (03/12 từng dùng tên hiển thị "Flex PN")
    static void Complete(Dictionary<string, string> values, string cartonId, string palletId)
    {
        if (values.ContainsKey(KeyCarton)) values[KeyCarton] = cartonId;
        if (values.ContainsKey(KeyPallet)) values[KeyPallet] = palletId;
        if (!values.ContainsKey(KeyQr)) return;
        var data = values.Where(kv => !Same(kv.Key, KeyQr)).ToDictionary(kv => kv.Key, kv => kv.Value);
        values[KeyQr] = JsonSerializer.Serialize(data, QrJson);
    }

    // {KEY} trong mẫu ID: giá trị riêng của ID (special) > giá trị biến trên tem. Thiếu giá trị nào thì ID trống
    static string FormatId(string format, Dictionary<string, string> values, Dictionary<string, string> special)
    {
        bool missing = false;
        string id = PlaceholderRegex().Replace(format, m =>
        {
            string key = m.Groups[1].Value;
            string v = special.TryGetValue(key.ToUpperInvariant(), out string? s) ? s
                : Is(AutoKeys, key) ? "" : values.GetValueOrDefault(key) ?? "";
            if (v.Length == 0) missing = true;
            return v;
        });
        return missing ? "" : id;
    }

    // ===== In =====

    public sealed record PrintResult(bool Success, string? Error, List<int>? LogIds = null, List<string>? CartonIds = null, PrintOutcome? Printed = null,
        string? Field = null, object? Po = null, int? LogId = null, List<int?>? Qtys = null, List<string>? PalletIds = null);

    /// <summary>
    /// 1 lần In = n thùng (04/12/2026, người dùng chốt): nhập số pcs thì tự chia n = ⌈pcs / QTY⌉ thùng, thùng cuối lẻ (6400 / 2000 = 3 × 2000 + 1 × 400);
    /// không thì n thùng đủ QTY. Mỗi thùng 1 Carton ID mới (số kế tiếp trong ngày của D/C), vào pallet đang mở của PO, đủ thì tự sang pallet mới.
    /// </summary>
    public async Task<PrintResult> PrintAsync(WalterInboxPrintRequest req)
    {
        if (req.Copies < 1 || req.Copies > MaxCopies) return new(false, $"Số bản mỗi thùng phải từ 1 đến {MaxCopies}.", Field: "copies");
        var (employee, employeeName, employeeError) = await CheckEmployeeAsync(req.EmployeeCode);
        if (employeeError != null) return new(false, employeeError, Field: "employee");

        var template = await db.LabelTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.TemplateId);
        if (template == null) return new(false, "Không tìm thấy mẫu tem.");
        if (template.Operation != Opt.Operation) return new(false, $"Mẫu tem {template.DefaultCode} không thuộc công đoạn {Opt.Operation}.");

        var input = Clean(template, req.Values);
        if (!input.ContainsKey(KeyPo)) return new(false, "Mẫu tem chưa có biến {PO}: cần PO để chia pallet theo PO.");
        string dc = input.GetValueOrDefault(KeyDc) ?? ToastClock.Now.ToString("yyMMdd", CultureInfo.InvariantCulture);
        if (!IsDateCode(dc)) return new(false, "D/C phải là ngày dạng YYMMDD, VD 261112.", Field: KeyDc);
        int? qty = null;
        if (input.TryGetValue(KeyQty, out string? qtyText))
        {
            if (!int.TryParse(qtyText, NumberStyles.None, CultureInfo.InvariantCulture, out int q) || q <= 0) return new(false, "QTY / thùng phải là số nguyên lớn hơn 0.", Field: KeyQty);
            qty = q;
        }
        string po = input[KeyPo];
        if (po.Length == 0) return new(false, "Nhập PO.", Field: KeyPo);
        if (po.Length > MaxPoLength) return new(false, $"PO tối đa {MaxPoLength} ký tự.", Field: KeyPo);
        string? lot = null;
        if (input.ContainsKey(KeyLot))
        {
            lot = LotOf(dc);
            input[KeyLot] = lot;
        }
        if (req.CartonsPerPallet is not { } capacity || capacity < 1 || capacity > MaxCapacity)
            return new(false, $"Số thùng / pallet phải từ 1 đến {MaxCapacity}.", Field: "PER_PALLET");

        // QTY từng thùng
        List<int?> qtys;
        if (req.Pcs is { } pcs)
        {
            if (qty == null) return new(false, "Mẫu tem không có QTY: in theo số thùng.", Field: "pcs");
            if (pcs < 1) return new(false, "Số pcs phải lớn hơn 0.", Field: "pcs");
            long n = ((long)pcs + qty.Value - 1) / qty.Value;
            if (n > MaxCartons) return new(false, $"{pcs} pcs = {n} thùng: mỗi lần In tối đa {MaxCartons} thùng.", Field: "pcs");
            qtys = Enumerable.Range(0, (int)n).Select(i => (int?)(i < n - 1 ? qty.Value : pcs - (int)(n - 1) * qty.Value)).ToList();
        }
        else
        {
            if (req.Cartons < 1 || req.Cartons > MaxCartons) return new(false, $"Số thùng mỗi lần in phải từ 1 đến {MaxCartons}.", Field: "cartons");
            qtys = Enumerable.Repeat(qty, req.Cartons).ToList();
        }

        var (cartonPrefix, cartonError) = PrefixOf(Opt.CartonIdFormat, input, dc);
        if (cartonPrefix == null) return new(false, cartonError);
        var (palletPrefix, palletError) = PrefixOf(Opt.PalletIdFormat, input, dc);
        if (palletPrefix == null) return new(false, palletError);
        // Walter Inbox: mọi biến bắt buộc có giá trị (kể cả biến khai báo Optional). Kiểm trước khi cấp số để thiếu biến không làm mất số
        var check = new Dictionary<string, string>(input, StringComparer.OrdinalIgnoreCase);
        Complete(check, IdOf(cartonPrefix, 1), IdOf(palletPrefix, 1));
        if (LabelVariableResolver.Fill(template.ZplData, check, out _, NoOptional) is { } fillError) return new(false, fillError);

        string? wo = string.IsNullOrWhiteSpace(req.Wo) ? null : Truncate(req.Wo.Trim(), 50);
        var (rows, labels, allocError, allocField) = await AllocateAsync(template, input, qtys, po, dc, lot, capacity, cartonPrefix, palletPrefix, wo, employee, employeeName, req.Copies);
        if (rows == null) return new(false, allocError, Field: allocField, Po: await PoInfoAsync(template.DefaultCode, po));

        var printed = await packages.PrintManyAsync(template, labels, req.Printer, req.Copies);
        string? target = Truncate(printed.Target ?? printed.PrinterName, 200);
        var ids = rows.Select(r => r.Id).ToList();
        if (!printed.Ok && printed.Agent == null)
        {
            // Server TCP lỗi: chưa in thùng nào → bỏ các ID vừa cấp (không cấp lại), trả chỗ trên pallet
            string error = printed.Error ?? "Không in được.";
            await ReleaseAsync(ids, LabelPrintStatus.Error, error, target);
            return new(false, error + " (các Carton ID vừa cấp đã huỷ, lần In sau cấp ID mới)", Po: await PoInfoAsync(template.DefaultCode, po));
        }
        foreach (var r in rows)
        {
            r.PrintTarget = target;
            r.Status = printed.Agent != null ? LabelPrintStatus.Pending : LabelPrintStatus.Printed;
        }
        await db.SaveChangesAsync();
        return new(true, null, ids, rows.Select(r => r.CartonId ?? "").ToList(), printed, Po: await PoInfoAsync(template.DefaultCode, po),
            Qtys: rows.Select(r => r.Qty).ToList(), PalletIds: rows.Select(r => r.PalletId ?? "").Distinct().ToList());
    }

    static readonly HashSet<string> NoOptional = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Cấp ID + xếp pallet cho n thùng, ghi n dòng log (Pending) trong 1 transaction. An toàn khi nhiều máy / nhiều PO in cùng lúc:
    /// bộ đếm (Last) và pallet (Version) là concurrency token → máy lưu sau bị lỗi, đọc lại và thử lại; DB còn chặn bằng unique Carton ID, Pallet ID,
    /// 1 pallet đang mở / PO. Bước 1 lưu bộ đếm + chốt pallet cũ, bước 2 thêm pallet mới + thùng (pallet mới luôn thêm sau khi pallet cũ đã chốt).
    /// </summary>
    async Task<(List<LabelPrintLog>? rows, List<Dictionary<string, string>> labels, string? error, string? field)> AllocateAsync(
        LabelTemplate.LabelTemplate template, Dictionary<string, string> input, List<int?> qtys, string po, string dc, string? lot, int capacity,
        string cartonPrefix, string palletPrefix, string? wo, string employee, string? employeeName, int copies)
    {
        string project = Opt.Operation, code = template.DefaultCode;
        int n = qtys.Count;
        for (int attempt = 0; attempt < MaxAttempts; attempt++)
        {
            if (attempt > 0) await Task.Delay(Random.Shared.Next(10, 60) * Math.Min(attempt, 5));
            db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync();
            try
            {
                var now = ToastClock.Now;
                var counters = new Dictionary<string, LabelCounter>();
                var open = await OpenPalletAsync(code, po, tracked: true);
                if (open != null)
                {
                    if (open.Capacity != capacity)
                    {
                        if (open.Cartons > capacity)
                            return (null, [], $"Pallet {open.PalletId} đang có {open.Cartons} thùng: không giảm số thùng / pallet xuống {capacity} được (bấm Pallet mới để chốt pallet này).", "PER_PALLET");
                        open.Capacity = capacity;
                    }
                    open.Version++;
                }
                var cartonCounter = await CounterAsync(cartonPrefix, counters);
                if (cartonCounter.Last + n > MaxSeq)
                    return (null, [], $"Hết số Carton ID của D/C {dc} (đã cấp {cartonCounter.Last}, tối đa {MaxSeq} / ngày).", null);
                int start = cartonCounter.Last + 1;
                cartonCounter.Last += n;
                cartonCounter.UpdatedAt = now;

                var created = new List<LabelPallet>();
                var onPallet = new List<LabelPallet>(n);
                var current = open;
                for (int i = 0; i < n; i++)
                {
                    if (current == null || !Accepts(current, capacity, dc))
                    {
                        if (current != null)
                        {
                            current.ClosedAt = now;
                            current.ClosedBy = current.Cartons == 0 ? LabelPallet.ClosedEmpty : LabelPallet.ClosedFull;
                        }
                        var palletCounter = await CounterAsync(palletPrefix, counters);
                        if (palletCounter.Last >= MaxSeq) return (null, [], $"Hết số Pallet ID của D/C {dc} (tối đa {MaxSeq} / ngày).", null);
                        palletCounter.Last++;
                        palletCounter.UpdatedAt = now;
                        current = new LabelPallet
                        {
                            Project = project, PalletId = IdOf(palletPrefix, palletCounter.Last), Po = po, DefaultCode = code, Capacity = capacity,
                            DateCode = dc, WoName = wo, CreatedBy = employee, CreatedAt = now, Version = 1
                        };
                        created.Add(current);
                    }
                    current.Cartons++;
                    onPallet.Add(current);
                }
                // Pallet cuối đầy đúng sức chứa vẫn để mở: thùng huỷ ngay sau đó trả chỗ lại được; lần In sau thấy đủ thì tự chốt
                await db.SaveChangesAsync();

                db.LabelPallets.AddRange(created);
                var rows = new List<LabelPrintLog>(n);
                var labels = new List<Dictionary<string, string>>(n);
                for (int i = 0; i < n; i++)
                {
                    var values = new Dictionary<string, string>(input, StringComparer.OrdinalIgnoreCase);
                    if (qtys[i] is { } q && values.ContainsKey(KeyQty)) values[KeyQty] = q.ToString(CultureInfo.InvariantCulture);
                    string cartonId = IdOf(cartonPrefix, start + i), palletId = onPallet[i].PalletId;
                    Complete(values, cartonId, palletId);
                    labels.Add(values);
                    rows.Add(new LabelPrintLog
                    {
                        Project = project, WoName = wo, DefaultCode = code, TemplateId = template.Id, TemplateVersion = PackageService.TemplateVersion(template),
                        DateCode = dc, LabelPallet = onPallet[i], CartonId = cartonId, PalletId = palletId, LotCode = lot, Qty = qtys[i], Po = po,
                        Copies = copies, EmployeeCode = employee, EmployeeName = employeeName, Values = values, PrintedAt = now, Status = LabelPrintStatus.Pending
                    });
                }
                db.LabelPrintLogs.AddRange(rows);
                await db.SaveChangesAsync();
                await tx.CommitAsync();
                return (rows, labels, null, null);
            }
            catch (DbUpdateException ex)
            {
                logger.LogInformation("Walter Inbox: cấp số PO {Po} lần {Attempt} bị trùng / tranh chấp, thử lại: {Error}", po, attempt + 1, ex.InnerException?.Message ?? ex.Message);
            }
        }
        return (null, [], "Không cấp được Carton ID (nhiều máy in cùng lúc), bấm In lần nữa.", null);
    }

    /// <summary>
    /// Thùng chưa in (Server TCP lỗi, agent / HTTP báo lỗi, huỷ lô): đổi trạng thái (Error / Cancelled), ID **bỏ, không cấp lại** (04/12/2026, người dùng chốt),
    /// trả chỗ trên pallet. Pallet đang mở thành trống mà pallet trước của PO vừa tự chốt vì đủ thùng (nay thiếu do thùng huỷ) → bỏ pallet trống,
    /// mở lại pallet trước để thùng in sau lấp vào.
    /// </summary>
    async Task ReleaseAsync(IReadOnlyCollection<int> ids, string status, string error, string? target = null)
    {
        string project = Opt.Operation;
        var holding = Holding;
        var keys = new List<(string Po, string Code)>();
        for (int attempt = 0; attempt < MaxAttempts; attempt++)
        {
            db.ChangeTracker.Clear();
            var rows = await db.LabelPrintLogs.Where(l => ids.Contains(l.Id) && l.Project == project && l.ReprintOfId == null && holding.Contains(l.Status)).ToListAsync();
            if (rows.Count == 0) return;
            var palletIds = rows.Where(r => r.LabelPalletId != null).Select(r => r.LabelPalletId!.Value).Distinct().ToList();
            var pallets = await db.LabelPallets.Where(p => palletIds.Contains(p.Id)).ToListAsync();
            foreach (var r in rows)
            {
                r.Status = status;
                r.PrintError = Truncate(error, 500);
                if (target != null) r.PrintTarget = target;
            }
            foreach (var p in pallets)
            {
                p.Cartons = Math.Max(0, p.Cartons - rows.Count(r => r.LabelPalletId == p.Id));
                p.Version++;
            }
            try
            {
                await db.SaveChangesAsync();
                keys = pallets.Select(p => (p.Po, p.DefaultCode)).Distinct().ToList();
                break;
            }
            catch (DbUpdateConcurrencyException) { await Task.Delay(Random.Shared.Next(10, 60)); }
        }
        foreach (var (po, code) in keys) await TidyAsync(po, code);
    }

    async Task TidyAsync(string po, string code)
    {
        db.ChangeTracker.Clear();
        string project = Opt.Operation;
        var open = await OpenPalletAsync(code, po, tracked: true);
        if (open == null || open.Cartons > 0) return;
        var prev = await db.LabelPallets.Where(p => p.Project == project && p.DefaultCode == code && p.Po == po && p.ClosedAt != null && p.Id < open.Id)
            .OrderByDescending(p => p.Id).FirstOrDefaultAsync();
        if (prev == null || prev.ClosedBy != LabelPallet.ClosedFull || prev.Cartons >= prev.Capacity) return;
        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            open.ClosedAt = ToastClock.Now;
            open.ClosedBy = LabelPallet.ClosedEmpty;
            open.Version++;
            await db.SaveChangesAsync();
            prev.ClosedAt = null;
            prev.ClosedBy = null;
            prev.Version++;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (DbUpdateException ex)
        {
            // Máy khác vừa in vào pallet trống: giữ nguyên
            logger.LogInformation("Walter Inbox: không mở lại pallet {Pallet}: {Error}", prev.PalletId, ex.InnerException?.Message ?? ex.Message);
        }
    }

    // In lại đúng thùng đã in (cùng Carton ID / Pallet ID / giá trị đã lưu) bằng mẫu tem hiện tại, ghi 1 dòng log (ReprintOfId).
    // Không hỏi lý do (03/12/2026, người dùng chốt: thêm thao tác; cột Reason giữ, để trống)
    // admin != null: in lại từ màn admin (/admin/walter-inbox), người in = tài khoản admin (không cần mã NV)
    public async Task<PrintResult> ReprintAsync(int id, WalterInboxReprintRequest req, string? admin = null)
    {
        if (req.Copies < 1 || req.Copies > MaxCopies) return new(false, $"Số bản phải từ 1 đến {MaxCopies}.");
        string employee;
        string? employeeName;
        if (admin != null)
        {
            employee = AdminEmployee;
            employeeName = Truncate("Admin " + admin, 200);
        }
        else
        {
            (employee, employeeName, var employeeError) = await CheckEmployeeAsync(req.EmployeeCode);
            if (employeeError != null) return new(false, employeeError, Field: "employee");
        }

        var (source, template, values, error) = await ReprintSourceAsync(id);
        if (error != null) return new(false, error);
        string project = Opt.Operation;

        var printed = await packages.PrintManyAsync(template, [values], req.Printer, req.Copies);
        if (!printed.Ok && printed.Agent == null) return new(false, printed.Error ?? "Không in được.");
        var row = new LabelPrintLog
        {
            Project = project, WoName = source.WoName, DefaultCode = source.DefaultCode, TemplateId = template.Id, TemplateVersion = PackageService.TemplateVersion(template),
            DateCode = source.DateCode, BatchId = source.BatchId, CartonSeq = source.CartonSeq, PalletSeq = source.PalletSeq, LabelPalletId = source.LabelPalletId, CartonId = source.CartonId,
            PalletId = source.PalletId, LotCode = source.LotCode, Qty = source.Qty, Po = source.Po, Copies = req.Copies, EmployeeCode = employee,
            EmployeeName = employeeName, Values = values, PrintedAt = ToastClock.Now, ReprintOfId = source.Id,
            PrintTarget = Truncate(printed.Target ?? printed.PrinterName, 200),
            Status = printed.Agent != null ? LabelPrintStatus.Pending : LabelPrintStatus.Printed
        };
        db.LabelPrintLogs.Add(row);
        await db.SaveChangesAsync();
        return new(true, null, [row.Id], [row.CartonId ?? ""], printed, LogId: row.Id);
    }

    // Mã NV ghi vào log khi in lại từ màn admin (tên = "Admin <tài khoản>")
    public const string AdminEmployee = "Admin";

    // Thùng gốc + mẫu tem hiện tại + giá trị đã lưu (đã kiểm điền đủ biến) để in lại; lỗi = không in lại được
    async Task<(LabelPrintLog source, LabelTemplate.LabelTemplate template, Dictionary<string, string> values, string? error)> ReprintSourceAsync(int id)
    {
        string project = Opt.Operation;
        var source = await db.LabelPrintLogs.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id && l.Project == project);
        if (source == null) return (null!, null!, null!, "Không tìm thấy lần in.");
        if (source.ReprintOfId is { } originalId)
            source = await db.LabelPrintLogs.AsNoTracking().FirstOrDefaultAsync(l => l.Id == originalId) ?? source;
        if (source.Status is LabelPrintStatus.Cancelled or LabelPrintStatus.Error)
            return (source, null!, null!, $"Thùng {source.CartonId} chưa in ({(source.Status == LabelPrintStatus.Cancelled ? "đã huỷ" : "lỗi")}): ID này đã bỏ, không in lại được. In thùng mới để lấy ID mới.");
        var template = await db.LabelTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == source.TemplateId);
        if (template == null) return (source, null!, null!, $"Mẫu tem của lần in này ({source.DefaultCode}) đã bị xoá, không in lại được.");
        var values = new Dictionary<string, string>(source.Values, StringComparer.OrdinalIgnoreCase);
        if (LabelVariableResolver.Fill(template.ZplData, values, out _, NoOptional) is { } fillError)
            return (source, template, values, $"Mẫu tem {template.DefaultCode} đã đổi so với lúc in: {fillError}");
        return (source, template, values, null);
    }

    // Modal In lại (admin): thông tin thùng, số bản đã in, lịch sử in, mẫu tem đã sửa sau lần in chưa, hình tem (mẫu hiện tại + giá trị đã lưu)
    public async Task<object> ReprintInfoAsync(int id)
    {
        var (source, template, values, error) = await ReprintSourceAsync(id);
        if (source == null) return new { success = false, error };
        var copies = await CopiesAsync([source]);
        copies.TryGetValue(source.Id, out var c);
        bool changed = template != null && source.TemplateVersion != PackageService.TemplateVersion(template);
        object? preview = null;
        if (error == null)
            preview = ZplPreviewService.PreviewResponse(new ZplPreviewRequest
            {
                ZplData = template!.ZplData, Size = template.Size, Dpmm = ZplPreviewService.DpmmByDpi.GetValueOrDefault(template.Dpi, ZplPreviewService.DefaultDpmm),
                Variables = values.Select(kv => new LabelVariable { Key = kv.Key, Value = kv.Value }).ToList()
            });
        // Lịch sử in: lần in gốc + mọi lần in lại (kể cả lỗi / chờ kết quả), cũ trước
        var history = await db.LabelPrintLogs.AsNoTracking()
            .Where(l => l.Id == source.Id || l.ReprintOfId == source.Id).OrderBy(l => l.Id)
            .Select(l => new { l.Id, l.ReprintOfId, l.PrintedAt, l.EmployeeCode, l.EmployeeName, l.Copies, l.PrintTarget, l.Status, l.PrintError })
            .ToListAsync();
        return new
        {
            success = true,
            error,
            history,
            row = new
            {
                source.Id, source.CartonId, source.PalletId, source.LotCode, source.Qty, source.Po, source.DateCode, source.DefaultCode, source.WoName,
                source.PrintedAt, source.EmployeeCode, source.EmployeeName, source.Status
            },
            copies = c,
            templateChanged = changed,
            templateUpdatedAt = changed ? template!.UpdatedAt ?? template.CreatedAt : (DateTime?)null,
            preview
        };
    }

    // Số bản đã in của thùng gốc = bản của lần in gốc (đã in) + bản các lần in lại đã in; reprints = số lần in lại đã in
    public sealed record CopiesInfo(int Total, int First, int Reprints, List<int> ReprintCopies);

    public async Task<Dictionary<int, CopiesInfo>> CopiesAsync(IReadOnlyCollection<LabelPrintLog> originals)
    {
        var ids = originals.Select(o => o.Id).ToList();
        var reprints = (await db.LabelPrintLogs.AsNoTracking()
                .Where(l => l.ReprintOfId != null && ids.Contains(l.ReprintOfId.Value) && l.Status == LabelPrintStatus.Printed)
                .OrderBy(l => l.Id).Select(l => new { Of = l.ReprintOfId!.Value, l.Copies }).ToListAsync())
            .GroupBy(x => x.Of).ToDictionary(g => g.Key, g => g.Select(x => x.Copies).ToList());
        return originals.ToDictionary(o => o.Id, o =>
        {
            int first = o.Status == LabelPrintStatus.Printed ? o.Copies : 0;
            var more = reprints.GetValueOrDefault(o.Id) ?? [];
            return new CopiesInfo(first + more.Sum(), first, more.Count, more);
        });
    }

    // Trình duyệt báo kết quả gửi agent / HTTP cho các dòng của 1 lần In. Lỗi = chưa in → ID bỏ, trả chỗ trên pallet
    public async Task<bool> ReportResultAsync(IReadOnlyCollection<int> ids, bool ok, string? error)
    {
        string project = Opt.Operation;
        var rows = await db.LabelPrintLogs.Where(l => ids.Contains(l.Id) && l.Project == project && l.Status == LabelPrintStatus.Pending).ToListAsync();
        if (rows.Count == 0) return false;
        if (!ok)
        {
            // In lại báo lỗi: chỉ ghi lỗi (không chiếm chỗ pallet); thùng gốc: ID bỏ, trả chỗ
            foreach (var r in rows.Where(r => r.ReprintOfId != null))
            {
                r.Status = LabelPrintStatus.Error;
                r.PrintError = Truncate(error ?? "Không gửi được tới máy in.", 500);
            }
            await db.SaveChangesAsync();
            await ReleaseAsync(rows.Where(r => r.ReprintOfId == null).Select(r => r.Id).ToList(), LabelPrintStatus.Error, error ?? "Không gửi được tới máy in.");
            return true;
        }
        foreach (var log in rows)
        {
            log.Status = LabelPrintStatus.Printed;
            log.PrintError = null;
        }
        await db.SaveChangesAsync();
        return true;
    }

    // ===== Tiến độ lô đang in (chỉ Server TCP, giống POP) =====

    async Task<(string ip, int port)?> TcpPrinterAsync(PrintTarget? target)
    {
        var (printer, _) = await printerLookup.ResolveAsync(target);
        return printer is { ViaAgent: false, Ip: { Length: > 0 } ip } ? (ip, printer.Port) : null;
    }

    public async Task<object> PrinterStatusAsync(PrintTarget? target)
    {
        if (await TcpPrinterAsync(target) is not var (ip, port)) return new { success = false, error = "Chỉ xem được tiến độ khi in qua Server TCP." };
        var (status, error) = await ZebraStatus.ReadAsync(ip, port);
        return status == null ? new { success = false, error }
            : new { success = true, status.Paused, status.PaperOut, status.HeadUp, status.RibbonOut, formats = status.Formats, remaining = status.Remaining };
    }

    public async Task<string?> PrinterControlAsync(PrintTarget? target, bool pause)
    {
        if (await TcpPrinterAsync(target) is not var (ip, port)) return "Chỉ dừng / chạy tiếp được khi in qua Server TCP.";
        return await ZebraStatus.SendAsync(ip, port, pause ? ZebraStatus.Pause : ZebraStatus.Resume);
    }

    /// <summary>
    /// Huỷ lô đang in (các dòng của 1 lần In, theo thứ tự gửi): dừng (~PP), chờ máy in dừng, đọc số format (thùng) chưa xử lý → đã in = n − số đó
    /// (thùng đang in dở tính là đã in: thà thiếu tem phải In lại còn hơn ghi huỷ thùng đã ra tem), xoá bộ đệm (~JA), chạy tiếp (~PS).
    /// Thùng chưa in: Cancelled (ID bỏ, không cấp lại; trả chỗ trên pallet).
    /// </summary>
    public async Task<(int printed, int total, string? error)> CancelAsync(IReadOnlyCollection<int> ids, PrintTarget? target, TimeSpan? settle = null)
    {
        string project = Opt.Operation;
        var holding = Holding;
        var rows = await db.LabelPrintLogs.Where(l => ids.Contains(l.Id) && l.Project == project && l.ReprintOfId == null && holding.Contains(l.Status))
            .OrderBy(l => l.Id).ToListAsync();
        if (rows.Count == 0) return (0, 0, "Không tìm thấy lần in (hoặc đã huỷ rồi).");
        if (await TcpPrinterAsync(target) is not var (ip, port)) return (0, rows.Count, "Chỉ huỷ được khi in qua Server TCP.");
        if (await ZebraStatus.SendAsync(ip, port, ZebraStatus.Pause) is { } pauseError) return (0, rows.Count, pauseError);
        await Task.Delay(settle ?? TimeSpan.FromMilliseconds(1500));
        var (status, statusError) = await ZebraStatus.ReadAsync(ip, port);
        if (status == null) return (0, rows.Count, statusError);
        int total = rows.Count;
        int printed = Math.Clamp(total - status.Formats, 0, total);
        string? error = await ZebraStatus.SendAsync(ip, port, ZebraStatus.CancelAll) ?? await ZebraStatus.SendAsync(ip, port, ZebraStatus.Resume);
        if (error != null) return (printed, total, error);
        await ReleaseAsync(rows.Skip(printed).Select(r => r.Id).ToList(), LabelPrintStatus.Cancelled, $"Huỷ lô: chưa in (lô in {printed}/{total} thùng)");
        return (printed, total, null);
    }

    // Các lần in gần nhất của mã sản phẩm (mới nhất trước), kể cả in lại
    public async Task<List<object>> RecentAsync(string defaultCode, int take = 15)
    {
        string project = Opt.Operation;
        var rows = await db.LabelPrintLogs.AsNoTracking()
            .Where(l => l.Project == project && l.DefaultCode == defaultCode)
            .OrderByDescending(l => l.Id).Take(take)
            .Select(l => new
            {
                l.Id, l.PrintedAt, l.WoName, l.DateCode, l.CartonId, l.PalletId, l.LotCode, l.Qty, l.Po, l.Copies, l.EmployeeCode, l.EmployeeName,
                l.Status, l.PrintError, l.PrintTarget, l.ReprintOfId, l.Reason, l.CartonSeq, l.PalletSeq
            })
            .ToListAsync();
        return rows.Cast<object>().ToList();
    }

    // ===== Nhân viên =====

    // Mã SVN + 4 số, có trong danh sách nhân viên Viindoo (không đọc được danh sách thì cho qua)
    public async Task<(string code, string? name, string? error)> CheckEmployeeAsync(string? code)
    {
        string employee = SessionService.NormalizeEmployeeCode(code);
        if (!SessionService.IsValidEmployeeCode(employee)) return (employee, null, "Mã nhân viên phải có dạng SVNxxxx (x là số), VD SVN0215.");
        var (info, listAvailable) = await employees.FindAsync(employee);
        if (info == null && listAvailable) return (employee, null, SessionService.UnknownEmployeeError);
        return (employee, info?.Name is { Length: > 0 } n ? n : null, null);
    }

    // ===== Tiện ích =====

    static bool IsDateCode(string s) =>
        DateCodeRegex().IsMatch(s) && DateTime.TryParseExact(s, "yyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    static bool Is(string[] keys, string key) => keys.Any(k => Same(k, key));
    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    static string? Truncate(string? s, int max) => s == null || s.Length <= max ? s : s[..max];
}

public class WalterInboxPrintRequest
{
    public int TemplateId { get; set; }
    public string? Wo { get; set; }
    // Giá trị biến đang hiện (Carton ID / Pallet ID / QR luôn tự sinh)
    public Dictionary<string, string>? Values { get; set; }
    // Số pcs lần in này (có thì tự chia thùng: ⌈pcs / QTY⌉, thùng cuối lẻ), không có thì Cartons thùng đủ QTY. Copies = số bản mỗi thùng
    public int? Pcs { get; set; }
    public int Cartons { get; set; } = 1;
    public int Copies { get; set; } = 1;
    // Số thùng / pallet (sức chứa pallet đang mở / pallet mới)
    public int? CartonsPerPallet { get; set; }
    public PrintTarget? Printer { get; set; }
    public string? EmployeeCode { get; set; }
}

public class WalterInboxReprintRequest
{
    public int Copies { get; set; } = 1;
    public PrintTarget? Printer { get; set; }
    public string? EmployeeCode { get; set; }
}

public class WalterInboxJobRequest
{
    public List<int> Ids { get; set; } = [];
    public PrintTarget? Printer { get; set; }
}

public class WalterInboxContextRequest
{
    public int TemplateId { get; set; }
    // woData của api/wo (null = không theo WO)
    public Dictionary<string, string>? Wo { get; set; }
}

public class WalterInboxGenerateRequest
{
    public int TemplateId { get; set; }
    public Dictionary<string, string>? Values { get; set; }
    public int? CartonsPerPallet { get; set; }
    public int? Pcs { get; set; }
}

public class WalterInboxPalletRequest
{
    public string? Code { get; set; }
    public string? Po { get; set; }
    // Pallet đang mở người in đang thấy (máy khác vừa đổi thì không chốt nhầm)
    public string? PalletId { get; set; }
    public string? EmployeeCode { get; set; }
}

public class WalterInboxEmployeeRequest
{
    public string? Code { get; set; }
}

public class WalterInboxResultRequest
{
    public List<int> Ids { get; set; } = [];
    public bool Ok { get; set; }
    public string? Error { get; set; }
}
