using Toast.Web.Data;
using System.Globalization;
using Toast.Web.Features.LabelTemplate;

namespace Toast.Web.Features.LabelPrint;

/// <summary>Từ điển biến tự điền khi in (file Configs/label-variables.json). Chuyển từ Twist label-variables.json.</summary>
public class LabelVariablesOptions
{
    public const string Section = "LabelVariables";
    public List<LabelVariableDefinition> Variables { get; set; } = [];
}

public class LabelVariableDefinition
{
    // Tên biến trong ZPL (quy ước viết hoa), lúc in không phân biệt hoa thường: {PO} = {po}
    public string Key { get; set; } = "";
    // Nhãn hiển thị trên ô nhập
    public string Label { get; set; } = "";
    // Dự án = Công đoạn của mẫu tem (LabelTemplateOptions:Operations); trống = dùng chung.
    // Mẫu tem của dự án X dùng biến của X nếu có, không thì biến dùng chung.
    public string? Project { get; set; }
    // wo | product | package | system | manual (danh sách trường: LabelVariableResolver.Sources)
    public string Source { get; set; } = "manual";
    // Trường trong nguồn
    public string? Field { get; set; }
    // Định dạng ngày giờ cho system/now, VD: dd/MM/yyyy
    public string? Format { get; set; }
    // Được để trống: không chặn quét / in, biến in ra chuỗi rỗng
    public bool Optional { get; set; }
    // Khoá: màn Biến tem không cho sửa / xoá đến khi mở khoá
    public bool Locked { get; set; }
}

// Nguồn tự điền + các trường hỗ trợ (màn Biến tem cho chọn). System = hệ thống dữ liệu (Viindoo / Toast / ...), sau này thêm ERP.
public sealed record VariableSource(string Key, string System, string Label, IReadOnlyList<VariableField> Fields);
public sealed record VariableField(string Key, string Label, string Note);

// Ngữ cảnh lúc in: WO (dạng ViindooRpc.GetWorkOrderAsync), sản phẩm, kiện, người in. Thiếu phần nào thì biến của nguồn đó để trống.
// Now: thời điểm cho biến ngày giờ (null = lúc in); in lại tem box dùng giờ đóng box để tem giống bản đầu.
public sealed record LabelContext(
    Dictionary<string, string>? Wo = null,
    Product.Product? Product = null,
    Package.Package? Package = null,
    string? UserName = null,
    DateTime? Now = null);

// Giá trị từng biến {KEY} khi in, theo thứ tự ưu tiên (mỗi sản phẩm 1 mẫu tem, tìm theo mã sản phẩm):
// 1. giá trị lưu sẵn trong mẫu  2. nguồn tự động khai báo ở LabelVariables: wo / product / package / system  3. còn lại nhập tay.
// Chuyển từ Twist LabelVariableService (bỏ nguồn sku / po_eu).
public static class LabelVariableResolver
{
    public const string SourceTemplate = "template";
    public const string SourceManual = "manual";
    static readonly string[] AutoSources = ["wo", "product", "package", "system"];

    public static readonly IReadOnlyList<VariableSource> Sources =
    [
        new("wo", "Viindoo", "Lệnh SX + đơn bán",
        [
            new("name", "Tên lệnh SX", "mrp.production.name (lệnh đang làm, VD NM/MO/06384-002)"),
            new("procurement_group_name", "Nhóm lệnh", "Tên nhóm lệnh (procurement_group_id), lệnh gốc không đuôi -00x"),
            new("product_code", "Mã sản phẩm", "product.default_code, tách từ \"[mã] tên\" của product_id"),
            new("product_name", "Tên sản phẩm", "Tên trong product_id của lệnh"),
            new("product_qty", "Số lượng lệnh", "mrp.production.product_qty"),
            new("origin", "Chứng từ gốc", "mrp.production.origin (đơn bán / lệnh cha)"),
            new("customer_part_number", "Mã khách hàng", "product.x_custcode (Mã Khách Hàng)"),
            new("qty_per_code", "Số lượng theo mã", "product.x_quantity_per_code"),
            new("sale_order", "Đơn bán", "sale.order.name (lần theo origin)"),
            new("po", "PO", "sale.order.x_ERP_PO, đúng dòng của WO"),
            new("lot_id", "Lot ID", "sale.order.x_LotID, đúng dòng của WO")
        ]),
        new("product", "Toast", "Sản phẩm",
        [
            new("default_code", "Mã sản phẩm", "Toast_Product.DefaultCode"),
            new("name", "Tên sản phẩm", "Toast_Product.Name"),
            new("barcode", "Barcode pcs", "Toast_Product.Barcode"),
            new("pcs_per_box", "Pcs / box", "Toast_Product.PcsPerBox"),
            new("outer_type", "Loại kiện ngoài", "Toast_Product.OuterType (Carton / Plate)"),
            new("box_per_outer", "Box / kiện ngoài", "Toast_Product.BoxPerOuter")
        ]),
        new("package", "Toast", "Box đang in",
        [
            new("no", "Số thứ tự box", "Toast_Package.PackageNo"),
            new("qty", "Số pcs trong box", "Toast_Package.Qty")
        ]),
        new("system", "Hệ thống", "Hệ thống",
        [
            new("now", "Ngày giờ in", "Giờ in (in lại box = giờ đóng box), theo Định dạng"),
            new("user", "Người in", "Tài khoản admin đang in")
        ]),
        new(SourceManual, "Nhập tay", "Nhập tay", [])
    ];

