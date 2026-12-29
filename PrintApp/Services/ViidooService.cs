using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PrintApp.Data;
using PrintApp.Models;

namespace PrintApp.Services;

public class ViidooSearchResult
{
    // Mã Work Order THẬT trên Odoo (field "name" của record khớp được) — có thể KHÁC với chuỗi
    // caller truyền vào SearchAsync, vì domain tìm theo "ilike" (khớp cả khi chỉ gõ 1 phần, VD gõ
    // "04467" vẫn khớp "NM/MO/04467") — dùng field này thay vì echo lại nguyên input của caller khi
    // cần biết ĐÚNG mã WO thật (xem PmcService.LookupWorkOrderAsync).
    public string WorkOrder { get; set; } = "";
    public string ProductCode { get; set; } = "";
    public string? Color { get; set; }
    public decimal? Quantity { get; set; }
    public int? ProductId { get; set; }

    // Loại Rework (field "x_drop_rework_type" trên mrp.production, vd "B") — chỉ có ý nghĩa với
    // các WO Rework, null với WO thường. Dùng để lưu vào SM_SerialNumber_Rework.ReworkType.
    public string? DropReworkType { get; set; }

    // PO Number/Inbound Reference/Warehouse Reference/Delivery Address cho tem Pallet/Carton
    // Delivery — đọc THẲNG theo Work Order từ 4 field riêng trên mrp.production ("x_informationpallet",
    // "x_inboundreferences", "x_warehousereference", "x_deliveryaddress"). Người tạo/PMC tự điền
    // trực tiếp trên Odoo — app chỉ đọc lại, không còn tự quản lý dữ liệu này (xem PmcService, trang
    // /sakura/pmc giờ chỉ HIỂN THỊ lại 4 field này để PMC/LineLeader tiện dò, không sửa được ở đây).
    // null = field trống trên Odoo cho WO này.
    public string? PoNumber { get; set; }
    public string? InboundReference { get; set; }
    public string? WarehouseReference { get; set; }
    public string? DeliveryAddress { get; set; }
}

// 1 dòng Work Order trong danh sách gợi ý ở trang PMC (/sakura/pmc) — xem
// ViidooService.ListRecentWorkOrdersFromOdooAsync.
public class ViidooWorkOrderSummary
{
    public string WorkOrder { get; set; } = "";
    public string ProductCode { get; set; } = "";
    public string? ProductName { get; set; }
    public decimal? Quantity { get; set; }

    // Đọc kèm luôn trong cùng 1 lượt gọi list (xem ViidooService.ListRecentWorkOrdersFromOdooAsync)
    // để hiển thị ở trang /sakura/pmc — KHÔNG cần gọi thêm 1 lần/dòng.
    public string? PoNumber { get; set; }
    public string? InboundReference { get; set; }
    public string? WarehouseReference { get; set; }
    public string? DeliveryAddress { get; set; }
}

// 1 dòng stock.move.line thuộc 1 stock.picking (VD "WH/INT/00107") — xem ViidooService.GetPickingMoveLinesAsync.
public class ViidooPickingMoveLine
{
    public int Id { get; set; }
    public string? LotName { get; set; }
    public decimal QtyDone { get; set; }
    public string? ProductName { get; set; }
    public int? PickingId { get; set; }
    public string? PickingName { get; set; }
    public string? LocationName { get; set; }
    public string? LocationDestName { get; set; }

    // Contact/đối tác của Picking (stock.picking.partner_id, VD "-I/C Entity- Dongguan Sigma
    // Trading") — tự điền sau qua SearchMoveLinesByDomainAsync (gọi thêm 1 lần stock.picking/read
    // theo PickingId, vì stock.move.line KHÔNG có field partner_id riêng).
    public string? Contact { get; set; }
}

// 1 Customer (res.partner) cho ô "Customer" ở tab Create Shipment (/sakura/pmc) — xem
// ViidooService.SearchCustomersAsync. AddressText đã ghép sẵn Street/Street2/City/Zip/Country
// thành 1 khối nhiều dòng, dùng để tự điền Invoice Address/Delivery Address khi chọn Customer.
public class ViidooCustomer
{
    public int Id { get; set; }
    public string DisplayName { get; set; } = "";
    public string? Street { get; set; }
    public string? Street2 { get; set; }
    public string? City { get; set; }
    public string? Zip { get; set; }
    public string? CountryName { get; set; }
    public string AddressText { get; set; } = "";
}

// 1 Product (product.template) cho cột "Product/Description" ở Order Lines, tab Create Shipment
// (/sakura/pmc) — xem ViidooService.SearchProductsAsync. DisplayName trả THẲNG từ Odoo
// (field display_name, đã đúng định dạng "[default_code] name" như trên Odoo UI, không tự ghép).
public class ViidooProduct
{
    public int Id { get; set; }
    public string DisplayName { get; set; } = "";
    public string? DefaultCode { get; set; }
    public string? Name { get; set; }
    public string? UomName { get; set; }
}

// Tra cứu Work Order trên Odoo (mrp.production) — trả về mã sản phẩm, màu, số lượng.
// Dùng chung bởi ViidooController (test endpoint độc lập) và SakuraController
// (chế độ "In qua Work Order" ở Sakura/SnLabel).
public class ViidooService
{
    private readonly HttpClient _httpClient;
    private readonly AppDbContext _db;

    private const string OdooApiUrl = "https://sigmaworldwide.io/web/dataset/call_kw/mrp.production/web_search_read";
    private const string OdooProductReadUrl = "https://sigmaworldwide.io/web/dataset/call_kw/product.product/read";
    private const string OdooProductSearchUrl = "https://sigmaworldwide.io/web/dataset/call_kw/product.product/web_search_read";
    private const string OdooPickingSearchUrl = "https://sigmaworldwide.io/web/dataset/call_kw/stock.picking/web_search_read";
    private const string OdooPickingReadUrl = "https://sigmaworldwide.io/web/dataset/call_kw/stock.picking/read";
    private const string OdooMoveLineSearchUrl = "https://sigmaworldwide.io/web/dataset/call_kw/stock.move.line/web_search_read";
    private const string OdooPartnerSearchUrl = "https://sigmaworldwide.io/web/dataset/call_kw/res.partner/web_search_read";
    private const string OdooProductTemplateSearchUrl = "https://sigmaworldwide.io/web/dataset/call_kw/product.template/web_search_read";

    // Số cấp WO cha tối đa sẽ truy ngược khi tìm màu (tránh lặp vô hạn).
    private const int MaxParentLookupDepth = 5;

    // Danh sách màu hợp lệ của sản phẩm — ĐÃ CHUYỂN xuống SM_Sakura_ProductVariant (xem
    // SerialConfigService.GetActiveColorNamesAsync), không còn hardcode ở đây nữa. Thêm màu mới
    // -> INSERT vào bảng đó, không cần build lại code.
    private readonly SerialConfigService _serialConfig;

    public ViidooService(IHttpClientFactory httpClientFactory, AppDbContext db, SerialConfigService serialConfig)
    {
        _httpClient = httpClientFactory.CreateClient();
        _db = db;
        _serialConfig = serialConfig;
    }

    // Lấy cookie từ bảng SVN_Defect_Cookie (lấy record đầu tiên).
    // Trả về null nếu bảng rỗng.
    private async Task<string?> GetCookieFromDbAsync()
    {
        var record = await _db.SvnDefectCookies.AsNoTracking().FirstOrDefaultAsync();
        return record == null || string.IsNullOrWhiteSpace(record.cookie) ? null : record.cookie;
    }

