using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace Toast.Web.Features.Viindoo;

/// <summary>Kết nối Viindoo trực tiếp (mục Viindoo). Mật khẩu: user-secrets (máy dev) / appsettings.Production.json (server).</summary>
public class ViindooRpcOptions
{
    public const string Section = "Viindoo";
    public string Url { get; set; } = "";
    public string Db { get; set; } = "";
    public string Login { get; set; } = "";
    public string Password { get; set; } = "";
}

// Nhân viên (hr.employee) có mã SVN: Code = "SVN0902", Phone = work_phone (thường là số tổng đài công ty), trống = không có
public sealed record ViindooEmployee(string Code, string Name, string Phone);

// Sản phẩm (product.product) đọc theo default_code. QtyPerCode = x_quantity_per_code, null khi Viindoo để trống / 0.
// CustomerPartNumber = x_custcode (Mã Khách Hàng, đã cắt khoảng trắng / xuống dòng thừa)
public sealed record ViindooProduct(int ProductId, string DefaultCode, string Name, int? QtyPerCode, string CustomerPartNumber = "");

// Tra cứu đơn bán (ViindooRpc.GetSaleOrderOverviewAsync)
public sealed record SaleOrderOverview(string Name, string State, string Customer, string DateOrder,
    string RawPo, string RawLot, string RawDeadline, List<SaleOrderLineInfo> Lines, List<WoGroupInfo> UnmatchedGroups,
    int WoCount, List<string> Warnings);

// Group: nhóm WO ghép được với dòng (null = chưa ghép được)
public sealed record SaleOrderLineInfo(int No, int ProductId, string Product, decimal Qty, string Po, string Lot, string Deadline, WoGroupInfo? Group);

// Nhóm WO (procurement_group_id): lệnh gốc + backorder. OpenWos = lệnh chưa xong / huỷ. LatestWo = lệnh tạo sau cùng.
public sealed record WoGroupInfo(int GroupId, string GroupName, int ProductId, string Product, int Count, decimal TotalQty,
    List<string> OpenWos, string LatestWo, string LatestState);

/// <summary>
/// Đọc Viindoo (Odoo 16) bằng JSON-RPC: /web/session/authenticate + /web/dataset/call_kw. Chỉ đọc: search_read / read / fields_get,
/// search_read luôn có limit. Ngoại lệ duy nhất: nhập KQSX (ViindooRpc.Production.cs, PushProductionAsync) được gọi đúng các hàm ghi
/// trong <see cref="WriteMethods"/>.
/// Đăng ký singleton; HttpClient tên <see cref="HttpClientName"/> giữ cookie session suốt đời app, hết phiên thì đăng nhập lại 1 lần.
/// </summary>
public partial class ViindooRpc(IHttpClientFactory httpFactory, IOptionsMonitor<ViindooRpcOptions> options)
{
    public const string HttpClientName = "viindoo-rpc";
    static readonly HashSet<string> ReadMethods = ["search_read", "read", "fields_get"];
    readonly SemaphoreSlim loginLock = new(1, 1);
    bool loggedIn;

    // Tìm sản phẩm theo đúng mã (default_code). Trả lỗi dễ đọc khi không có / trùng mã.
    public async Task<(ViindooProduct? product, string? error)> FindProductByCodeAsync(string? defaultCode)
    {
        defaultCode = (defaultCode ?? "").Trim();
        if (defaultCode.Length == 0) return (null, "Vui lòng nhập mã sản phẩm.");

        var rows = await SearchReadAsync("product.product",
            [new object[] { "default_code", "=", defaultCode }],
            ["id", "default_code", "name", "x_quantity_per_code", "x_custcode"], limit: 2);
        if (rows.Count == 0) return (null, $"Không tìm thấy sản phẩm có mã {defaultCode} trên Viindoo.");
        if (rows.Count > 1) return (null, $"Viindoo có nhiều sản phẩm cùng mã {defaultCode}. Kiểm tra lại trên Viindoo.");

        var r = rows[0]!;
        decimal qty = r["x_quantity_per_code"] is JsonValue v && v.TryGetValue(out decimal d) ? d : 0;
        return (new ViindooProduct(
            r["id"]!.GetValue<int>(),
            Str(r["default_code"]) is { Length: > 0 } code ? code : defaultCode,
            Str(r["name"]),
            qty > 0 ? (int)qty : null,
            Str(r["x_custcode"]).Trim()), null);
    }

    const string WoPrefix = "NM/MO/";