    public class VariableValue
    {
        public string Key { get; set; } = "";
        public string Label { get; set; } = "";
        // template | wo | product | package | system | manual
        public string Source { get; set; } = SourceManual;
        public string Value { get; set; } = "";
        public bool Optional { get; set; }
    }

    public static List<VariableValue> Resolve(LabelTemplate.LabelTemplate template, LabelVariablesOptions config, LabelContext context)
    {
        var result = new List<VariableValue>();
        foreach (string key in ZplVariables.ExtractKeys(template.ZplData))
        {
            var def = Definition(config, key, template.Operation);
            string saved = Saved(template.Variables, key);
            var item = new VariableValue
            {
                Key = key,
                Label = def?.Label is { Length: > 0 } label ? label : key,
                Source = def?.Source ?? SourceManual,
                Optional = def?.Optional ?? false
            };

            if (saved.Length > 0) { item.Source = SourceTemplate; item.Value = saved; }
            else if (def != null) item.Value = AutoValue(def, context);
            result.Add(item);
        }
        return result;
    }

    // Giá trị để điền ZPL (Key -> Value)
    public static Dictionary<string, string> Values(LabelTemplate.LabelTemplate template, LabelVariablesOptions config, LabelContext context) =>
        Resolve(template, config, context).ToDictionary(v => v.Key, v => v.Value, StringComparer.OrdinalIgnoreCase);

    // Biến không có nguồn nào (không có giá trị trong mẫu, cũng không tự điền được) -> phải nhập tay.
    // Dùng để chặn in tự động trước khi quét.
    public static List<string> MissingKeys(LabelTemplate.LabelTemplate template, LabelVariablesOptions config) =>
        ZplVariables.ExtractKeys(template.ZplData)
            .Where(key => Saved(template.Variables, key).Length == 0
                && !(Definition(config, key, template.Operation) is { } def && (def.Optional || AutoSources.Contains(def.Source))))
            .ToList();

    // Tên các biến được để trống (theo dự án của mẫu tem)
    public static HashSet<string> OptionalKeys(LabelVariablesOptions config, string? project) =>
        config.Variables.Select(v => v.Key).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(key => Definition(config, key, project)?.Optional == true)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    // Định nghĩa của biến cho dự án: biến riêng của dự án, không có thì biến dùng chung
    public static LabelVariableDefinition? Definition(LabelVariablesOptions config, string key, string? project) =>
        config.Variables.FirstOrDefault(v => SameKey(v.Key, key) && !IsShared(v) && SameKey(v.Project, project))
        ?? config.Variables.FirstOrDefault(v => SameKey(v.Key, key) && IsShared(v));

    public static bool IsShared(LabelVariableDefinition v) => string.IsNullOrWhiteSpace(v.Project);

    static bool SameKey(string? a, string? b) => string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

    static string Saved(List<LabelVariable>? list, string key) =>
        list?.FirstOrDefault(v => string.Equals(v.Key, key, StringComparison.OrdinalIgnoreCase))?.Value?.Trim() ?? "";

    static string AutoValue(LabelVariableDefinition def, LabelContext c)
    {
        var p = c.Product;
        return def.Source switch
        {
            "wo" => c.Wo != null && def.Field != null ? c.Wo.GetValueOrDefault(def.Field) ?? "" : "",
            "product" when p != null => def.Field switch
            {
                "default_code" => p.DefaultCode,
                "name" => p.Name,
                "barcode" => p.Barcode,
                "pcs_per_box" => p.PcsPerBox.ToString(CultureInfo.InvariantCulture),
                "outer_type" => p.OuterType ?? "",
                "box_per_outer" => p.BoxPerOuter?.ToString(CultureInfo.InvariantCulture) ?? "",
                _ => ""
            },
            "package" when c.Package != null => def.Field switch
            {
                "no" => c.Package.PackageNo.ToString(CultureInfo.InvariantCulture),
                "qty" => c.Package.Qty.ToString(CultureInfo.InvariantCulture),
                _ => ""
            },
            "system" => def.Field == "user"
                ? c.UserName ?? ""
                : (c.Now ?? ToastClock.Now).ToString(string.IsNullOrEmpty(def.Format) ? "dd/MM/yyyy" : def.Format, CultureInfo.InvariantCulture),
            _ => ""
        };
    }

    // Điền giá trị vào ZPL khi in. Trả về lỗi (null = hợp lệ): còn biến bắt buộc trống hoặc giá trị chứa ^ / ~.
    // Biến trong optionalKeys được để trống (in ra chuỗi rỗng).
    public static string? Fill(string zpl, Dictionary<string, string>? values, out string filledZpl, ISet<string>? optionalKeys = null)
    {
        filledZpl = zpl;
        var input = (values ?? []).Select(kv => new LabelVariable { Key = kv.Key, Value = kv.Value ?? "" });
        string? error = ZplVariables.Normalize(zpl, input, out var normalized);
        if (error != null) return error;

        var missing = normalized.Where(v => v.Value.Length == 0 && optionalKeys?.Contains(v.Key) != true)
            .Select(v => "{" + v.Key + "}").ToList();
        if (missing.Count > 0) return "Còn biến chưa nhập: " + string.Join(", ", missing) + ".";

        filledZpl = ZplVariables.Apply(zpl, normalized, blankEmpty: true);
        return null;
    }
}
