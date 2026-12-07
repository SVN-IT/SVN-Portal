using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Toast.Web.Data;
using Toast.Web.Features.LabelPrint;
using Toast.Web.Features.LabelTemplate;
using Toast.Web.Features.Package;
using Toast.Web.Features.Printer;

namespace Toast.Web.Features.Station;

// Thông tin đã đọc khi mở WO: WO (Viindoo hoặc WO thử), quy cách, mẫu tem Box, cảnh báo
public sealed partial record WoContext(
    bool IsTest,
    Dictionary<string, string> Info,
    Product.Product? Product,
    LabelTemplate.LabelTemplate? Template,
    List<string> Warnings)
{
    public string WoName => Info["name"];

    // Nhóm lệnh: tên nhóm Viindoo (procurement_group_id); không có (WO thử) thì bỏ đuôi backorder "-001" của tên lệnh
    public string WoGroup => Info.GetValueOrDefault("procurement_group_name") is { Length: > 0 } g ? g : BaseName(WoName);

    // id lệnh trên Viindoo, null = WO thử / không đọc được
    public int? ViindooMoId => int.TryParse(Info.GetValueOrDefault("id"), out int id) && id > 0 ? id : null;

    [System.Text.RegularExpressions.GeneratedRegex(@"-\d+$")]
    private static partial System.Text.RegularExpressions.Regex BackorderSuffix();
    public static string BaseName(string woName) => BackorderSuffix().Replace(woName, "");
}

// 1 dòng bảng kiểm tra của modal mở phiên: Mục · Giá trị · icon. Status: ok | warn | error | info. error = không cho vào làm.
// Hint = chỗ sửa khi lỗi (dòng nhỏ dưới giá trị). Field = po | lot_id: dòng leader sửa được (nút Sửa)
public sealed record CheckItem(string Status, string Label, string Value, string? Hint = null, string? Field = null);

// PO / Lot ID leader sửa ở modal mở phiên, null = dùng giá trị của đơn bán
public sealed record SaleEdit(string? Po, string? LotId)
{
    public static SaleEdit From(string? po, string? lotId) => new(Clean(po), Clean(lotId));
    public string? Get(string field) => field == "lot_id" ? LotId : Po;
    public bool IsEmpty => Po == null && LotId == null;
    static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim() is var t && t.Length > 100 ? t[..100] : v.Trim();
}

// Giá trị biến tem lưu vào lần xác nhận (in tem dùng lại), không hiện ở modal. Biến lấy lúc in như số box, ngày giờ không có ở đây
public sealed record CheckValue(string Key, string Label, string Value);

// Notes = cảnh báo hiện dưới bảng (phiên lệnh trước còn mở, PO / Lot của đơn bán...), lưu vào lần xác nhận.
// ScanCode = mã quét pcs sẽ dùng (barcode cố định hoặc Lot ID của WO), null = chưa xác định được (đã có dòng error)
public sealed record SessionCheck(List<CheckItem> Items, List<string> Notes, List<CheckValue> Values, bool CanStart, string? ScanCode)
{
    public string? FirstError => Items.FirstOrDefault(i => i.Status == SessionService.Error) is { } e
        ? $"{e.Label}: {e.Value}." + (e.Hint is { } h ? " " + h : "") : null;
}