    // Thông tin WO (mrp.production) theo ĐÚNG tên (không ilike): name, state, product_id, product_code, product_name,
    // product_qty, origin. Thiếu tiền tố thì thêm NM/MO/. Lệnh đã xong / huỷ trả lỗi (giống GetWorkOrder cũ),
    // trừ khi allowClosed = true (màn nháp /toastv2, tra cứu: chỉ xem).
    // Không có lệnh đúng tên (đã tách backorder: NM/MO/03975 -> -001, -002...) thì lấy lệnh ĐANG MỞ mới nhất của nhóm cùng tên
    // (procurement_group_id); khi đó requested_name = tên đã nhập, name = lệnh thật (giống Twist lấy backorder gần nhất,
    // nhưng không dùng ilike nên không ra nhầm WO khác).
    public async Task<(Dictionary<string, string>? wo, string? error)> GetWorkOrderAsync(string? woCode, bool allowClosed = false)
    {
        woCode = (woCode ?? "").Trim().ToUpperInvariant();
        if (woCode.Length == 0) return (null, "Vui lòng nhập mã WO.");
        if (!woCode.StartsWith(WoPrefix)) woCode = WoPrefix + woCode;

        string[] fields = ["name", "state", "product_id", "product_qty", "origin", "procurement_group_id", "bom_id"];
        var rows = await SearchReadAsync("mrp.production", [new object[] { "name", "=", woCode }], fields, limit: 1);
        string requested = woCode;
        if (rows.Count == 0)
        {
            var open = await SearchReadAsync("mrp.production",
                [new object[] { "procurement_group_id.name", "=", woCode }, new object[] { "state", "not in", new[] { "done", "cancel" } }],
                fields, limit: 1, order: "id desc");
            if (open.Count == 0)
            {
                var group = await SearchReadAsync("mrp.production", [new object[] { "procurement_group_id.name", "=", woCode }], fields, limit: 5000, order: "id desc");
                if (group.Count == 0) return (null, $"Không tìm thấy lệnh sản xuất {woCode} trên Viindoo.");
                if (!allowClosed) return (null, $"Lệnh {woCode} đã hoàn thành hết ({group.Count} lệnh, mới nhất {Str(group[0]!["name"])}).");
                open = [group[0]!.DeepClone()];
            }
            rows = open;
        }

        var r = rows[0]!;
        string name = Str(r["name"]) is { Length: > 0 } n ? n : woCode;
        string state = Str(r["state"]);
        if (!allowClosed && state == "done") return (null, $"Lệnh {name} đã hoàn thành.");
        if (!allowClosed && state == "cancel") return (null, $"Lệnh {name} đã bị huỷ.");

        // product_id = [id, "[mã] tên"] -> tách mã và tên
        var product = r["product_id"] as JsonArray;
        int productId = product?[0] is JsonValue idValue && idValue.TryGetValue(out int pid) ? pid : 0;
        string display = Str(product?[1]), code = "", productName = display;
        int start = display.IndexOf('['), end = display.IndexOf(']');
        if (start != -1 && end > start)
        {
            code = display.Substring(start + 1, end - start - 1).Trim();
            productName = display[(end + 1)..].Trim();
        }
        decimal qty = r["product_qty"] is JsonValue q && q.TryGetValue(out decimal d) ? d : 0;

        return (new Dictionary<string, string>
        {
            // id lệnh (mrp.production) trên Viindoo: không đổi khi lệnh đổi tên (-001) hay tách backorder
            ["id"] = r["id"] is JsonValue idv && idv.TryGetValue(out int moId) ? moId.ToString(CultureInfo.InvariantCulture) : "",
            ["name"] = name,
            // Tên đã nhập; khác name khi đã chuyển sang lệnh đang mở của nhóm backorder
            ["requested_name"] = requested,
            ["state"] = state,
            ["product_id"] = productId > 0 ? productId.ToString(CultureInfo.InvariantCulture) : "",
            ["product_code"] = code,
            ["product_name"] = productName,
            ["product_qty"] = qty.ToString("0.##", CultureInfo.InvariantCulture),
            ["origin"] = Str(r["origin"]),
            // BoM của lệnh (tên hiển thị), trống = lệnh không có BoM
            ["bom"] = Str((r["bom_id"] as JsonArray)?[1]),
            // Nhóm cung ứng: lệnh gốc + các backorder (-001, -002...) cùng nhóm
            ["procurement_group_id"] = r["procurement_group_id"] is JsonArray g && g[0] is JsonValue gv && gv.TryGetValue(out int gid)
                ? gid.ToString(CultureInfo.InvariantCulture) : "",
            // Tên nhóm = tên gốc của lệnh (VD NM/MO/06230 cho cả 06230-001, -002...)
            ["procurement_group_name"] = Str((r["procurement_group_id"] as JsonArray)?[1])
        }, null);
    }