    // Debug: trả về nguyên record thô (JSON) mà Odoo trả về cho productionCode — dùng để
    // đối chiếu trực tiếp khi nghi ngờ 1 field (vd. product_id) không khớp với Odoo UI.
    public async Task<JsonElement?> GetRawRecordAsync(string productionCode)
    {
        string? cookie = await GetCookieFromDbAsync();
        if (cookie == null)
            throw new SakuraCodedException("odoo.cookieNotConfigured", "Odoo cookie not configured. Please update SVN_Defect_Cookie table.");

        return await SearchProductionRecordAsync(productionCode, cookie);
    }

    // Tra cứu mã sản phẩm + màu sắc + số lượng từ Work Order.
    // - Màu: quét toàn bộ tên sản phẩm, tìm từ trong ValidColors
    // - Nếu không có màu -> truy ngược lên WO cha qua "origin" (tối đa MaxParentLookupDepth cấp)
    // - productCode và quantity luôn lấy từ WO đang tìm kiếm (WO con)
    // Trả về null nếu không tìm thấy Work Order / không có product_id hợp lệ.
    // Ném SakuraCodedException("odoo.cookieNotConfigured", ...) nếu chưa cấu hình cookie.
    //
    // allowCancelled: mặc định false (giữ nguyên hành vi cũ — WO đã huỷ thì chặn luôn, dùng cho
    // MỌI luồng tạo mới/in lần đầu). Truyền true CHỈ khi tra cứu phục vụ REPRINT dữ liệu ĐÃ CÓ SẴN
    // (VD tem Carton Delivery reprint — carton là hàng thật đã sản xuất/đóng gói xong, WO có bị
    // huỷ trên Odoo SAU ĐÓ cũng không được chặn việc in lại tem cho hàng đã tồn tại — xem
    // SakuraService.ReprintCartonLabelAsync).
    public async Task<ViidooSearchResult?> SearchAsync(string productionCode, bool allowCancelled = false)
    {
        string? cookie = await GetCookieFromDbAsync();
        if (cookie == null)
            throw new SakuraCodedException("odoo.cookieNotConfigured", "Odoo cookie not configured. Please update SVN_Defect_Cookie table.");

        var record = await SearchProductionRecordAsync(productionCode, cookie);
        if (record == null) return null;

        if (IsCancelled(record.Value) && !allowCancelled)
            throw new SakuraCodedException("workOrder.cancelled", $"Work Order '{productionCode}' đã bị hủy (cancel) trên Odoo.", new { wo = productionCode });

        string? productDescription = GetProductDescription(record.Value);
        string? productCode = ExtractCodeFromDescription(productDescription);
        decimal? quantity = record.Value.TryGetProperty("product_qty", out var qtyEl) && qtyEl.ValueKind == JsonValueKind.Number
            ? qtyEl.GetDecimal()
            : null;
        int? productId = ExtractProductId(record.Value);

        // "x_drop_rework_type" — Odoo trả về false (JsonValueKind.False) khi field trống, chỉ
        // đọc khi thật sự là chuỗi (vd "B").
        string? dropReworkType = GetStringField(record.Value, "x_drop_rework_type");

        // PO Number/Inbound Reference/Warehouse Reference/Delivery Address đọc từ ĐÚNG record đang
        // tìm (record.Value — WO con thật sự được đóng gói), KHÔNG đi theo currentRecord (có thể bị
        // gán lại thành WO cha ở vòng lặp tìm màu bên dưới) — đây là thông tin CỦA lô hàng đang
        // đóng gói, không phải của WO cha.
        string? poNumber = GetStringField(record.Value, "x_informationpallet");
        string? inboundReference = GetStringField(record.Value, "x_inboundreferences");
        string? warehouseReference = GetStringField(record.Value, "x_warehousereference");
        string? deliveryAddress = GetStringField(record.Value, "x_deliveryaddress");

        if (string.IsNullOrEmpty(productCode)) return null;

        // Mã WO thật khớp được (record.Value["name"]) — có thể khác productionCode nếu caller chỉ
        // gõ 1 phần (ilike). Rơi về nguyên productionCode nếu vì lý do gì đó Odoo không trả "name".
        string resolvedWorkOrder = record.Value.TryGetProperty("name", out var nameEl) && nameEl.ValueKind == JsonValueKind.String
            ? nameEl.GetString() ?? productionCode
            : productionCode;

        // Fetch DUY NHẤT 1 lần cho cả vòng lặp truy ngược WO cha bên dưới — tránh round-trip DB
        // lặp lại mỗi lần gọi ExtractColorFromDescription (bảng SM_Sakura_ProductVariant không đổi
        // giữa các lần gọi trong cùng 1 request).
        var validColors = await _serialConfig.GetActiveColorNamesAsync();
        string? color = ExtractColorFromDescription(productDescription, validColors);

        var currentRecord = record.Value;
        int depth = 0;
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { productionCode };

        while (string.IsNullOrEmpty(color) && depth < MaxParentLookupDepth)
        {
            string? origin = currentRecord.TryGetProperty("origin", out var originEl) && originEl.ValueKind == JsonValueKind.String
                ? originEl.GetString()
                : null;

            if (string.IsNullOrWhiteSpace(origin) || origin.Equals("false", StringComparison.OrdinalIgnoreCase))
                break;

            if (!visited.Add(origin))
                break;

            var parentRecord = await SearchProductionRecordAsync(origin, cookie);
            if (parentRecord == null) break;

            string? parentDescription = GetProductDescription(parentRecord.Value);
            color = ExtractColorFromDescription(parentDescription, validColors);
            currentRecord = parentRecord.Value;
            depth++;
        }

        return new ViidooSearchResult
        {
            WorkOrder = resolvedWorkOrder,
            ProductCode = productCode, Color = color, Quantity = quantity, ProductId = productId, DropReworkType = dropReworkType,
            PoNumber = poNumber, InboundReference = inboundReference, WarehouseReference = warehouseReference, DeliveryAddress = deliveryAddress
        };
    }

    // Đọc 1 field kiểu Text/Char trên record Odoo — trả về null khi field trống ("false", kiểu
    // JsonValueKind.False, chuẩn Odoo trả cho field rỗng) hoặc không tồn tại, chỉ trả chuỗi khi
    // thật sự là JsonValueKind.String.
    private static string? GetStringField(JsonElement record, string fieldName) =>
        record.TryGetProperty(fieldName, out var el) && el.ValueKind == JsonValueKind.String
            ? el.GetString()
            : null;