/// <summary>
/// Mở phiên làm việc trên màn công nhân: đọc WO, kiểm tra đủ điều kiện (lệnh mở, BoM, quy cách, barcode, mẫu tem, biến tem)
/// rồi lưu phiên + lần xác nhận (mã nhân viên, máy in, giá trị tem). Mỗi lệnh (backorder, theo id Viindoo) 1 phiên Open, mở lại thì vào
/// phiên cũ. Lệnh sau của nhóm (-002 sau -001) = phiên mới; box dở đi theo nhóm lệnh sang phiên mới.
/// </summary>
public sealed partial class SessionService(
    ToastDbContext db,
    WorkOrderReader workOrders,
    PackageService packages,
    PrinterLookup printers,
    EmployeeDirectory employees,
    ProductionPush.ProductionPushService push,
    IOptionsMonitor<StationOptions> options,
    IOptionsMonitor<LabelVariablesOptions> variables)
{
    public const string Ok = "ok", Warn = "warn", Error = "error", Info = "info";
    public const string UnknownEmployeeError = "Nhân viên không tồn tại.";
    const string WoPrefix = "NM/MO/";

    // Mã nhân viên: SVN + 4 chữ số (VD SVN0215), không phân biệt hoa thường
    [GeneratedRegex(@"^SVN\d{4}$", RegexOptions.IgnoreCase)]
    private static partial Regex EmployeeCodeRegex();

    public static string NormalizeEmployeeCode(string? code) => (code ?? "").Trim().ToUpperInvariant();
    public static bool IsValidEmployeeCode(string? code) => EmployeeCodeRegex().IsMatch(NormalizeEmployeeCode(code));

    // "06229" -> "NM/MO/06229"; "nm/mo/02533-002" -> "NM/MO/02533-002"
    public static string NormalizeWo(string? wo)
    {
        string s = (wo ?? "").Trim().ToUpperInvariant();
        if (s.Length == 0) return "";
        return s.StartsWith(WoPrefix) ? s : WoPrefix + s;
    }

    // Đọc WO + quy cách + mẫu tem. Lỗi (không tìm thấy, đã xong / huỷ, sai tên...) thì trả error.
    public async Task<(WoContext? ctx, string? error)> LoadAsync(string? wo)
    {
        string expected = NormalizeWo(wo);
        if (expected.Length == 0) return (null, "Vui lòng nhập mã WO.");

        bool isTest = options.CurrentValue.IsTestWo(expected);
        var (info, error) = await workOrders.ReadAsync(expected);
        if (info == null) return (null, error);

        // ViindooRpc tìm đúng tên, hoặc (tên gốc đã tách backorder) lệnh đang mở mới nhất của nhóm cùng tên. Kiểm tra lại cho chắc.
        string requested = info.GetValueOrDefault("requested_name") ?? info["name"];
        if (!string.Equals(info["name"], expected, StringComparison.OrdinalIgnoreCase) && !string.Equals(requested, expected, StringComparison.OrdinalIgnoreCase))
            return (null, $"Viindoo trả về lệnh {info["name"]}, không khớp {expected}. Nhập đầy đủ mã lệnh (VD 02533-002).");
        if (!int.TryParse(info["product_id"], out int productId))
            return (null, "WO không có product_id hợp lệ.");

        // Tên gốc đã tách backorder: Toast tự dùng lệnh đang mở mới nhất của nhóm, không cảnh báo (người dùng bỏ 09/11/2026)
        var warnings = new List<string>();

        var product = await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.ProductId == productId);
        // Mẫu tem tìm theo mã sản phẩm của Toast, chưa khai báo sản phẩm thì theo mã trên WO (để modal báo đủ cả 2 lỗi một lượt)
        string templateCode = product?.DefaultCode ?? info["product_code"];
        var template = templateCode.Length == 0 ? null : await packages.FindBoxTemplateAsync(templateCode);
        if (product != null)
        {
            if (!string.Equals(info["product_code"], product.DefaultCode, StringComparison.OrdinalIgnoreCase))
                warnings.Add($"Mã sản phẩm trên Viindoo ({info["product_code"]}) khác mã đã lưu trong Toast ({product.DefaultCode}).");
        }
        var ctx = new WoContext(isTest, info, product, template, warnings);
        if (await FindStaleOpenOfGroupAsync(ctx) is { } stale)
            warnings.Add($"Phiên #{stale.Id} của lệnh trước {stale.WoName} (cùng nhóm) vẫn đang mở. Vào làm sẽ kết thúc phiên đó và mở phiên mới cho {ctx.WoName}.");
        if (!await OpenOfWo(ctx).AnyAsync() && await FindUnpushedAsync(ctx) is { } unpushed)
            warnings.Add($"Lệnh có phiên #{unpushed.Id} chưa đẩy KQSX ({UnpushedText(unpushed.PushStatus)}): " +
                         "vào làm sẽ mở lại phiên đó, lần chốt sau đẩy cả số cũ.");
        return (ctx, null);
    }

    static string UnpushedText(string? status) => status switch { PushStatus.Error => "Lỗi", PushStatus.Pending => "Chờ đẩy", _ => "Chưa nhập" };

    // Phiên đã kết thúc của đúng lệnh này mà KQSX chưa đẩy lên Viindoo (Lỗi / Chờ đẩy / Chưa nhập): vào làm thì mở lại phiên đó thay vì tạo phiên mới,
    // vì KQSX đẩy tổng box đã đóng của cả lệnh: 2 phiên cùng lệnh sẽ đẩy đôi / ra "Lệch". WO thử (không có id lệnh) không mở lại
    Task<Session?> FindUnpushedAsync(WoContext ctx) => ctx.ViindooMoId is int moId
        ? db.Sessions.Where(s => s.ViindooMoId == moId && s.Status == SessionStatus.Ended
                                 && (s.PushStatus == PushStatus.Error || s.PushStatus == PushStatus.Pending || s.PushStatus == PushStatus.Off))
            .OrderByDescending(s => s.Id).FirstOrDefaultAsync()
        : Task.FromResult<Session?>(null);

    // Ca + giờ chốt cho phiên của lệnh này mở lúc now: lệnh có phiên trước trong nhóm (kể cả đã kết thúc) thì theo ca của phiên đó
    // (2 ca không làm chung WO). null = chưa cấu hình ca / cấu hình lỗi (không tự chốt)
    public async Task<ShiftAssignment?> AssignShiftAsync(WoContext ctx, DateTime now)
    {
        string? inherit = await db.Sessions.AsNoTracking().Where(s => s.WoGroup == ctx.WoGroup && s.Shift != null)
            .OrderByDescending(s => s.Id).Select(s => s.Shift).FirstOrDefaultAsync();
        return ShiftRules.Assign(options.CurrentValue.Shifts, now, inherit);
    }

    // Dòng "Ca" của modal mở phiên: phiên đang mở thì ca của phiên đó, không thì ca sẽ gán nếu vào làm bây giờ
    public async Task<CheckItem> ShiftItemAsync(WoContext ctx)
    {
        const string label = "Ca";
        var open = await OpenOfWo(ctx).AsNoTracking().FirstOrDefaultAsync();
        var (shift, closeAt) = open != null ? (open.Shift, open.CloseAt)
            : await AssignShiftAsync(ctx, ToastClock.Now) is { } a ? (a.Shift, a.CloseAt) : (null, null);
        if (shift == null) return new(Info, label, "Chưa cấu hình ca: không tự chốt phiên");
        return new(Info, label, closeAt is DateTime at ? $"{shift} · tự chốt {at:HH:mm dd/MM}" : $"{shift} · không tự chốt");
    }

    // Bảng kiểm tra hiển thị trong modal, thứ tự dòng cố định. Có dòng error thì không cho vào làm.
    // edit: PO / Lot leader sửa, thay giá trị đơn bán (kể cả giá trị lưu trong mẫu tem) ở bảng, mã quét và giá trị tem lưu vào lần xác nhận
    public SessionCheck Check(WoContext ctx, SaleEdit? edit = null)
    {
        edit ??= new(null, null);
        // Bản sao: ctx.Info là dict WO nhớ trong RAM (lúc đóng box dùng lại), không ghi giá trị sửa vào đó
        var info = new Dictionary<string, string>(ctx.Info);
        if (edit.Po != null) info["po"] = edit.Po;
        if (edit.LotId != null) info["lot_id"] = edit.LotId;
        var items = new List<CheckItem>();
        var values = new List<CheckValue>();

        string qty = decimal.TryParse(info.GetValueOrDefault("product_qty"), NumberStyles.Number, CultureInfo.InvariantCulture, out var q)
            ? q.ToString("#,0.##", CultureInfo.GetCultureInfo("vi-VN")) : info.GetValueOrDefault("product_qty") ?? "";
        items.Add(new(Ok, "Lệnh SX", ctx.IsTest ? $"{ctx.WoName} · {qty} pcs · WO thử (không gọi Viindoo)" : $"{ctx.WoName} · {qty} pcs"));

        if (ctx.IsTest) items.Add(new(Info, "BoM", "WO thử: không kiểm tra"));
        else if (info.GetValueOrDefault("bom") is { Length: > 0 } bom) items.Add(new(Ok, "BoM", bom));
        else items.Add(new(Error, "BoM", "Lệnh chưa có BoM", "Thêm BoM cho lệnh trên Viindoo."));

        // Kiểm tra sản phẩm và mẫu tem độc lập: thiếu cả hai thì báo cả hai một lượt
        var p = ctx.Product;
        var t = ctx.Template;
        var resolved = t == null ? [] : LabelVariableResolver.Resolve(t, variables.CurrentValue, new LabelContext(info, p));
        string? scanCode = null;
        if (p == null)
        {
            items.Add(new(Error, "Sản phẩm", $"{info["product_code"]} (ID {info["product_id"]}) chưa khai báo", "Vào Quản trị → Sản phẩm để thêm."));
        }
        else
        {
            items.Add(new(Ok, "Sản phẩm", $"{p.DefaultCode} · {p.Name}"));
            items.Add(PackingCheck(ctx, p));
            CheckItem scan;
            (scan, scanCode) = ScanCheck(info, p);
            items.Add(scan);
        }
        // PO / Lot ID của đơn bán: luôn hiện; bắt buộc khi mẫu tem dùng (biến không Optional) hoặc sản phẩm quét theo Lot ID
        var saleKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        items.Add(SaleOrderRow(info, resolved, "po", "PO", false, edit.Po, saleKeys));
        items.Add(SaleOrderRow(info, resolved, "lot_id", "Lot ID", p?.ScanSource == Product.ScanSources.LotId, edit.LotId, saleKeys));

        string code = p?.DefaultCode ?? info["product_code"];
        if (t == null)
        {
            items.Add(new(Error, "Mẫu tem Box", $"Chưa có mẫu tem Box cho mã {code}", "Vào Quản trị → Mẫu tem để thêm."));
        }
        else
        {
            var missing = new List<string>();
            foreach (var v in resolved)
            {
                // Số box, ngày giờ, người in: chỉ có lúc in. Chưa khai báo sản phẩm: biến lấy từ sản phẩm đã nằm trong lỗi chưa khai báo sản phẩm.
                // PO / Lot ID đã có dòng riêng
                if (v.Source is "package" or "system" || (p == null && v.Source == "product")) continue;
                if (saleKeys.Contains(v.Key))
                {
                    string value = EditedValue(v.Key, edit) ?? v.Value;
                    if (value.Length > 0) values.Add(new(v.Key, v.Label, value));
                    continue;
                }
                if (v.Value.Length > 0) values.Add(new(v.Key, v.Label, v.Value));
                else if (!v.Optional) missing.Add($"{{{v.Key}}} ({v.Label})");
            }
            items.Add(missing.Count > 0
                ? new(Error, "Mẫu tem Box", "Thiếu: " + string.Join(", ", missing), "Điền ở Quản trị → Mẫu tem hoặc trên Viindoo.")
                : TemplateDpiCheck(t));
        }

        // Lỗi PO / Lot đã thành dòng "Chưa có ..." trong bảng: không lặp ở cảnh báo
        string[] saleProblems = [info.GetValueOrDefault("po_problem") ?? "", info.GetValueOrDefault("lot_problem") ?? ""];
        var notes = new List<string>(ctx.Warnings);
        notes.AddRange((info.GetValueOrDefault(WorkOrderReader.WarningsKey) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(w => !saleProblems.Contains(w)));

        bool canStart = items.All(i => i.Status != Error);
        return new(items, notes, values, canStart, canStart ? scanCode : null);
    }

    // Mẫu tem đạt chuẩn DPI (ZplDpi): mọi lệnh đổi được sang DPI còn lại -> in được cả máy 300 / 600 dpi
    static CheckItem TemplateDpiCheck(LabelTemplate.LabelTemplate t)
    {
        const string label = "Mẫu tem Box";
        if (ZplDpi.StandardError(t) is { } error) return new(Error, label, $"{t.Size} · {t.Dpi} dpi · chưa đạt chuẩn: {error}", "Sửa mẫu ở Quản trị → Mẫu tem.");
        return t.Dpi == 300
            ? new(Ok, label, $"{t.Size} · 300 dpi · đạt chuẩn (in được máy 300 / 600 dpi)")
            : new(Ok, label, $"{t.Size} · 600 dpi · đạt chuẩn (in được máy 300 / 600 dpi)", "Máy 300 dpi: tem thu nhỏ gần đúng, nên in thử 1 tem.");
    }

    // Máy in của trạm in được mẫu tem Box không (DPI ngoài 300 / 600). null = được
    public static string? PrinterDpiError(WoContext ctx, ResolvedPrintTarget printer) =>
        ctx.Template is { } t && ZplDpi.PairError(t.Dpi, printer.Dpi) is { } error ? $"Máy in {printer.Name}: {error}" : null;

    // Giá trị leader sửa của biến tem (biến lấy từ PO / Lot của WO), null = không sửa
    string? EditedValue(string key, SaleEdit edit) =>
        variables.CurrentValue.Variables.FirstOrDefault(d => d.Source == "wo" && string.Equals(d.Key, key, StringComparison.OrdinalIgnoreCase)) is { } d
            ? edit.Get(d.Field) : null;

    // 1 dòng PO / Lot ID (field = po | lot_id của WO). Leader sửa thì dùng giá trị đó; mẫu tem lưu sẵn giá trị thì dùng giá trị mẫu,
    // không xét đơn bán. Trống: lỗi khi bắt buộc (mẫu tem dùng biến không Optional, hoặc required), không thì cảnh báo.
    // keys: thêm tên biến tem của field
    CheckItem SaleOrderRow(Dictionary<string, string> info, List<LabelVariableResolver.VariableValue> resolved, string field, string label,
        bool required, string? edited, HashSet<string> keys)
    {
        foreach (var d in variables.CurrentValue.Variables.Where(d => d.Source == "wo" && d.Field == field)) keys.Add(d.Key);
        if (edited != null) return new(Ok, label, edited + " · Leader sửa", Field: field);
        var used = resolved.Where(v => keys.Contains(v.Key)).ToList();
        if (used.FirstOrDefault(v => v.Source == LabelVariableResolver.SourceTemplate) is { } saved)
            return new(Ok, label, saved.Value + " (giá trị trong mẫu tem)", Field: field);
        string value = (info.GetValueOrDefault(field) ?? "").Trim();
        if (value.Length > 0)
            return new(Ok, label, info.GetValueOrDefault(field == "lot_id" ? "lot_line" : field + "_line") is { Length: > 0 } line ? $"{value} · {line}" : value, Field: field);
        return new(required || used.Any(v => !v.Optional) ? Error : Warn, label, "Chưa có " + label, Field: field);
    }

    // Pcs / box: Toast phải có, x_quantity_per_code trên Viindoo phải > 0 và bằng Toast (WO thử không đối chiếu)
    static CheckItem PackingCheck(WoContext ctx, Product.Product p)
    {
        const string label = "Pcs / box";
        if (p.PcsPerBox <= 0) return new(Error, label, "Toast chưa có", "Vào Quản trị → Sản phẩm để điền.");
        if (ctx.IsTest) return new(Info, label, $"{p.PcsPerBox} · WO thử: không đối chiếu Viindoo");
        if (!int.TryParse(ctx.Info.GetValueOrDefault("qty_per_code"), out int viindoo) || viindoo <= 0)
            return new(Error, label, $"Toast {p.PcsPerBox} · Viindoo chưa có", "Điền tiêu chuẩn đóng gói (x_quantity_per_code) trên Viindoo, lớn hơn 0.");
        return viindoo == p.PcsPerBox
            ? new(Ok, label, $"{viindoo} (khớp Viindoo)")
            : new(Error, label, $"Toast {p.PcsPerBox} ≠ Viindoo {viindoo}", "Sửa cho khớp ở Quản trị → Sản phẩm hoặc trên Viindoo.");
    }

    // Mã quét pcs: barcode cố định của sản phẩm, hoặc Lot ID của WO (đơn bán) với sản phẩm quét theo Lot
    static (CheckItem item, string? code) ScanCheck(Dictionary<string, string> info, Product.Product p)
    {
        const string label = "Mã quét pcs";
        if (p.ScanSource == Product.ScanSources.LotId)
        {
            string lot = (info.GetValueOrDefault("lot_id") ?? "").Trim();
            return lot.Length > 0
                ? (new(Ok, label, lot + " (Lot ID)"), lot)
                : (new(Error, label, "Không xác định được Lot ID của WO", "Sản phẩm quét theo Lot ID."), null);
        }
        string barcode = p.Barcode.Trim();
        return barcode.Length > 0
            ? (new(Ok, label, barcode + " (barcode)"), barcode)
            : (new(Error, label, "Chưa khai báo barcode pcs", "Vào Quản trị → Sản phẩm để điền."), null);
    }

    // PO / Lot leader đã sửa ở lần xác nhận gần nhất của phiên đang mở của lệnh này (vào lại phiên thì dùng tiếp)
    public async Task<SaleEdit> PreviousEditAsync(WoContext ctx)
    {
        var last = await db.SessionConfirms.AsNoTracking()
            .Where(c => OpenOfWo(ctx).Select(s => s.Id).Contains(c.SessionId))
            .OrderByDescending(c => c.Id).Select(c => new { c.EditedPo, c.EditedLotId }).FirstOrDefaultAsync();
        return SaleEdit.From(last?.EditedPo, last?.EditedLotId);
    }

    // Mã máy trạm (localStorage), tối đa 64 ký tự; trống = không theo dõi máy
    public static string? NormalizeDeviceId(string? deviceId) =>
        string.IsNullOrWhiteSpace(deviceId) ? null : deviceId.Trim() is var d && d.Length > 64 ? d[..64] : deviceId.Trim();

    // Mã quét pcs của lần xác nhận gần nhất trong phiên (null = lần xác nhận trước khi có cột ScanCode)
    public Task<string?> ScanCodeAsync(int sessionId) =>
        db.SessionConfirms.AsNoTracking().Where(c => c.SessionId == sessionId)
            .OrderByDescending(c => c.Id).Select(c => c.ScanCode).FirstOrDefaultAsync();

    // Phiên đang mở theo tên lệnh hiện tại (lúc quét: trạm giữ tên lệnh của phiên)
    public Task<Session?> FindOpenAsync(string woName) =>
        db.Sessions.FirstOrDefaultAsync(s => s.WoName == woName && s.Status == SessionStatus.Open);

    // Phiên đang mở của đúng lệnh này: theo id lệnh Viindoo (không đổi khi lệnh đổi tên); WO thử (không có id) theo tên lệnh
    IQueryable<Session> OpenOfWo(WoContext ctx) => ctx.ViindooMoId is int moId
        ? db.Sessions.Where(s => s.ViindooMoId == moId && s.Status == SessionStatus.Open)
        : db.Sessions.Where(s => s.ViindooMoId == null && s.WoName == ctx.WoName && s.Status == SessionStatus.Open);

    // Phiên còn mở của lệnh khác trong cùng nhóm (VD phiên lệnh trước quên kết thúc rồi lệnh đã sang backorder)
    Task<Session?> FindStaleOpenOfGroupAsync(WoContext ctx)
    {
        var all = db.Sessions.Where(s => s.WoGroup == ctx.WoGroup && s.Status == SessionStatus.Open);
        var others = ctx.ViindooMoId is int moId
            ? all.Where(s => s.ViindooMoId != moId)
            : all.Where(s => s.ViindooMoId != null || s.WoName != ctx.WoName);
        return others.OrderBy(s => s.Id).FirstOrDefaultAsync();
    }

    // Xác nhận vào làm: kiểm tra lại ở server, chưa có phiên Open thì mở phiên mới, rồi lưu lần xác nhận
    public async Task<(WoContext? ctx, Session? session, string? error)> StartAsync(SessionStartRequest req)
    {
        if (!req.Confirmed) return (null, null, "Chưa tick xác nhận đã kiểm tra thông tin.");
        string employee = NormalizeEmployeeCode(req.EmployeeCode);
        if (!IsValidEmployeeCode(employee)) return (null, null, "Mã nhân viên phải có dạng SVNxxxx (x là số), VD SVN0215.");
        // Mã phải có trong danh sách nhân viên Viindoo. Không đọc được danh sách (Viindoo lỗi) thì cho qua để không dừng chuyền
        var (info, listAvailable) = await employees.FindAsync(employee);
        if (info == null && listAvailable) return (null, null, UnknownEmployeeError);
        var (printer, printerError) = await printers.ResolveAsync(req.Target);
        if (printer == null) return (null, null, printerError);

        var (ctx, error) = await LoadAsync(req.Wo);
        if (ctx == null) return (null, null, error);
        // Sửa PO / Lot cần PIN leader; giữ nguyên giá trị đã sửa ở lần xác nhận trước (vào lại phiên) hoặc bỏ sửa thì không cần
        var edit = SaleEdit.From(req.EditedPo, req.EditedLotId);
        var previous = await PreviousEditAsync(ctx);
        if ((edit.Po != null && edit.Po != previous.Po) || (edit.LotId != null && edit.LotId != previous.LotId))
        {
            if (options.CurrentValue.PinError(req.Pin) is { } pinError) return (ctx, null, pinError);
        }
        var check = Check(ctx, edit);
        if (!check.CanStart) return (ctx, null, check.FirstError);
        if (PrinterDpiError(ctx, printer) is { } dpiError) return (ctx, null, dpiError);

        var now = ToastClock.Now;
        var session = await OpenOfWo(ctx).FirstOrDefaultAsync();
        if (session == null && await FindUnpushedAsync(ctx) is { } unpushed)
        {
            // Mở lại phiên chưa đẩy KQSX của lệnh. Giữ PushDetail: lần đẩy sau đối chiếu với lần Toast đã gửi (lastSent)
            session = unpushed;
            session.Status = SessionStatus.Open;
            (session.EndedAt, session.EndedBy) = (null, null);
            (session.PushStatus, session.PushQty, session.PushedAt, session.PushMessage) = (null, null, null, null);
            await SetShiftAsync(session, ctx, now);
            await db.SaveChangesAsync();
        }
        if (session == null)
        {
            // Phiên của lệnh trước trong nhóm còn mở (lệnh đó đã xong / sang backorder, không mở lại được để kết thúc): kết thúc luôn
            while (await FindStaleOpenOfGroupAsync(ctx) is { } stale)
            {
                stale.Status = SessionStatus.Ended;
                stale.EndedAt = now;
                stale.EndedBy = "Tự động: mở phiên lệnh " + ctx.WoName;
                await db.SaveChangesAsync();
            }
            session = new Session
            {
                WoName = ctx.WoName,
                WoGroup = ctx.WoGroup,
                ViindooMoId = ctx.ViindooMoId,
                ProductId = ctx.Product!.ProductId,
                DefaultCode = ctx.Product.DefaultCode,
                Status = SessionStatus.Open,
                StartedAt = now
            };
            await SetShiftAsync(session, ctx, now);
            db.Sessions.Add(session);
            await db.SaveChangesAsync();
        }
        else if (session.WoName != ctx.WoName)
        {
            // Cùng lệnh (cùng id) nhưng Viindoo đã đổi tên: cập nhật tên cho khớp
            session.WoName = ctx.WoName;
        }

        session.WoQty = WoQtyOf(ctx);

        // Máy xác nhận vào làm giữ phiên: lô pcs chưa gửi của máy giữ trước bị từ chối (không cộng thừa). Cùng máy mở phiên mới của
        // nhóm (lệnh sau backorder): tiếp số thứ tự quét từ phiên trước để lô gửi lại không bị cộng đôi
        string? device = NormalizeDeviceId(req.DeviceId);
        if (device != null && session.DeviceId != device)
        {
            int currentId = session.Id;
            session.LastScanSeq = await db.Sessions.AsNoTracking()
                .Where(x => x.WoGroup == ctx.WoGroup && x.DeviceId == device && x.Id != currentId)
                .OrderByDescending(x => x.Id).Select(x => x.LastScanSeq).FirstOrDefaultAsync();
            session.DeviceId = device;
        }

        // Box dở của lệnh trước trong nhóm (phiên trước để dở): chuyển sang lệnh hiện tại để quét tiếp (box chỉ đóng khi quét đủ)
        var openBox = await packages.FindCarryOverPackageAsync(ctx.WoGroup);
        if (openBox != null && openBox.WoName != ctx.WoName)
        {
            openBox.WoName = ctx.WoName;
            openBox.UpdatedAt = now;
        }
        await db.SaveChangesAsync();

        var warnings = check.Notes;
        db.SessionConfirms.Add(new SessionConfirm
        {
            SessionId = session.Id,
            EmployeeCode = employee,
            EmployeeName = info?.Name is { Length: > 0 } name ? name : null,
            EmployeePhone = info?.Phone is { Length: > 0 } phone ? phone : null,
            PrintTarget = printer.Describe(),
            ConfirmedAt = now,
            Values = check.Values.ToDictionary(v => v.Key, v => v.Value, StringComparer.OrdinalIgnoreCase),
            Warnings = warnings.Count == 0 ? null : string.Join("\n", warnings),
            ScanCode = check.ScanCode,
            EditedPo = edit.Po,
            EditedLotId = edit.LotId
        });
        await db.SaveChangesAsync();
        return (ctx, session, null);
    }

    // Vào lại phiên đang mở trên đúng máy đang giữ phiên (tải lại trang, Thoát rồi mở lại WO): không xác nhận lại, không ghi lần xác nhận,
    // dùng mã NV / giá trị tem / PO / Lot của lần xác nhận gần nhất. Trả lý do cần xác nhận (trạm mở modal) khi: không có phiên mở (phiên mới,
    // mở lại phiên đã kết thúc = ca khác vào làm), phiên ở máy khác / chưa ghi máy, chưa chọn được máy in, kiểm tra có lỗi, mã quét pcs đổi
    public async Task<(WoContext? ctx, Session? session, string? needConfirm)> ResumeAsync(SessionStartRequest req)
    {
        var (ctx, error) = await LoadAsync(req.Wo);
        if (ctx == null) return (null, null, error);
        var session = await OpenOfWo(ctx).FirstOrDefaultAsync();
        if (session == null) return (ctx, null, "Chưa có phiên đang mở.");
        string? device = NormalizeDeviceId(req.DeviceId);
        if (device == null || session.DeviceId != device) return (ctx, null, "Phiên đang ở máy khác.");
        var (printer, printerError) = await printers.ResolveAsync(req.Target);
        if (printer == null) return (ctx, null, printerError);
        var check = Check(ctx, await PreviousEditAsync(ctx));
        if (!check.CanStart) return (ctx, null, check.FirstError);
        if (PrinterDpiError(ctx, printer) is { } dpiError) return (ctx, null, dpiError);
        if (await ScanCodeAsync(session.Id) is { } code && !string.Equals(code, check.ScanCode, StringComparison.OrdinalIgnoreCase))
            return (ctx, null, "Mã quét pcs đã đổi so với lần xác nhận.");

        // Như lúc vào làm: Viindoo đổi tên lệnh thì cập nhật, box dở của lệnh trước trong nhóm chuyển sang lệnh này
        if (session.WoName != ctx.WoName) session.WoName = ctx.WoName;
        session.WoQty = WoQtyOf(ctx);
        var openBox = await packages.FindCarryOverPackageAsync(ctx.WoGroup);
        if (openBox != null && openBox.WoName != ctx.WoName)
        {
            openBox.WoName = ctx.WoName;
            openBox.UpdatedAt = ToastClock.Now;
        }
        await db.SaveChangesAsync();
        return (ctx, session, null);
    }

    async Task SetShiftAsync(Session session, WoContext ctx, DateTime now)
    {
        var shift = await AssignShiftAsync(ctx, now);
        (session.Shift, session.CloseAt) = (shift?.Shift, shift?.CloseAt);
    }

    // Kết thúc phiên (menu F2 ở trạm cần PIN, hoặc admin). Box đang dở: closeOpenBox = đóng thiếu + in tem; không thì giữ box mở cho
    // phiên sau. Bật công tắc thì nhập KQSX lên Viindoo (ProductionPushService), kết quả trên session.PushStatus / PushMessage.
    public async Task<(Session? session, PrintOutcome? printed, int? closedBoxId, string? error)> EndAsync(int sessionId, bool closeOpenBox, PrintTarget? printer, string endedBy)
    {
        var session = await db.Sessions.FirstOrDefaultAsync(s => s.Id == sessionId);
        if (session == null || session.Status != SessionStatus.Open) return (null, null, null, "Phiên không còn mở (đã kết thúc hoặc không tồn tại).");

        PrintOutcome? printed = null;
        var openBox = await packages.FindOpenPackageAsync(session.WoName);
        int? closedBoxId = null;
        if (closeOpenBox && openBox is { Qty: > 0 })
        {
            printed = await packages.CloseAndPrintAsync(openBox, printer);
            closedBoxId = openBox.Id;
        }

        await db.SaveChangesAsync();
        // Giành phiên bằng 1 lệnh UPDATE có điều kiện Status = Open: 2 nơi cùng kết thúc 1 phiên (2 app cùng chạy trên 1 DB tự chốt ca cùng lúc,
        // admin bấm Kết thúc đúng lúc tự chốt) thì chỉ nơi đổi được trạng thái mới đẩy KQSX, nơi kia báo phiên đã kết thúc (không đẩy đôi)
        var now = ToastClock.Now;
        int won = await db.Sessions.Where(s => s.Id == sessionId && s.Status == SessionStatus.Open)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.Status, SessionStatus.Ended).SetProperty(s => s.EndedAt, now).SetProperty(s => s.EndedBy, endedBy));
        await db.Entry(session).ReloadAsync();
        if (won == 0) return (null, printed, closedBoxId, "Phiên đã được kết thúc ở nơi khác.");
        // Nhập KQSX lên Viindoo (nếu bật công tắc). Lỗi không làm hỏng việc kết thúc phiên: ghi vào PushStatus / PushMessage
        await push.OnSessionEndedAsync(session);
        return (session, printed, closedBoxId, null);
    }

    // Tự chốt các phiên Open đã tới giờ chốt ca (CloseAt <= now; SessionAutoEndService gọi mỗi phút, server tắt đúng giờ thì bật lại chốt bù).
    // Lần lượt từng phiên, như kết thúc tay (box dở giữ lại, KQSX theo Toast:PushProduction); lỗi 1 phiên không chặn phiên khác.
    // Trả về các phiên đã kết thúc.
    public async Task<List<Session>> EndDueAsync(DateTime now, Action<Session, Exception>? failed = null)
    {
        var due = await db.Sessions.AsNoTracking()
            .Where(s => s.Status == SessionStatus.Open && s.CloseAt != null && s.CloseAt <= now)
            .OrderBy(s => s.CloseAt).ToListAsync();
        var ended = new List<Session>();
        foreach (var s in due)
        {
            try
            {
                var (session, _, _, _) = await EndAsync(s.Id, closeOpenBox: false, printer: null, EndedBy(s));
                if (session != null) ended.Add(session);
            }
            catch (Exception ex)
            {
                // Bỏ thay đổi dở của phiên lỗi, làm tiếp phiên khác; lần kiểm tra sau thử lại (phiên vẫn Open nếu chưa lưu)
                db.ChangeTracker.Clear();
                failed?.Invoke(s, ex);
            }
        }
        return ended;
    }

    // VD "Tự động: chốt ca Ngày (00:00)"
    public static string EndedBy(Session s) => $"Tự động: chốt ca {s.Shift} ({s.CloseAt:HH:mm})";

    // Lần cập nhật box mới nhất (quét / đóng / sửa) theo lệnh
    public async Task<Dictionary<string, DateTime>> LastBoxActivityAsync(List<string> woNames) =>
        woNames.Count == 0 ? [] : (await db.Packages.AsNoTracking().Where(p => woNames.Contains(p.WoName))
                .Select(p => new { p.WoName, At = p.UpdatedAt ?? p.ClosedAt ?? p.CreatedAt }).ToListAsync())
            .GroupBy(p => p.WoName).ToDictionary(g => g.Key, g => g.Max(p => p.At));

    // Lần hoạt động cuối của phiên đang mở = muộn nhất của: mở phiên, box mới nhất của lệnh, lần xác nhận cuối (cột Inactive ở admin)
    public static DateTime LastActivity(Session s, DateTime box, DateTime? confirm) =>
        new[] { s.StartedAt, box, confirm ?? DateTime.MinValue }.Max();

    // Tóm tắt phiên đang mở của đúng lệnh này cho modal mở phiên
    // SL lệnh (product_qty) làm tròn xuống; không đọc được = không chặn
    static int? WoQtyOf(WoContext ctx) =>
        decimal.TryParse(ctx.Info.GetValueOrDefault("product_qty"), NumberStyles.Number, CultureInfo.InvariantCulture, out var q) && q >= 0
            ? (int)Math.Floor(q) : null;

    // Giới hạn quét của phiên: max = SL lệnh, used = pcs nhóm lệnh chưa nhập Viindoo (tổng box của nhóm − đã nhập, đúng số sẽ nhập KQSX
    // cho lệnh này) → quét thêm tối đa max − used. null = không chặn (phiên chưa lưu SL lệnh)
    public async Task<(int Max, int Used)?> LimitAsync(Session session)
    {
        if (session.WoQty is not int max) return null;
        int used = await ProductionPush.ProductionPushService.GroupPcsAsync(db, session.WoGroup)
            - await ProductionPush.ProductionPushService.PushedPcsAsync(db, session.WoGroup);
        return (max, used);
    }

    public async Task<object?> SummaryAsync(WoContext ctx)
    {
        var session = await OpenOfWo(ctx).AsNoTracking().FirstOrDefaultAsync();
        return session == null ? null : await SummaryAsync(session, ctx.WoName);
    }

    // Tóm tắt phiên đang mở cho màn làm việc (theo tên lệnh đang quét), null = chưa có
    public async Task<object?> SummaryAsync(string woName)
    {
        var session = await db.Sessions.AsNoTracking().FirstOrDefaultAsync(s => s.WoName == woName && s.Status == SessionStatus.Open);
        return session == null ? null : await SummaryAsync(session, woName);
    }

    async Task<object> SummaryAsync(Session session, string woName)
    {
        var last = await db.SessionConfirms.AsNoTracking().Where(c => c.SessionId == session.Id)
            .OrderByDescending(c => c.Id).Select(c => new { c.EmployeeCode, c.ConfirmedAt, c.ScanCode }).FirstOrDefaultAsync();
        var box = await db.Packages.AsNoTracking().FirstOrDefaultAsync(b => b.WoName == woName && b.Status == PackageStatus.Open);
        var openBox = box == null ? null : new { boxNo = box.PackageNo, box.Qty, box.Capacity };
        var limit = await LimitAsync(session);
        return new
        {
            session.Id,
            session.StartedAt,
            employeeCode = last?.EmployeeCode,
            confirmedAt = last?.ConfirmedAt,
            scanCode = last?.ScanCode,
            // Máy đang giữ phiên: trạm khác mở WO thì modal báo "phiên đang ở máy khác"
            deviceId = session.DeviceId,
            openBox,
            // Quét đủ SL lệnh thì trạm chặn (max = SL lệnh, used = pcs server đã nhận chưa nhập Viindoo)
            limit = limit == null ? null : new { max = limit.Value.Max, used = limit.Value.Used }
        };
    }
}