    // Dữ liệu tem theo WO (đã đọc bằng GetWorkOrderAsync), chỉ đọc:
    //   customer_part_number = product.product.x_custcode, qty_per_code = x_quantity_per_code (trống khi 0),
    //   sale_order / po / lot_id = sale.order (theo origin; lệnh con thì lần lên lệnh cha) x_ERP_PO / x_LotID.
    // x_ERP_PO / x_LotID là chuỗi nối dấu phẩy, mỗi giá trị ứng 1 dòng order_line theo thứ tự: lấy giá trị ở dòng của WO
    // (PickPerLine). po_line / lot_line = dòng đã lấy ("S00694 dòng 3/5"); po_problem / lot_problem = lý do để trống (cũng thêm vào cảnh báo).
    // po_choices / lot_choices = các giá trị trên đơn để leader chọn khi sửa ở modal mở phiên (JSON SaleChoice[], ChoicesKey).
    public async Task<(Dictionary<string, string> data, List<string> warnings)> GetLabelDataAsync(Dictionary<string, string> wo)
    {
        var data = new Dictionary<string, string> { ["customer_part_number"] = "", ["qty_per_code"] = "", ["sale_order"] = "", ["po"] = "", ["lot_id"] = "",
            ["po_line"] = "", ["lot_line"] = "", ["po_problem"] = "", ["lot_problem"] = "", ["po_choices"] = "", ["lot_choices"] = "" };
        var warnings = new List<string>();
        int.TryParse(wo.GetValueOrDefault("product_id"), out int productId);

        if (productId > 0)
        {
            var products = await SearchReadAsync("product.product", [new object[] { "id", "=", productId }], ["x_custcode", "x_quantity_per_code"], limit: 1);
            if (products.Count == 0) warnings.Add($"Không đọc được sản phẩm ID {productId} trên Viindoo.");
            else
            {
                data["customer_part_number"] = Str(products[0]!["x_custcode"]);
                decimal qty = products[0]!["x_quantity_per_code"] is JsonValue v && v.TryGetValue(out decimal d) ? d : 0;
                data["qty_per_code"] = qty > 0 ? ((int)qty).ToString(CultureInfo.InvariantCulture) : "";
            }
        }

        // origin là lệnh khác (lệnh con): lần lên tối đa 5 cấp tới đơn bán. Nhóm cung ứng dùng để ghép dòng là nhóm của
        // lệnh trên cùng (lệnh có origin = đơn bán).
        string origin = wo.GetValueOrDefault("origin") ?? "";
        int.TryParse(wo.GetValueOrDefault("procurement_group_id"), out int groupId);
        for (int level = 0; level < 5 && origin.StartsWith(WoPrefix, StringComparison.OrdinalIgnoreCase); level++)
        {
            // Lệnh cha đã tách backorder thì không còn đúng tên, tìm theo nhóm cùng tên (lệnh đầu của nhóm)
            var parent = await SearchReadAsync("mrp.production",
                ["|", new object[] { "name", "=", origin }, new object[] { "procurement_group_id.name", "=", origin }],
                ["origin", "procurement_group_id"], limit: 1, order: "id");
            origin = parent.Count == 0 ? "" : Str(parent[0]!["origin"]);
            groupId = parent.Count > 0 && parent[0]!["procurement_group_id"] is JsonArray g && g[0] is JsonValue gv && gv.TryGetValue(out int gid) ? gid : 0;
        }
        if (origin.Length == 0)
        {
            NoSaleOrder(data, warnings, "WO không có đơn bán (origin) nên không lấy được PO / Lot.");
            return (data, warnings);
        }

        var orders = await SearchReadAsync("sale.order", [new object[] { "name", "=", origin }], ["name", "x_ERP_PO", "x_LotID", "order_line"], limit: 1);
        if (orders.Count == 0)
        {
            NoSaleOrder(data, warnings, $"Không tìm thấy đơn bán {origin} trên Viindoo nên không lấy được PO / Lot.");
            return (data, warnings);
        }
        var order = orders[0]!;
        string so = Str(order["name"]);
        data["sale_order"] = so;

        // Sản phẩm + số lượng của từng dòng đơn bán, đúng thứ tự order_line
        var lineIds = (order["order_line"] as JsonArray ?? []).Select(x => x!.GetValue<int>()).ToList();
        var byId = new Dictionary<int, SaleLine>();
        if (lineIds.Count > 0)
        {
            var rows = await SearchReadAsync("sale.order.line", [new object[] { "id", "in", lineIds }], ["product_id", "product_uom_qty"], limit: lineIds.Count);
            foreach (var l in rows)
            {
                int lp = l!["product_id"] is JsonArray p && p[0] is JsonValue pv && pv.TryGetValue(out int x) ? x : 0;
                decimal q = l["product_uom_qty"] is JsonValue qv && qv.TryGetValue(out decimal dq) ? dq : 0;
                byId[l["id"]!.GetValue<int>()] = new SaleLine(lp, q);
            }
        }
        var lines = lineIds.Select(id => byId.GetValueOrDefault(id) ?? new SaleLine(0, 0)).ToList();

        // Dòng của WO khi sản phẩm có ở nhiều dòng: chỉ tính khi cần, dùng chung cho PO và Lot
        LineGuess? guess = null;
        async Task<LineGuess> GuessLine() => guess ??= await GuessLineAsync(lines, productId, groupId, so);

        await PickPoLot(data, warnings, Str(order["x_ERP_PO"]), Str(order["x_LotID"]), lines, productId, so, GuessLine);
        return (data, warnings);
    }