    // Danh sách WO gợi ý cho trang PMC (/sakura/pmc) — quét mrp.production, lọc theo mã sản phẩm
    // chứa "RM15A" hoặc "C54" (2 dòng sản phẩm hiện đang cần PMC nhập Pallet Info), loại trừ WO đã
    // huỷ trên Odoo. Loại các biến thể Rework (mã sản phẩm chứa "RW", VD "RM15A-1000RW") ngay ở
    // phía C# sau khi có ProductCode đầy đủ. Giới hạn 300 record mới nhất (order theo id desc) —
    // PMC còn có ô tra WO thủ công riêng cho các trường hợp ngoài danh sách này (xem
    // SakuraController Pmc*).
    //
    // Domain "product_id" + "ilike" (KHÔNG phải "product_id.default_code") đã được người dùng tự
    // xác nhận bằng cách bắt request thật từ Odoo Web UI (search theo mã sản phẩm) — Odoo tự tra
    // theo display name (bao gồm cả mã trong ngoặc vuông) khi ilike trên field many2one.
    //
    // dateFrom/dateTo (nếu có): lọc theo "date_planned_start" — coi là mốc NGÀY theo giờ Việt Nam
    // (UTC+7), tự trừ 7h để đổi sang UTC trước khi gửi domain (Odoo so sánh Datetime theo UTC,
    // không theo context.tz — đã đối chiếu với mốc tuần "...17:00:00" trong response web_read_group
    // thật của Odoo, đúng bằng nửa đêm giờ VN quy đổi UTC). dateTo là mốc NGÀY cuối cùng ĐƯỢC TÍNH
    // (inclusive) — tự +1 ngày rồi dùng "<" để bao trọn hết ngày đó.
    public async Task<List<ViidooWorkOrderSummary>> ListRecentWorkOrdersFromOdooAsync(DateTime? dateFrom = null, DateTime? dateTo = null)
    {
        string? cookie = await GetCookieFromDbAsync();
        if (cookie == null)
            throw new SakuraCodedException("odoo.cookieNotConfigured", "Odoo cookie not configured. Please update SVN_Defect_Cookie table.");

        const string OdooDateTimeFormat = "yyyy-MM-dd HH:mm:ss";
        const int VietnamUtcOffsetHours = 7;

        // Domain phẳng — nhiều điều kiện ở cùng cấp mặc định AND với nhau (chuẩn Odoo domain), chỉ
        // cần "|" tường minh cho đúng 2 điều kiện OR ngay sau nó (RM15A hoặc C54).
        var domain = new List<object>
        {
            new object[] { "state", "!=", "cancel" },
            "|",
            new object[] { "product_id", "ilike", "RM15A" },
            new object[] { "product_id", "ilike", "C54" }
        };
        if (dateFrom.HasValue)
            domain.Add(new object[] { "date_planned_start", ">=", dateFrom.Value.Date.AddHours(-VietnamUtcOffsetHours).ToString(OdooDateTimeFormat) });
        if (dateTo.HasValue)
            domain.Add(new object[] { "date_planned_start", "<", dateTo.Value.Date.AddDays(1).AddHours(-VietnamUtcOffsetHours).ToString(OdooDateTimeFormat) });

        string domainJson = JsonSerializer.Serialize(domain);

        string finalJson = $@"
    {{
        ""id"": 555555570,
        ""jsonrpc"": ""2.0"",
        ""method"": ""call"",
        ""params"": {{
            ""model"": ""mrp.production"",
            ""method"": ""web_search_read"",
            ""args"": [],
            ""kwargs"": {{
                ""limit"": 300,
                ""offset"": 0,
                ""order"": ""id desc"",
                ""context"": {{
                    ""lang"": ""vi_VN"",
                    ""tz"": ""Asia/Ho_Chi_Minh"",
                    ""uid"": 2,
                    ""allowed_company_ids"": [1],
                    ""bin_size"": true,
                    ""default_company_id"": 1
                }},
                ""count_limit"": 10001,
                ""domain"": {domainJson},
                ""fields"": [
                    ""name"", ""product_id"", ""product_qty"", ""state"",
                    ""x_informationpallet"", ""x_inboundreferences"", ""x_warehousereference"", ""x_deliveryaddress""
                ]
            }}
        }}
    }}";

        var jsonContent = new StringContent(finalJson, Encoding.UTF8, "application/json");
        using var request = new HttpRequestMessage(HttpMethod.Post, OdooApiUrl) { Content = jsonContent };
        request.Headers.Add("Cookie", cookie);

        var response = await _httpClient.SendAsync(request);
        response.EnsureSuccessStatusCode();

        string responseBody = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(responseBody);
        var root = doc.RootElement;

        if (root.TryGetProperty("error", out var error))
        {
            Console.WriteLine($"Odoo returned error: {error}");
            return new List<ViidooWorkOrderSummary>();
        }

        if (!root.TryGetProperty("result", out var result) ||
            !result.TryGetProperty("records", out var records) ||
            records.ValueKind != JsonValueKind.Array)
        {
            return new List<ViidooWorkOrderSummary>();
        }

        var list = new List<ViidooWorkOrderSummary>();
        foreach (var rec in records.EnumerateArray())
        {
            if (!rec.TryGetProperty("name", out var nameEl) || nameEl.ValueKind != JsonValueKind.String)
                continue;

            string? description = GetProductDescription(rec);
            string? productCode = ExtractCodeFromDescription(description);
            if (string.IsNullOrEmpty(productCode)) continue;
            if (productCode.Contains("RW", StringComparison.OrdinalIgnoreCase)) continue;

            decimal? qty = rec.TryGetProperty("product_qty", out var qtyEl) && qtyEl.ValueKind == JsonValueKind.Number
                ? qtyEl.GetDecimal()
                : null;

            list.Add(new ViidooWorkOrderSummary
            {
                WorkOrder = nameEl.GetString() ?? "",
                ProductCode = productCode,
                ProductName = description,
                Quantity = qty,
                PoNumber = GetStringField(rec, "x_informationpallet"),
                InboundReference = GetStringField(rec, "x_inboundreferences"),
                WarehouseReference = GetStringField(rec, "x_warehousereference"),
                DeliveryAddress = GetStringField(rec, "x_deliveryaddress")
            });
        }

        return list;
    }

    // Tìm Customer (res.partner) cho ô "Customer" ở tab Create Shipment (/sakura/pmc) — autocomplete
    // kiểu Odoo: gõ tới đâu lọc tới đó theo display_name (ilike), search rỗng -> trả về N record đầu
    // (giống lúc bấm vào ô Customer trên Odoo là hiện sẵn danh sách, chưa gõ gì). Chọn xong FE tự
    // điền Customer + Invoice/Delivery Address từ AddressText (xem PmcService.SearchCustomersAsync).
    public async Task<List<ViidooCustomer>> SearchCustomersAsync(string? search, int limit = 20)
    {
        string? cookie = await GetCookieFromDbAsync();
        if (cookie == null)
            throw new SakuraCodedException("odoo.cookieNotConfigured", "Odoo cookie not configured. Please update SVN_Defect_Cookie table.");

        var domain = new List<object>();
        if (!string.IsNullOrWhiteSpace(search))
            domain.Add(new object[] { "display_name", "ilike", search.Trim() });
        string domainJson = JsonSerializer.Serialize(domain);

        string finalJson = $@"
    {{
        ""id"": 555555580,
        ""jsonrpc"": ""2.0"",
        ""method"": ""call"",
        ""params"": {{
            ""model"": ""res.partner"",
            ""method"": ""web_search_read"",
            ""args"": [],
            ""kwargs"": {{
                ""limit"": {limit},
                ""offset"": 0,
                ""order"": ""display_name"",
                ""context"": {{
                    ""lang"": ""vi_VN"",
                    ""tz"": ""Asia/Ho_Chi_Minh"",
                    ""uid"": 2,
                    ""allowed_company_ids"": [1]
                }},
                ""count_limit"": {limit},
                ""domain"": {domainJson},
                ""fields"": [""display_name"", ""street"", ""street2"", ""city"", ""zip"", ""country_id""]
            }}
        }}
    }}";

        var jsonContent = new StringContent(finalJson, Encoding.UTF8, "application/json");
        using var request = new HttpRequestMessage(HttpMethod.Post, OdooPartnerSearchUrl) { Content = jsonContent };
        request.Headers.Add("Cookie", cookie);

        var response = await _httpClient.SendAsync(request);
        response.EnsureSuccessStatusCode();

        string responseBody = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(responseBody);
        var root = doc.RootElement;

        if (root.TryGetProperty("error", out var error))
        {
            Console.WriteLine($"Odoo returned error: {error}");
            return new List<ViidooCustomer>();
        }

        if (!root.TryGetProperty("result", out var result) ||
            !result.TryGetProperty("records", out var records) ||
            records.ValueKind != JsonValueKind.Array)
        {
            return new List<ViidooCustomer>();
        }

        var list = new List<ViidooCustomer>();
        foreach (var rec in records.EnumerateArray())
        {
            if (!rec.TryGetProperty("id", out var idEl) || idEl.ValueKind != JsonValueKind.Number)
                continue;
            if (!rec.TryGetProperty("display_name", out var nameEl) || nameEl.ValueKind != JsonValueKind.String)
                continue;

            string? street = GetStringField(rec, "street");
            string? street2 = GetStringField(rec, "street2");
            string? city = GetStringField(rec, "city");
            string? zip = GetStringField(rec, "zip");
            string? country = GetArrayElementName(rec, "country_id");

            var addressLines = new List<string>();
            if (!string.IsNullOrWhiteSpace(street)) addressLines.Add(street!);
            if (!string.IsNullOrWhiteSpace(street2)) addressLines.Add(street2!);
            string cityZip = string.Join(" ", new[] { city, zip }.Where(s => !string.IsNullOrWhiteSpace(s)));
            if (!string.IsNullOrWhiteSpace(cityZip)) addressLines.Add(cityZip);
            if (!string.IsNullOrWhiteSpace(country)) addressLines.Add(country!);

            list.Add(new ViidooCustomer
            {
                Id = idEl.GetInt32(),
                DisplayName = nameEl.GetString() ?? "",
                Street = street,
                Street2 = street2,
                City = city,
                Zip = zip,
                CountryName = country,
                AddressText = string.Join("\n", addressLines)
            });
        }

        return list;
    }

    // Tìm Product (product.template) cho cột "Product/Description" ở Order Lines, tab Create
    // Shipment — autocomplete kiểu Odoo giống Customer (gõ tới đâu lọc tới đó, search rỗng -> trả về
    // N record đầu). LỌC theo "default_code" HOẶC "name" ilike (KHÔNG lọc theo "display_name" —
    // display_name là field computed không stored trên product.template, domain search trên field
    // này silently trả về rỗng/lỗi trên Odoo, dù đọc display_name để HIỂN THỊ (fields bên dưới) vẫn
    // hoạt động bình thường — đây chính là lý do gõ chữ không lọc được kết quả trước đó). display_name
    // trả THẲNG từ Odoo (đã đúng định dạng "[default_code] name") nên KHÔNG cần gọi thêm
    // product.template/read để tự ghép chuỗi — xem PmcService.SearchProductsAsync.
    public async Task<List<ViidooProduct>> SearchProductsAsync(string? search, int limit = 20)
    {
        string? cookie = await GetCookieFromDbAsync();
        if (cookie == null)
            throw new SakuraCodedException("odoo.cookieNotConfigured", "Odoo cookie not configured. Please update SVN_Defect_Cookie table.");

        var domain = new List<object>();
        if (!string.IsNullOrWhiteSpace(search))
        {
            string s = search.Trim();
            domain.Add("|");
            domain.Add(new object[] { "default_code", "ilike", s });
            domain.Add(new object[] { "name", "ilike", s });
        }
        string domainJson = JsonSerializer.Serialize(domain);

        string finalJson = $@"
    {{
        ""id"": 555555581,
        ""jsonrpc"": ""2.0"",
        ""method"": ""call"",
        ""params"": {{
            ""model"": ""product.template"",
            ""method"": ""web_search_read"",
            ""args"": [],
            ""kwargs"": {{
                ""limit"": {limit},
                ""offset"": 0,
                ""order"": ""name"",
                ""context"": {{
                    ""lang"": ""vi_VN"",
                    ""tz"": ""Asia/Ho_Chi_Minh"",
                    ""uid"": 2,
                    ""allowed_company_ids"": [1]
                }},
                ""count_limit"": {limit},
                ""domain"": {domainJson},
                ""fields"": [""display_name"", ""default_code"", ""name"", ""uom_id""]
            }}
        }}
    }}";

        var jsonContent = new StringContent(finalJson, Encoding.UTF8, "application/json");
        using var request = new HttpRequestMessage(HttpMethod.Post, OdooProductTemplateSearchUrl) { Content = jsonContent };
        request.Headers.Add("Cookie", cookie);

        var response = await _httpClient.SendAsync(request);
        response.EnsureSuccessStatusCode();

        string responseBody = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(responseBody);
        var root = doc.RootElement;

        if (root.TryGetProperty("error", out var error))
        {
            Console.WriteLine($"Odoo returned error: {error}");
            return new List<ViidooProduct>();
        }

        if (!root.TryGetProperty("result", out var result) ||
            !result.TryGetProperty("records", out var records) ||
            records.ValueKind != JsonValueKind.Array)
        {
            return new List<ViidooProduct>();
        }

        var products = new List<ViidooProduct>();
        foreach (var rec in records.EnumerateArray())
        {
            if (!rec.TryGetProperty("id", out var idEl) || idEl.ValueKind != JsonValueKind.Number)
                continue;
            if (!rec.TryGetProperty("display_name", out var nameEl) || nameEl.ValueKind != JsonValueKind.String)
                continue;

            products.Add(new ViidooProduct
            {
                Id = idEl.GetInt32(),
                DisplayName = nameEl.GetString() ?? "",
                DefaultCode = GetStringField(rec, "default_code"),
                Name = GetStringField(rec, "name"),
                UomName = GetArrayElementName(rec, "uom_id")
            });
        }

        return products;
    }

    // Tra WO -> trả về NGUYÊN chuỗi mô tả sản phẩm (product_id[1] thô từ Odoo, vd
    // "[WSS03-00307] Back Panel- Semi-finished product - Sakura Green") — dùng cho biến
    // {product} của tem LotWip (ExternalPrintController). Trả về null nếu không tìm thấy WO.
    public async Task<string?> GetProductNameByWorkOrderAsync(string productionCode)
    {
        string? cookie = await GetCookieFromDbAsync();
        if (cookie == null)
            throw new SakuraCodedException("odoo.cookieNotConfigured", "Odoo cookie not configured. Please update SVN_Defect_Cookie table.");

        var record = await SearchProductionRecordAsync(productionCode, cookie);
        if (record == null) return null;

        if (IsCancelled(record.Value))
            throw new SakuraCodedException("workOrder.cancelled", $"Work Order '{productionCode}' đã bị hủy (cancel) trên Odoo.", new { wo = productionCode });

        return GetProductDescription(record.Value);
    }