    // Số giá trị trong chuỗi nối dấu phẩy, ô trống ("A,,C") không tính
    static int CountValues(string raw) => raw.Split(',').Count(x => x.Trim().Length > 0);

    // Đơn có n dòng (không cần biết sản phẩm nào) thì phải có đúng n PO và n Lot ID, không ô nào trống (người dùng chốt 16/11/2026).
    // PO và Lot xét riêng: thiếu bên nào thì bên đó sai. Trả về lý do, null = đủ
    public static string? CountProblem(string raw, int lineCount, string label, string so)
    {
        int count = CountValues(raw);
        bool blank = raw.Split(',').Length != count; // có ô trống, VD "A,,B" cho đơn 2 dòng
        return count == lineCount && !blank ? null : $"Đơn bán {so} có {lineCount} dòng nhưng {count} {label}{(blank ? " (có ô trống)" : "")}.";
    }

    // PO + Lot ID của WO vào data: mỗi trường kiểm số lượng (CountProblem) rồi lấy giá trị ở dòng của WO
    public static async Task PickPoLot(Dictionary<string, string> data, List<string> warnings, string rawPo, string rawLot,
        List<SaleLine> lines, int productId, string so, Func<Task<LineGuess>> guessLine)
    {
        await PickInto(data, warnings, "po", rawPo, "PO", lines, productId, so, guessLine);
        await PickInto(data, warnings, "lot_id", rawLot, "Lot ID", lines, productId, so, guessLine);
    }

    // Không lấy được cả PO lẫn Lot (không có đơn bán, sai số lượng): cùng 1 lý do, 1 cảnh báo
    static void NoSaleOrder(Dictionary<string, string> data, List<string> warnings, string message)
    {
        data["po_problem"] = data["lot_problem"] = message;
        warnings.Add(message);
    }

    // Ghi giá trị + dòng (hoặc lý do để trống) của 1 trường (po / lot_id) vào data
    static async Task PickInto(Dictionary<string, string> data, List<string> warnings, string field, string raw, string label,
        List<SaleLine> lines, int productId, string so, Func<Task<LineGuess>> guessLine)
    {
        string prefix = field == "lot_id" ? "lot" : field;
        var (value, line, problem) = await PickPerLine(raw, lines, productId, label, so, guessLine);
        data[field] = value;
        data[prefix + "_line"] = line is int i ? $"{so} dòng {i + 1}/{lines.Count}" : value.Length > 0 ? so : "";
        data[prefix + "_problem"] = problem ?? "";
        data[ChoicesKey(field)] = JsonSerializer.Serialize(Choices(raw, lines, productId, so));
        // Không xác định được dòng của WO: PO và Lot cùng 1 lý do, chỉ báo 1 lần
        if (problem != null && !warnings.Contains(problem)) warnings.Add(problem);
    }

    // Giá trị leader chọn được khi sửa PO / Lot: đủ số lượng thì các dòng của sản phẩm (kèm số dòng, SL); thiếu thì không biết giá trị
    // nào của dòng nào, liệt kê các giá trị có trên đơn
    public sealed record SaleChoice(string Label, string Value);