    // Tra WO -> lấy product_id (dùng lại SearchAsync) -> gọi product.product/read để lấy
    // mã EAN (x_custcode). Dùng cho bước "Check EAN" ở Process (SnLabel): người vận hành
    // quét mã EAN trên sản phẩm, so khớp với mã trả về từ Odoo.
    // Trả về null nếu không tìm thấy WO, WO không có product_id, hoặc sản phẩm không có x_custcode.
    public async Task<string?> GetEanByWorkOrderAsync(string productionCode)
    {
        var result = await SearchAsync(productionCode);
        if (result?.ProductId is not int productId) return null;

        return await GetProductEanAsync(productId);
    }

    // Gọi Odoo read trên product.product theo productId, trả về x_custcode (mã EAN) hoặc
    // null nếu sản phẩm không có field này / không tìm thấy.
    public async Task<string?> GetProductEanAsync(int productId)
    {
        string? cookie = await GetCookieFromDbAsync();
        if (cookie == null)
            throw new SakuraCodedException("odoo.cookieNotConfigured", "Odoo cookie not configured. Please update SVN_Defect_Cookie table.");

        string finalJson = $@"
    {{
        ""id"": 555555556,
        ""jsonrpc"": ""2.0"",
        ""method"": ""call"",
        ""params"": {{
            ""model"": ""product.product"",
            ""method"": ""read"",
            ""args"": [[{productId}], [""x_custcode""]],
            ""kwargs"": {{
                ""context"": {{
                    ""lang"": ""vi_VN"",
                    ""tz"": ""Asia/Ho_Chi_Minh"",
                    ""uid"": 2,
                    ""allowed_company_ids"": [1]
                }}
            }}
        }}
    }}";

        var jsonContent = new StringContent(finalJson, Encoding.UTF8, "application/json");

        using var request = new HttpRequestMessage(HttpMethod.Post, OdooProductReadUrl) { Content = jsonContent };
        request.Headers.Add("Cookie", cookie);

        var response = await _httpClient.SendAsync(request);
        response.EnsureSuccessStatusCode();

        string responseBody = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(responseBody);
        var root = doc.RootElement;

        if (root.TryGetProperty("error", out var error))
        {
            Console.WriteLine($"Odoo returned error: {error}");
            return null;
        }

        // read() trả result là mảng record thẳng (khác web_search_read có wrapper "records").
        if (!root.TryGetProperty("result", out var result) ||
            result.ValueKind != JsonValueKind.Array ||
            result.GetArrayLength() == 0)
        {
            return null;
        }

        var record = result[0];
        if (record.TryGetProperty("x_custcode", out var eanEl) && eanEl.ValueKind == JsonValueKind.String)
        {
            string? ean = eanEl.GetString();
            return string.IsNullOrWhiteSpace(ean) ? null : ean;
        }

        return null;
    }

    // Gọi Odoo read trên product.product theo productId, lấy field "description" (Odoo trả về
    // dạng HTML thô, VD "<pre>Address: Floship c/o GEO Yuen Long Distribution Centre HK
    // (Remarkable HK20) Lot 1, Tin Ha Road, Lau Fau Shan, NT, Hong Kong</pre>") rồi cắt lấy phần
    // SAU "Address:" (xem ExtractDeliveryAddressFromDescription). Trả về null nếu sản phẩm không
    // có field này / không tìm thấy / description không chứa dòng "Address:".
    public async Task<string?> GetProductDeliveryAddressAsync(int productId)
    {
        string? cookie = await GetCookieFromDbAsync();
        if (cookie == null)
            throw new SakuraCodedException("odoo.cookieNotConfigured", "Odoo cookie not configured. Please update SVN_Defect_Cookie table.");

        string finalJson = $@"
    {{
        ""id"": 555555563,
        ""jsonrpc"": ""2.0"",
        ""method"": ""call"",
        ""params"": {{
            ""model"": ""product.product"",
            ""method"": ""read"",
            ""args"": [[{productId}], [""description""]],
            ""kwargs"": {{
                ""context"": {{
                    ""lang"": ""vi_VN"",
                    ""tz"": ""Asia/Ho_Chi_Minh"",
                    ""uid"": 2,
                    ""allowed_company_ids"": [1]
                }}
            }}
        }}
    }}";

        var jsonContent = new StringContent(finalJson, Encoding.UTF8, "application/json");

        using var request = new HttpRequestMessage(HttpMethod.Post, OdooProductReadUrl) { Content = jsonContent };
        request.Headers.Add("Cookie", cookie);

        var response = await _httpClient.SendAsync(request);
        response.EnsureSuccessStatusCode();

        string responseBody = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(responseBody);
        var root = doc.RootElement;

        if (root.TryGetProperty("error", out var error))
        {
            Console.WriteLine($"Odoo returned error: {error}");
            return null;
        }

        if (!root.TryGetProperty("result", out var result) ||
            result.ValueKind != JsonValueKind.Array ||
            result.GetArrayLength() == 0)
        {
            return null;
        }

        var record = result[0];
        if (!record.TryGetProperty("description", out var descEl) || descEl.ValueKind != JsonValueKind.String)
            return null;

        return ExtractDeliveryAddressFromDescription(descEl.GetString());
    }

    // "<pre>Address: Floship c/o GEO Yuen Long Distribution Centre HK\n(Remarkable HK20)\nLot 1,
    // Tin Ha Road, Lau Fau Shan, NT, Hong Kong</pre>" -> "Floship c/o GEO Yuen Long Distribution
    // Centre HK\n(Remarkable HK20)\nLot 1, Tin Ha Road, Lau Fau Shan, NT, Hong Kong". Bỏ mọi thẻ
    // HTML, gộp khoảng trắng/tab THỪA TRONG TỪNG DÒNG, rồi cắt lấy phần SAU "Address:" (không
    // phân biệt hoa/thường). Trả về null nếu description rỗng hoặc không chứa dòng "Address:" nào
    // (VD sản phẩm KF không có field này).
    //
    // ⚠ FIX BUG: bản cũ dùng Regex.Replace(..., @"\s+", " ") để gộp khoảng trắng thừa — nhưng \s
    // khớp LUÔN cả \n, nên xoá sạch mọi xuống dòng của Odoo (description lưu dạng "<pre>" — xuống
    // dòng trong đó là CHỦ Ý người nhập, VD địa chỉ giao hàng nhiều dòng), khiến địa chỉ tới tay
    // FormatZplDeliveryAddress (SakuraService.cs) đã bị dồn thành 1 dòng dài từ trước, không còn
    // \n/\r\n nào để convert thành "\&" trên tem nữa. Giờ CHỈ gộp khoảng trắng THEO TỪNG DÒNG
    // (split theo \n trước, xử lý riêng từng dòng), giữ nguyên ranh giới dòng gốc.
    private static string? ExtractDeliveryAddressFromDescription(string? descriptionHtml)
    {
        if (string.IsNullOrWhiteSpace(descriptionHtml)) return null;

        // Đổi thẻ <br>/<br/>/<br /> thành \n TRƯỚC KHI xoá các thẻ HTML còn lại — người dùng sửa
        // description qua trình soạn thảo rich-text bình thường trên Odoo (không phải chế độ xem
        // mã HTML thô) rất có thể lưu dấu xuống dòng dưới dạng thẻ <br> chứ không phải ký tự \n
        // thật; nếu không đổi trước, bước xoá thẻ HTML bên dưới sẽ biến <br> thành 1 khoảng trắng,
        // xoá mất ranh giới dòng y hệt lỗi cũ với \s+.
        string text = Regex.Replace(descriptionHtml, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);

        // Đánh dấu xuống dòng thủ công "/n" (2 ký tự literal, KHÔNG phải \n thật) — cho người nhập
        // description trên Odoo 1 cách CHẮC CHẮN chỉ định chỗ ngắt dòng, không phụ thuộc field đó
        // có hỗ trợ Enter/rich-text hay không (VD field chỉ nhận text 1 dòng). Gõ literally "/n"
        // vào đúng chỗ muốn xuống dòng, VD "...Centre HK/n(Remarkable HK10)/nLot 1, ...".
        text = text.Replace("/n", "\n");

        text = Regex.Replace(text, "<[^>]+>", " ");
        text = System.Net.WebUtility.HtmlDecode(text);

        var match = Regex.Match(text, @"Address\s*:\s*(.+)", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (!match.Success) return null;

        string[] lines = match.Groups[1].Value
            .Replace("\r\n", "\n").Replace("\r", "\n")
            .Split('\n')
            .Select(line => Regex.Replace(line, @"[ \t]+", " ").Trim())
            .Where(line => line.Length > 0)
            .ToArray();

        string address = string.Join("\n", lines);
        return address.Length == 0 ? null : address;
    }

    // Tra ngược từ mã EAN (x_custcode) -> sản phẩm (product.product) sở hữu mã đó -> màu (quét
    // display_name tìm Green/Blue/Pink, giống ExtractColorFromDescription dùng cho WO). Dùng ở
    // bước "Check Color & EAN" của trạm Rework: người vận hành quét EAN trên sản phẩm thật, đối
    // chiếu màu suy ra được với màu của Work Order đang chọn — KHÔNG dựa vào product_id của WO
    // (để phát hiện được trường hợp quét nhầm EAN của sản phẩm khác màu).
    // Trả về null nếu không tìm thấy sản phẩm nào có EAN này, hoặc tên sản phẩm không chứa màu.
    public async Task<string?> GetProductColorByEanAsync(string ean)
    {
        string? cookie = await GetCookieFromDbAsync();
        if (cookie == null)
            throw new SakuraCodedException("odoo.cookieNotConfigured", "Odoo cookie not configured. Please update SVN_Defect_Cookie table.");

        string safeEan = JsonSerializer.Serialize(ean);
        string finalJson = $@"
    {{
        ""id"": 555555558,
        ""jsonrpc"": ""2.0"",
        ""method"": ""call"",
        ""params"": {{
            ""model"": ""product.product"",
            ""method"": ""web_search_read"",
            ""args"": [],
            ""kwargs"": {{
                ""limit"": 1,
                ""offset"": 0,
                ""order"": """",
                ""context"": {{
                    ""lang"": ""vi_VN"",
                    ""tz"": ""Asia/Ho_Chi_Minh"",
                    ""uid"": 2,
                    ""allowed_company_ids"": [1]
                }},
                ""count_limit"": 1,
                ""domain"": [[""x_custcode"", ""="", {safeEan}]],
                ""fields"": [""display_name""]
            }}
        }}
    }}";

        var jsonContent = new StringContent(finalJson, Encoding.UTF8, "application/json");

        using var request = new HttpRequestMessage(HttpMethod.Post, OdooProductSearchUrl) { Content = jsonContent };
        request.Headers.Add("Cookie", cookie);

        var response = await _httpClient.SendAsync(request);
        response.EnsureSuccessStatusCode();

        string responseBody = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(responseBody);
        var root = doc.RootElement;

        if (root.TryGetProperty("error", out var error))
        {
            Console.WriteLine($"Odoo returned error: {error}");
            return null;
        }

        if (!root.TryGetProperty("result", out var result) ||
            !result.TryGetProperty("records", out var records) ||
            records.ValueKind != JsonValueKind.Array ||
            records.GetArrayLength() == 0)
        {
            return null;
        }

        var record = records[0];
        string? displayName = record.TryGetProperty("display_name", out var nameEl) && nameEl.ValueKind == JsonValueKind.String
            ? nameEl.GetString()
            : null;

        var validColors = await _serialConfig.GetActiveColorNamesAsync();
        return ExtractColorFromDescription(displayName, validColors);
    }

    // Tra stock.picking theo code (VD "WH/INT/00107") -> lấy toàn bộ dòng stock.move.line
    // thuộc picking đó (lot, số lượng, sản phẩm, kho nguồn/đích). Trả về list rỗng nếu
    // không tìm thấy picking hoặc picking không có move line nào.
    public async Task<List<ViidooPickingMoveLine>> GetPickingMoveLinesAsync(string pickingCode)
    {
        string? cookie = await GetCookieFromDbAsync();
        if (cookie == null)
            throw new SakuraCodedException("odoo.cookieNotConfigured", "Odoo cookie not configured. Please update SVN_Defect_Cookie table.");

        int? pickingId = await SearchPickingIdAsync(pickingCode, cookie);
        if (pickingId == null) return new List<ViidooPickingMoveLine>();

        return await SearchMoveLinesByDomainAsync($@"[[""picking_id"", ""="", {pickingId.Value}]]", cookie);
    }

    // Tra ngược theo Lot Number (VD "20260803-001") -> lấy toàn bộ dòng stock.move.line có lot
    // này — CÓ THỂ thuộc nhiều Picking khác nhau nếu lot đã qua nhiều lần chuyển kho (VD nhập kho
    // rồi lại xuất kho), nên trả về hết chứ không chỉ 1 picking. Trả về list rỗng nếu không tìm
    // thấy lot nào khớp.
    public async Task<List<ViidooPickingMoveLine>> GetMoveLinesByLotNameAsync(string lotName)
    {
        string? cookie = await GetCookieFromDbAsync();
        if (cookie == null)
            throw new SakuraCodedException("odoo.cookieNotConfigured", "Odoo cookie not configured. Please update SVN_Defect_Cookie table.");

        string safeLot = JsonSerializer.Serialize(lotName);
        return await SearchMoveLinesByDomainAsync($@"[[""lot_id.name"", ""="", {safeLot}]]", cookie);
    }

    // Gọi Odoo web_search_read trên stock.picking theo "name" (đúng chuỗi, VD "WH/INT/00107"),
    // trả về id của picking hoặc null nếu không tìm thấy.
    private async Task<int?> SearchPickingIdAsync(string pickingCode, string cookie)
    {
        string safeCode = JsonSerializer.Serialize(pickingCode);

        string finalJson = $@"
    {{
        ""id"": 555555559,
        ""jsonrpc"": ""2.0"",
        ""method"": ""call"",
        ""params"": {{
            ""model"": ""stock.picking"",
            ""method"": ""web_search_read"",
            ""args"": [],
            ""kwargs"": {{
                ""limit"": 1,
                ""offset"": 0,
                ""order"": """",
                ""context"": {{
                    ""lang"": ""vi_VN"",
                    ""tz"": ""Asia/Ho_Chi_Minh"",
                    ""uid"": 2,
                    ""allowed_company_ids"": [1]
                }},
                ""count_limit"": 1,
                ""domain"": [[""name"", ""="", {safeCode}]],
                ""fields"": [""name""]
            }}
        }}
    }}";

        var jsonContent = new StringContent(finalJson, Encoding.UTF8, "application/json");

        using var request = new HttpRequestMessage(HttpMethod.Post, OdooPickingSearchUrl) { Content = jsonContent };
        request.Headers.Add("Cookie", cookie);

        var response = await _httpClient.SendAsync(request);
        response.EnsureSuccessStatusCode();

        string responseBody = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(responseBody);
        var root = doc.RootElement;

        if (root.TryGetProperty("error", out var error))
        {
            Console.WriteLine($"Odoo returned error: {error}");
            return null;
        }

        if (!root.TryGetProperty("result", out var result) ||
            !result.TryGetProperty("records", out var records) ||
            records.ValueKind != JsonValueKind.Array ||
            records.GetArrayLength() == 0)
        {
            return null;
        }

        var record = records[0];
        return record.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.Number
            ? idEl.GetInt32()
            : null;
    }

    // Gọi Odoo web_search_read trên stock.move.line theo 1 domain bất kỳ (VD lọc theo picking_id
    // hoặc theo lot_id.name), trả về mọi dòng khớp (lot, sản phẩm, số lượng, kho nguồn/đích).
    // domainJson PHẢI là JSON hợp lệ dạng mảng domain Odoo (VD @"[[""picking_id"", ""="", 123]]") —
    // caller chịu trách nhiệm tự escape giá trị qua JsonSerializer.Serialize trước khi nối chuỗi.
    private async Task<List<ViidooPickingMoveLine>> SearchMoveLinesByDomainAsync(string domainJson, string cookie)
    {
        string finalJson = $@"
    {{
        ""id"": 555555560,
        ""jsonrpc"": ""2.0"",
        ""method"": ""call"",
        ""params"": {{
            ""model"": ""stock.move.line"",
            ""method"": ""web_search_read"",
            ""args"": [],
            ""kwargs"": {{
                ""limit"": 500,
                ""offset"": 0,
                ""order"": """",
                ""context"": {{
                    ""lang"": ""vi_VN"",
                    ""tz"": ""Asia/Ho_Chi_Minh"",
                    ""uid"": 2,
                    ""allowed_company_ids"": [1]
                }},
                ""count_limit"": 10001,
                ""domain"": {domainJson},
                ""fields"": [""lot_id"", ""qty_done"", ""product_id"", ""picking_id"", ""location_id"", ""location_dest_id""]
            }}
        }}
    }}";

        var jsonContent = new StringContent(finalJson, Encoding.UTF8, "application/json");

        using var request = new HttpRequestMessage(HttpMethod.Post, OdooMoveLineSearchUrl) { Content = jsonContent };
        request.Headers.Add("Cookie", cookie);

        var response = await _httpClient.SendAsync(request);
        response.EnsureSuccessStatusCode();

        string responseBody = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(responseBody);
        var root = doc.RootElement;

        if (root.TryGetProperty("error", out var error))
        {
            Console.WriteLine($"Odoo returned error: {error}");
            return new List<ViidooPickingMoveLine>();
        }

        if (!root.TryGetProperty("result", out var result) ||
            !result.TryGetProperty("records", out var records) ||
            records.ValueKind != JsonValueKind.Array)
        {
            return new List<ViidooPickingMoveLine>();
        }

        var lines = new List<ViidooPickingMoveLine>();
        foreach (var record in records.EnumerateArray())
        {
            lines.Add(new ViidooPickingMoveLine
            {
                Id = record.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.Number ? idEl.GetInt32() : 0,
                LotName = GetArrayElementName(record, "lot_id"),
                QtyDone = record.TryGetProperty("qty_done", out var qtyEl) && qtyEl.ValueKind == JsonValueKind.Number ? qtyEl.GetDecimal() : 0m,
                ProductName = GetArrayElementName(record, "product_id"),
                PickingId = GetArrayElementId(record, "picking_id"),
                PickingName = GetArrayElementName(record, "picking_id"),
                LocationName = GetArrayElementName(record, "location_id"),
                LocationDestName = GetArrayElementName(record, "location_dest_id"),
            });
        }

        // Điền "Contact" (stock.picking.partner_id) cho từng dòng — stock.move.line KHÔNG có field
        // partner_id riêng, phải tra thêm qua stock.picking/read. Gộp 1 lần cho MỌI PickingId khác
        // nhau trong lines (thường chỉ 1 picking nếu tra theo Picking Name, có thể nhiều nếu tra
        // theo Lot Number — lot đã qua nhiều lần chuyển kho).
        var pickingIds = lines.Where(l => l.PickingId.HasValue).Select(l => l.PickingId!.Value).Distinct().ToList();
        if (pickingIds.Count > 0)
        {
            var partnerNames = await GetPickingPartnerNamesAsync(pickingIds, cookie);
            foreach (var line in lines)
            {
                if (line.PickingId.HasValue && partnerNames.TryGetValue(line.PickingId.Value, out var partnerName))
                    line.Contact = partnerName;
            }
        }

        return lines;
    }

    // Gọi Odoo read() trên stock.picking theo danh sách Id, trả về map Id -> tên Contact
    // (partner_id[1]). Best-effort: lỗi mạng/Odoo trả về map rỗng, KHÔNG ném exception (Contact
    // chỉ là field bổ sung hiển thị, không được làm hỏng cả kết quả tra move lines).
    private async Task<Dictionary<int, string?>> GetPickingPartnerNamesAsync(List<int> pickingIds, string cookie)
    {
        var result = new Dictionary<int, string?>();
        string idsJson = JsonSerializer.Serialize(pickingIds);

        string finalJson = $@"
    {{
        ""id"": 555555561,
        ""jsonrpc"": ""2.0"",
        ""method"": ""call"",
        ""params"": {{
            ""model"": ""stock.picking"",
            ""method"": ""read"",
            ""args"": [{idsJson}, [""partner_id""]],
            ""kwargs"": {{
                ""context"": {{
                    ""lang"": ""vi_VN"",
                    ""tz"": ""Asia/Ho_Chi_Minh"",
                    ""uid"": 2,
                    ""allowed_company_ids"": [1]
                }}
            }}
        }}
    }}";

        try
        {
            var jsonContent = new StringContent(finalJson, Encoding.UTF8, "application/json");
            using var request = new HttpRequestMessage(HttpMethod.Post, OdooPickingReadUrl) { Content = jsonContent };
            request.Headers.Add("Cookie", cookie);

            var response = await _httpClient.SendAsync(request);
            response.EnsureSuccessStatusCode();

            string responseBody = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(responseBody);
            var root = doc.RootElement;

            if (root.TryGetProperty("error", out var error))
            {
                Console.WriteLine($"Odoo returned error: {error}");
                return result;
            }

            if (!root.TryGetProperty("result", out var records) || records.ValueKind != JsonValueKind.Array)
                return result;

            foreach (var record in records.EnumerateArray())
            {
                if (record.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.Number)
                    result[idEl.GetInt32()] = GetArrayElementName(record, "partner_id");
            }
        }
        catch
        {
            // Best-effort — xem lý do ở comment trên hàm.
        }

        return result;
    }

    // Lấy phần tử [0] (id) của 1 field kiểu many2one Odoo trả về dạng [id, "name"].
    // Trả về null nếu field là false (không có giá trị) hoặc không đúng dạng mảng.
    private static int? GetArrayElementId(JsonElement record, string propertyName)
    {
        if (record.TryGetProperty(propertyName, out var field) &&
            field.ValueKind == JsonValueKind.Array &&
            field.GetArrayLength() >= 1 &&
            field[0].ValueKind == JsonValueKind.Number)
        {
            return field[0].GetInt32();
        }
        return null;
    }

    // Lấy phần tử [1] (tên hiển thị) của 1 field kiểu many2one Odoo trả về dạng [id, "name"].
    // Trả về null nếu field là false (không có giá trị) hoặc không đúng dạng mảng.
    private static string? GetArrayElementName(JsonElement record, string propertyName)
    {
        if (record.TryGetProperty(propertyName, out var field) &&
            field.ValueKind == JsonValueKind.Array &&
            field.GetArrayLength() >= 2)
        {
            var second = field[1];
            return second.ValueKind == JsonValueKind.String ? second.GetString() : second.ToString();
        }
        return null;
    }

    // Gọi Odoo web_search_read trên mrp.production theo productionCode,
    // trả về record đầu tiên (JsonElement, đã Clone khỏi JsonDocument gốc) hoặc null nếu không tìm thấy.
    private async Task<JsonElement?> SearchProductionRecordAsync(string productionCode, string cookie)
    {
        // JsonSerializer.Serialize bọc chuỗi vào dấu ngoặc kép + escape ký tự đặc biệt,
        // tránh việc productionCode phá vỡ cấu trúc JSON khi nối chuỗi.
        string safeCode = JsonSerializer.Serialize(productionCode);

        string finalJson = $@"
    {{
        ""id"": 555555555,
        ""jsonrpc"": ""2.0"",
        ""method"": ""call"",
        ""params"": {{
            ""model"": ""mrp.production"",
            ""method"": ""web_search_read"",
            ""args"": [],
            ""kwargs"": {{
                ""limit"": 80,
                ""offset"": 0,
                ""order"": """",
                ""context"": {{
                    ""lang"": ""vi_VN"",
                    ""tz"": ""Asia/Ho_Chi_Minh"",
                    ""uid"": 2,
                    ""allowed_company_ids"": [1],
                    ""bin_size"": true,
                    ""default_company_id"": 1
                }},
                ""count_limit"": 10001,
                ""domain"": [
                    ""&"",
                    [""picking_type_id.active"", ""="", true],
                    ""|"",
                    [""name"", ""ilike"", {safeCode}],
                    [""origin"", ""ilike"", {safeCode}]
                ],
                ""fields"": [
                    ""name"", ""product_id"", ""origin"", ""product_qty"",
                    ""product_uom_id"", ""state"", ""x_drop_rework_type"",
                    ""x_informationpallet"", ""x_inboundreferences"", ""x_warehousereference"", ""x_deliveryaddress""
                ]
            }}
        }}
    }}";

        var jsonContent = new StringContent(finalJson, Encoding.UTF8, "application/json");

        using var request = new HttpRequestMessage(HttpMethod.Post, OdooApiUrl) { Content = jsonContent };
        request.Headers.Add("Cookie", cookie);

        var response = await _httpClient.SendAsync(request);
        response.EnsureSuccessStatusCode();

        string responseBody = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(responseBody);
        var root = doc.RootElement;

        if (root.TryGetProperty("error", out var error))
        {
            Console.WriteLine($"Odoo returned error: {error}");
            return null;
        }

        if (!root.TryGetProperty("result", out var result) ||
            !result.TryGetProperty("records", out var records) ||
            records.ValueKind != JsonValueKind.Array ||
            records.GetArrayLength() == 0)
        {
            return null;
        }

        // Ưu tiên record có name khớp chính xác với productionCode
        // (vì domain dùng ilike trên cả name và origin nên có thể trả về nhiều record).
        // .Clone() bắt buộc vì JsonDocument (doc) sẽ bị dispose khi hàm này return.
        foreach (var rec in records.EnumerateArray())
        {
            if (rec.TryGetProperty("name", out var nameEl) &&
                nameEl.ValueKind == JsonValueKind.String &&
                string.Equals(nameEl.GetString(), productionCode, StringComparison.OrdinalIgnoreCase))
            {
                return rec.Clone();
            }
        }

        return records[0].Clone();
    }

    // Lấy chuỗi mô tả sản phẩm từ product_id[1] của record.
    // Ví dụ: "[WSS03-00307] Back Panel- Semi-finished product - Sakura Green"
    private static string? GetProductDescription(JsonElement record)
    {
        if (record.TryGetProperty("product_id", out var productId) &&
            productId.ValueKind == JsonValueKind.Array &&
            productId.GetArrayLength() >= 2)
        {
            var second = productId[1];
            return second.ValueKind == JsonValueKind.String ? second.GetString() : second.ToString();
        }
        return null;
    }

    // "state" trên mrp.production = "cancel" nghĩa là Work Order đã bị hủy trên Odoo.
    // Dùng để chặn sớm ở SearchAsync/GetProductNameByWorkOrderAsync — không cho lấy dữ liệu
    // (màu/số lượng/tên sản phẩm) từ 1 WO đã hủy, dù record vẫn còn tồn tại trên Odoo.
    private static bool IsCancelled(JsonElement record) =>
        record.TryGetProperty("state", out var stateEl) &&
        stateEl.ValueKind == JsonValueKind.String &&
        string.Equals(stateEl.GetString(), "cancel", StringComparison.OrdinalIgnoreCase);

    // Lấy id số của sản phẩm từ product_id[0] của record — ví dụ product_id: [1356, "..."] -> 1356.
    // Dùng ở trạm Laser để gửi kèm khi gọi API Nhập kết quả sản xuất (sẽ bổ sung sau).
    private static int? ExtractProductId(JsonElement record)
    {
        if (record.TryGetProperty("product_id", out var productId) &&
            productId.ValueKind == JsonValueKind.Array &&
            productId.GetArrayLength() >= 1 &&
            productId[0].ValueKind == JsonValueKind.Number)
        {
            return productId[0].GetInt32();
        }
        return null;
    }

    // Trích mã sản phẩm trong ngoặc vuông: "[WSS03-00307] ..." -> "WSS03-00307"
    private static string? ExtractCodeFromDescription(string? productDescription)
    {
        if (string.IsNullOrEmpty(productDescription)) return null;

        var match = Regex.Match(productDescription, @"^\[([^\]]+)\]");
        return match.Success ? match.Groups[1].Value : null;
    }

    // Quét toàn bộ tên sản phẩm, nếu tìm thấy từ nào nằm trong danh sách màu (validColors — lấy từ
    // SM_Sakura_ProductVariant, xem SerialConfigService.GetActiveColorNamesAsync) thì trả về màu
    // đó (không phân biệt hoa thường).
    //
    // Dùng \b (word boundary) để tránh khớp nhầm khi màu là một phần của từ khác,
    // ví dụ "Greenland" sẽ KHÔNG bị nhận nhầm là "Green".
    private static string? ExtractColorFromDescription(string? productDescription, IReadOnlyList<string> validColors)
    {
        if (string.IsNullOrEmpty(productDescription)) return null;

        foreach (var color in validColors)
        {
            if (Regex.IsMatch(productDescription, $@"\b{Regex.Escape(color)}\b", RegexOptions.IgnoreCase))
                return color; // Trả về đúng chuẩn trong danh sách: "Green", "Blue", "Pink"
        }

        return null; // Không tìm thấy màu nào -> caller sẽ truy ngược lên WO cha
    }
}