    static List<SaleChoice> Choices(string raw, List<SaleLine> lines, int productId, string so)
    {
        var parts = raw.Split(',').Select(x => x.Trim()).ToList();
        if (CountProblem(raw, lines.Count, "", so) != null)
            return parts.Where(x => x.Length > 0).Distinct().Select(x => new SaleChoice($"Có trên đơn {so}", x)).ToList();
        var vi = CultureInfo.GetCultureInfo("vi-VN");
        return lines.Select((l, i) => (l, i)).Where(x => x.l.ProductId == productId)
            .Select(x => new SaleChoice($"{so} dòng {x.i + 1}/{lines.Count} · {x.l.Qty.ToString("#,0.##", vi)} pcs", parts[x.i])).ToList();
    }

    // Key của các giá trị chọn được trong dict WO, field = po | lot_id
    public static string ChoicesKey(string field) => (field == "lot_id" ? "lot" : field) + "_choices";

    public sealed record SaleLine(int ProductId, decimal Qty);

    // Index = dòng đoán được (null = không đoán được), Note = cách đoán / lý do
    public sealed record LineGuess(int? Index, string Note);

    // Chọn giá trị của WO trong chuỗi nối dấu phẩy: 1 giá trị / dòng đơn bán (đúng thứ tự order_line; số lượng đã kiểm ở
    // CountProblem, 1 giá trị cho đơn nhiều dòng = thiếu, không áp cho cả đơn). Sản phẩm ở nhiều dòng:
    // dòng của WO đoán theo số lượng (GuessLineAsync), không cảnh báo; không đoán được mà các dòng cùng giá trị thì vẫn lấy.
    // Trả về giá trị, dòng (null = không rõ), lý do để trống.
    static async Task<(string value, int? line, string? problem)> PickPerLine(string raw, List<SaleLine> lines, int productId,
        string label, string so, Func<Task<LineGuess>> guessLine)
    {
        var parts = raw.Split(',').Select(x => x.Trim()).ToList();
        if (CountValues(raw) == 0)
            return ("", null, $"Đơn bán {so} chưa có {label}.");
        if (CountProblem(raw, lines.Count, label, so) is { } problem)
            return ("", null, problem);
        var own = lines.Select((l, i) => (l, i)).Where(x => x.l.ProductId == productId).Select(x => x.i).ToList();
        if (own.Count == 0)
            return ("", null, $"Đơn bán {so} không có dòng nào của sản phẩm này.");

        int? line = own.Count == 1 ? own[0] : (await guessLine()).Index;
        if (line is int n)
            return (parts[n], n, null); // đủ số lượng, không ô nào trống
        var values = own.Select(i => parts[i]).Distinct().ToList();
        if (values.Count == 1 && values[0].Length > 0) return (values[0], null, null);
        return ("", null, $"Đơn bán {so} có {own.Count} dòng của sản phẩm này, không xác định được WO thuộc dòng nào: {(await guessLine()).Note}");
    }

    // Đoán dòng đơn bán của WO (Viindoo không lưu WO thuộc dòng nào). Mỗi dòng sinh 1 nhóm WO (lệnh gốc + backorder),
    // tổng số lượng của nhóm = số lượng dòng (đã kiểm với S00589).
    // 1. Tổng SL nhóm của WO khớp đúng 1 dòng cùng sản phẩm -> dòng đó.
    // 2. Khớp nhiều dòng (cùng SP, cùng SL) -> ghép theo thứ tự: các nhóm WO của SP (cùng tổng SL) xếp theo id ↔ các dòng đó theo thứ tự đơn.
    async Task<LineGuess> GuessLineAsync(List<SaleLine> lines, int productId, int groupId, string so)
    {
        if (groupId <= 0) return new(null, "WO không có nhóm cung ứng.");

        var groupRows = await SearchReadAsync("mrp.production", [new object[] { "procurement_group_id", "=", groupId }], ["product_qty"], limit: 5000);
        decimal total = groupRows.Sum(r => r!["product_qty"] is JsonValue v && v.TryGetValue(out decimal d) ? d : 0);
        string totalText = total.ToString("0.##", CultureInfo.InvariantCulture);

        var candidates = lines.Select((l, i) => (l, i)).Where(x => x.l.ProductId == productId && x.l.Qty == total).Select(x => x.i).ToList();
        if (candidates.Count == 0)
            return new(null, $"tổng SL nhóm WO ({totalText}) không khớp số lượng dòng nào.");
        if (candidates.Count == 1)
            return new(candidates[0], $"chọn theo số lượng (tổng SL nhóm WO {totalText} = dòng {candidates[0] + 1} của {so}), Viindoo không ghi rõ WO thuộc dòng nào.");

        // Nhiều dòng cùng SP, cùng SL: nhóm WO của SP này trên đơn (lệnh có origin = đơn bán), xếp theo id nhóm
        var all = await SearchReadAsync("mrp.production",
            [new object[] { "origin", "=", so }, new object[] { "product_id", "=", productId }], ["procurement_group_id", "product_qty"], limit: 5000);
        var totals = new Dictionary<int, decimal>();
        foreach (var r in all)
            if (r!["procurement_group_id"] is JsonArray g && g[0] is JsonValue gv && gv.TryGetValue(out int gid))
                totals[gid] = totals.GetValueOrDefault(gid) + (r["product_qty"] is JsonValue v && v.TryGetValue(out decimal d) ? d : 0);
        var sameGroups = totals.Where(kv => kv.Value == total).Select(kv => kv.Key).OrderBy(x => x).ToList();
        int rank = sameGroups.IndexOf(groupId);
        if (rank < 0 || sameGroups.Count != candidates.Count)
            return new(null, $"{candidates.Count} dòng cùng số lượng {totalText} nhưng tìm được {sameGroups.Count} nhóm WO.");
        return new(candidates[rank], $"chọn theo số lượng + thứ tự ({candidates.Count} dòng cùng SL {totalText}, nhóm WO thứ {rank + 1} = dòng {candidates[rank] + 1} của {so}), Viindoo không ghi rõ WO thuộc dòng nào.");
    }

    // ===== Tra cứu đơn bán (màn /admin/sale-order) =====

    // Tổng quan 1 đơn bán: các dòng (sản phẩm, SL, PO / Lot / deadline tách theo dòng) + các nhóm WO (origin = đơn bán)
    // ghép với dòng theo sản phẩm + tổng SL nhóm (trùng SL thì theo thứ tự). Chỉ đọc. so: "S00589", "s589" hoặc "589".
    public async Task<(SaleOrderOverview? order, string? error)> GetSaleOrderOverviewAsync(string? so)
    {
        string name = NormalizeSaleOrder(so);
        if (name.Length == 0) return (null, "Vui lòng nhập mã đơn bán, VD: 589 hoặc S00589.");

        var orders = await SearchReadAsync("sale.order", [new object[] { "name", "=", name }],
            ["name", "state", "partner_id", "date_order", "x_ERP_PO", "x_LotID", "x_ERP_Deadline_Shipment", "order_line"], limit: 1);
        if (orders.Count == 0) return (null, $"Không tìm thấy đơn bán {name} trên Viindoo.");
        var o = orders[0]!;
        var warnings = new List<string>();

        // Dòng đơn, đúng thứ tự order_line
        var lineIds = (o["order_line"] as JsonArray ?? []).Select(x => x!.GetValue<int>()).ToList();
        var byId = new Dictionary<int, JsonNode>();
        if (lineIds.Count > 0)
            foreach (var l in await SearchReadAsync("sale.order.line", [new object[] { "id", "in", lineIds }], ["product_id", "product_uom_qty"], limit: lineIds.Count))
                byId[l!["id"]!.GetValue<int>()] = l;

        string rawPo = Str(o["x_ERP_PO"]), rawLot = Str(o["x_LotID"]), rawDeadline = Str(o["x_ERP_Deadline_Shipment"]);
        // PO / Lot: đủ n giá trị cho n dòng mới tách theo dòng (CountProblem), thiếu thì trường đó để trống
        List<string> SaleSplit(string raw, string label)
        {
            if (raw.Trim().Length > 0 && CountProblem(raw, lineIds.Count, label, name) is { } problem)
            {
                warnings.Add(problem);
                return Enumerable.Repeat("", lineIds.Count).ToList();
            }
            return SplitPerLine(raw, lineIds.Count, label, warnings);
        }
        var po = SaleSplit(rawPo, "PO");
        var lot = SaleSplit(rawLot, "Lot ID");
        var deadline = SplitPerLine(rawDeadline, lineIds.Count, "Deadline", warnings);

        var lines = lineIds.Select((id, i) =>
        {
            var l = byId.GetValueOrDefault(id);
            var product = l?["product_id"] as JsonArray;
            return new SaleOrderLineInfo(i + 1,
                product?[0] is JsonValue pv && pv.TryGetValue(out int pid) ? pid : 0,
                Str(product?[1]),
                Dec(l?["product_uom_qty"]),
                po[i], lot[i], deadline[i], null);
        }).ToList();

        // Nhóm WO: mọi lệnh có origin = đơn bán (lệnh gốc + backorder; lệnh con có origin = lệnh khác nên không có ở đây)
        const int MaxWo = 5000;
        var wos = await SearchReadAsync("mrp.production", [new object[] { "origin", "=", name }],
            ["name", "state", "product_id", "product_qty", "procurement_group_id"], limit: MaxWo);
        if (wos.Count >= MaxWo) warnings.Add($"Đơn có từ {MaxWo} lệnh trở lên, chỉ đọc {MaxWo} lệnh đầu, số liệu nhóm WO có thể thiếu.");
        var groups = wos
            .Where(w => w!["procurement_group_id"] is JsonArray)
            .GroupBy(w => ((JsonArray)w!["procurement_group_id"]!)[0]!.GetValue<int>())
            .Select(g =>
            {
                var list = g.OrderBy(w => w!["id"]!.GetValue<int>()).ToList();
                var latest = list[^1]!;
                var product = latest["product_id"] as JsonArray;
                return new WoGroupInfo(g.Key,
                    Str(((JsonArray)latest["procurement_group_id"]!)[1]),
                    product?[0] is JsonValue pv && pv.TryGetValue(out int pid) ? pid : 0,
                    Str(product?[1]),
                    list.Count,
                    list.Sum(w => Dec(w!["product_qty"])),
                    list.Where(w => Str(w!["state"]) is not ("done" or "cancel")).Select(w => Str(w!["name"])).ToList(),
                    Str(latest["name"]), Str(latest["state"]));
            })
            .OrderBy(g => g.GroupId).ToList();

        // Ghép nhóm với dòng: cùng sản phẩm + tổng SL nhóm = SL dòng. Nhiều dòng / nhóm cùng SL: ghép theo thứ tự nếu số lượng bằng nhau.
        var unmatched = new List<WoGroupInfo>();
        foreach (var bucket in groups.GroupBy(g => (g.ProductId, g.TotalQty)))
        {
            var lineIdx = lines.Select((l, i) => (l, i)).Where(x => x.l.ProductId == bucket.Key.ProductId && x.l.Qty == bucket.Key.TotalQty)
                .Select(x => x.i).ToList();
            var bg = bucket.ToList();
            if (lineIdx.Count == bg.Count)
                for (int k = 0; k < bg.Count; k++) lines[lineIdx[k]] = lines[lineIdx[k]] with { Group = bg[k] };
            else
                unmatched.AddRange(bg);
        }

        return (new SaleOrderOverview(Str(o["name"]), Str(o["state"]), Str((o["partner_id"] as JsonArray)?[1]), Str(o["date_order"]),
            rawPo, rawLot, rawDeadline, lines, unmatched, wos.Count, warnings), null);
    }

    // "589" -> "S00589", "s589" -> "S00589", "S00589" giữ nguyên
    static string NormalizeSaleOrder(string? so)
    {
        string s = (so ?? "").Trim().ToUpperInvariant();
        if (s.StartsWith('S')) s = s[1..];
        if (s.Length == 0) return "";
        return s.All(char.IsDigit) ? "S" + s.PadLeft(5, '0') : "S" + s;
    }

    // Tách chuỗi nối dấu phẩy thành giá trị từng dòng: 1 giá trị = cả đơn; số giá trị khác số dòng thì để trống + cảnh báo
    static List<string> SplitPerLine(string raw, int lineCount, string label, List<string> warnings)
    {
        var parts = raw.Split(',').Select(x => x.Trim()).ToList();
        if (raw.Length == 0) return Enumerable.Repeat("", lineCount).ToList();
        if (parts.Count == 1) return Enumerable.Repeat(parts[0], lineCount).ToList();
        if (parts.Count == lineCount) return parts;
        warnings.Add($"{label} có {parts.Count} giá trị nhưng đơn có {lineCount} dòng, không tách được theo dòng.");
        return Enumerable.Repeat("", lineCount).ToList();
    }

    public static decimal Dec(JsonNode? node) => node is JsonValue v && v.TryGetValue(out decimal d) ? d : 0;

    const int MaxEmployees = 5000;

    // Danh sách nhân viên có mã SVN. Viindoo không có field mã nhân viên: mã nằm ở Thẻ (hr.employee.category, tên thẻ = mã,
    // màn Nhân viên hiện thẻ dưới tên). Tên thẻ bỏ dấu cách ("SVN 0886" -> SVN0886), chỉ nhận SVN + 4 số (bỏ "061", "SVN 00892",
    // "HR Staff"...). Nhân viên không thẻ thì bỏ. 1 mã gắn nhiều nhân viên (bản ghi trùng, VD SVN0892 có 3 bản ghi "Lê Thị Thư"):
    // lấy bản ghi sửa gần nhất (__last_update), bằng nhau thì id nhỏ nhất. Nhân viên đã lưu trữ (nghỉ) Viindoo không trả về.
    public async Task<List<ViindooEmployee>> GetEmployeesAsync()
    {
        var codeByTag = new Dictionary<int, string>();
        foreach (var t in await SearchReadAsync("hr.employee.category", [], ["id", "name"], limit: MaxEmployees))
        {
            string code = new string(Str(t!["name"]).Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
            if (code.Length == 7 && code.StartsWith("SVN") && code[3..].All(char.IsAsciiDigit)) codeByTag[t["id"]!.GetValue<int>()] = code;
        }

        var best = new Dictionary<string, (string updated, int id, ViindooEmployee employee)>();
        foreach (var e in await SearchReadAsync("hr.employee", [], ["id", "name", "work_phone", "category_ids", "__last_update"], limit: MaxEmployees))
        {
            int id = e!["id"]!.GetValue<int>();
            string updated = Str(e["__last_update"]);
            foreach (var tag in e["category_ids"] as JsonArray ?? [])
            {
                if (tag is not JsonValue tv || !tv.TryGetValue(out int tagId) || !codeByTag.TryGetValue(tagId, out string? code)) continue;
                if (best.TryGetValue(code, out var cur) && (string.CompareOrdinal(updated, cur.updated) < 0
                    || (updated == cur.updated && id > cur.id))) continue;
                best[code] = (updated, id, new ViindooEmployee(code, Str(e["name"]), Str(e["work_phone"])));
            }
        }
        return best.Values.Select(b => b.employee).OrderBy(x => x.Code, StringComparer.Ordinal).ToList();
    }

    // domain có thể chứa toán tử "|" / "&" của Odoo. order VD "id desc". offset để phân trang.
    public async Task<JsonArray> SearchReadAsync(string model, object[] domain, string[] fields, int limit, int offset = 0, string? order = null)
    {
        if (limit <= 0) throw new ArgumentOutOfRangeException(nameof(limit), "search_read phải có limit.");
        object kwargs = order == null ? new { domain, fields, limit, offset } : new { domain, fields, limit, offset, order };
        var result = await CallKwAsync(model, "search_read", [], kwargs);
        return result as JsonArray ?? [];
    }

    // Đọc theo id (read, số bản ghi = số id nên không cần limit; chặn tối đa 500 id)
    public async Task<JsonArray> ReadAsync(string model, IEnumerable<int> ids, string[] fields)
    {
        var list = ids.Distinct().ToList();
        if (list.Count == 0) return [];
        if (list.Count > 500) throw new ArgumentOutOfRangeException(nameof(ids), "read tối đa 500 id mỗi lần.");
        var result = await CallKwAsync(model, "read", [list, fields], new { });
        return result as JsonArray ?? [];
    }

    async Task<JsonNode?> CallKwAsync(string model, string method, object[] args, object kwargs, bool write = false)
    {
        if (write ? !WriteMethods.Contains((model, method)) : !ReadMethods.Contains(method))
            throw new InvalidOperationException($"Toast không được gọi {model}.{method} trên Viindoo.");
        var opt = options.CurrentValue;
        if (opt.Url.Length == 0 || opt.Db.Length == 0 || opt.Login.Length == 0 || opt.Password.Length == 0)
            throw new InvalidOperationException("Chưa cấu hình kết nối Viindoo (mục Viindoo: Url, Db, Login, Password).");

        for (int attempt = 0; ; attempt++)
        {
            await EnsureLoginAsync(opt);
            var (result, error) = await PostAsync(opt, "/web/dataset/call_kw", new { model, method, args, kwargs });
            if (error == null) return result;
            // Hết phiên: đăng nhập lại và thử 1 lần nữa
            if (attempt == 0 && error.Contains("Session", StringComparison.OrdinalIgnoreCase))
            {
                loggedIn = false;
                continue;
            }
            throw new InvalidOperationException("Viindoo báo lỗi: " + error);
        }
    }

    async Task EnsureLoginAsync(ViindooRpcOptions opt)
    {
        if (loggedIn) return;
        await loginLock.WaitAsync();
        try
        {
            if (loggedIn) return;
            var (result, error) = await PostAsync(opt, "/web/session/authenticate", new { db = opt.Db, login = opt.Login, password = opt.Password });
            if (error != null || result?["uid"] is not JsonValue uid || !uid.TryGetValue(out int _))
                throw new InvalidOperationException("Đăng nhập Viindoo không được" + (error != null ? ": " + error : " (sai tài khoản / mật khẩu)."));
            loggedIn = true;
        }
        finally
        {
            loginLock.Release();
        }
    }

    async Task<(JsonNode? result, string? error)> PostAsync(ViindooRpcOptions opt, string path, object parameters)
    {
        var http = httpFactory.CreateClient(HttpClientName);
        var response = await http.PostAsJsonAsync(opt.Url.TrimEnd('/') + path, new { jsonrpc = "2.0", method = "call", @params = parameters });
        if (!response.IsSuccessStatusCode) return (null, $"HTTP {(int)response.StatusCode}");
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync());
        if (body?["error"] is JsonNode err)
            return (null, Str(err["data"]?["message"]) is { Length: > 0 } m ? m : Str(err["message"]));
        return (body?["result"], null);
    }

    // Odoo trả false cho trường trống
    public static string Str(JsonNode? node) =>
        node is JsonValue v && v.TryGetValue(out string? s) ? s.Trim() : "";
}
