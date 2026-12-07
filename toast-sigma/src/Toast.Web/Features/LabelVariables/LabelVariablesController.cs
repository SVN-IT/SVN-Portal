using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Toast.Web.Data;
using Toast.Web.Features.LabelPrint;
using Toast.Web.Features.LabelTemplate;
using Toast.Web.Features.Package;
using Toast.Web.Features.Station;

namespace Toast.Web.Features.LabelVariables;

// Màn Biến tem (/admin/label-variable): khai báo biến {KEY} của mẫu tem lấy giá trị từ đâu, ghi thẳng Configs/label-variables.json
[Authorize]
[Route("admin/label-variable")]
public sealed class LabelVariablesController(
    LabelVariableService variables,
    ToastDbContext db,
    WorkOrderReader workOrders,
    PackageService packages,
    ILogger<LabelVariablesController> logger) : Controller
{
    public sealed record SaveRequest(VariableRef? Original, LabelVariableDefinition Variable);
    public sealed record LockRequest(string? Project, string Key, bool Locked);

    [HttpGet("")]
    public IActionResult Index() => View();

    [HttpGet("api")]
    public IActionResult List() => Json(new
    {
        success = true,
        data = variables.Read(),
        projects = variables.Projects(),
        sources = LabelVariableResolver.Sources,
        file = variables.FilePath
    });

    [HttpPost("api/save"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Save([FromBody] SaveRequest req)
    {
        string? error = await Run(() => variables.SaveAsync(req.Original, req.Variable));
        if (error != null) return Json(new { success = false, error });
        string key = (req.Variable.Key ?? "").Trim().ToUpperInvariant();
        logger.LogInformation("Biến tem: {User} {Action} {{{Key}}} ({Project})", User.Identity?.Name,
            req.Original == null ? "thêm" : "sửa " + req.Original.Key + " →", key, Project(req.Variable.Project));
        return Json(new { success = true, message = (req.Original == null ? "Đã thêm biến {" : "Đã lưu biến {") + key + "}." });
    }

    [HttpPost("api/delete"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete([FromBody] VariableRef req)
    {
        string? error = await Run(() => variables.DeleteAsync(req));
        if (error != null) return Json(new { success = false, error });
        logger.LogInformation("Biến tem: {User} xoá {{{Key}}} ({Project})", User.Identity?.Name, req.Key, Project(req.Project));
        return Json(new { success = true, message = "Đã xoá biến {" + req.Key + "}." });
    }

    [HttpPost("api/lock"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Lock([FromBody] LockRequest req)
    {
        string? error = await Run(() => variables.SetLockedAsync(new VariableRef(req.Project, req.Key), req.Locked));
        if (error != null) return Json(new { success = false, error });
        logger.LogInformation("Biến tem: {User} {Action} {{{Key}}} ({Project})", User.Identity?.Name, req.Locked ? "khoá" : "mở khoá", req.Key, Project(req.Project));
        return Json(new { success = true, message = (req.Locked ? "Đã khoá biến {" : "Đã mở khoá biến {") + req.Key + "}." });
    }

    // Xem trước định dạng ngày giờ (định dạng .NET, VD dd/MM/yyyy)
    [HttpGet("api/format")]
    public IActionResult Format(string? f)
    {
        try { return Json(new { success = true, value = ToastClock.Now.ToString(string.IsNullOrWhiteSpace(f) ? "dd/MM/yyyy" : f, CultureInfo.InvariantCulture) }); }
        catch (FormatException) { return Json(new { success = false, error = "Định dạng không hợp lệ." }); }
    }

    // Thử theo WO (chỉ đọc): WO -> sản phẩm -> mẫu tem của sản phẩm -> giá trị từng biến theo khai báo đang có trong file.
    // templateId: trống = tự chọn (Box, rồi mẫu đầu), 0 = không dùng mẫu (mọi biến đã khai báo, dự án = project).
    // Box giả: số 1, đủ pcs / box (biến package chỉ để xem thử).
    [HttpGet("api/test")]
    public async Task<IActionResult> Test(string? wo, int? templateId, string? project)
    {
        string name = StationApiController.NormalizeWo(wo);
        if (name.Length == 0) return Json(new { success = false, error = "Vui lòng nhập mã WO." });

        Dictionary<string, string>? info;
        string? error;
        try { (info, error) = await workOrders.ReadAsync(name, allowClosed: true); }
        catch (Exception ex) { return Json(new { success = false, error = "Không đọc được Viindoo: " + ex.Message }); }
        if (info == null) return Json(new { success = false, error });

        var warnings = (info.GetValueOrDefault(WorkOrderReader.WarningsKey) ?? "")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList();
        int.TryParse(info.GetValueOrDefault("product_id"), out int productId);
        var product = productId > 0 ? await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.ProductId == productId) : null;
        if (product == null)
            warnings.Add($"Sản phẩm {info.GetValueOrDefault("product_code")} (Viindoo ID {productId}) chưa có ở Quản trị → Sản phẩm: biến nguồn Sản phẩm / Box để trống.");

        string code = product?.DefaultCode ?? info.GetValueOrDefault("product_code") ?? "";
        var templates = code.Length == 0 ? []
            : (await db.LabelTemplates.AsNoTracking().Where(t => t.DefaultCode == code).ToListAsync())
                .OrderBy(t => t.Type == PackageService.BoxType ? 0 : 1).ThenBy(t => t.Type).ThenBy(t => t.Operation).ToList();
        var template = templateId == 0 ? null
            : templates.FirstOrDefault(t => t.Id == templateId)
              ?? (code.Length == 0 ? null : await packages.FindBoxTemplateAsync(code))
              ?? templates.FirstOrDefault();
        if (template == null && templateId != 0)
            warnings.Add($"Chưa có mẫu tem cho mã sản phẩm {code}: đang thử mọi biến đã khai báo.");

        // Đọc thẳng file để thấy ngay biến vừa lưu
        var config = new LabelVariablesOptions { Variables = variables.Read() };
        string? usedProject = template?.Operation ?? (string.IsNullOrWhiteSpace(project) ? null : project.Trim());
        var package = product == null ? null : new Package.Package { PackageNo = 1, Qty = product.PcsPerBox };
        var context = new LabelContext(info, product, package, User.Identity?.Name);

        var templateKeys = template == null ? [] : ZplVariables.ExtractKeys(template.ZplData).ToList();
        var declared = config.Variables.Select(v => v.Key.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(k => !templateKeys.Contains(k, StringComparer.OrdinalIgnoreCase)
                && LabelVariableResolver.Definition(config, k, usedProject) != null)
            .OrderBy(k => k, StringComparer.OrdinalIgnoreCase);
        var rows = templateKeys.Select(k => Row(k, true)).Concat(declared.Select(k => Row(k, template == null))).ToList();

        object Row(string key, bool used)
        {
            var def = LabelVariableResolver.Definition(config, key, usedProject);
            string saved = template?.Variables.FirstOrDefault(v => string.Equals(v.Key, key, StringComparison.OrdinalIgnoreCase))?.Value?.Trim() ?? "";
            string value = saved.Length > 0 ? saved : def == null ? "" : AutoValue(def, context);
            bool optional = def?.Optional ?? false;
            return new
            {
                key,
                label = def?.Label is { Length: > 0 } l ? l : key,
                // template = giá trị lưu trong mẫu, project / shared = khai báo, none = chưa khai báo
                scope = saved.Length > 0 ? LabelVariableResolver.SourceTemplate : def == null ? "none" : LabelVariableResolver.IsShared(def) ? "shared" : "project",
                defProject = def?.Project,
                source = def?.Source,
                field = def?.Field,
                format = def?.Format,
                value,
                optional,
                used,
                missing = used && value.Length == 0 && !optional
            };
        }

        return Json(new
        {
            success = true,
            wo = new
            {
                name = info.GetValueOrDefault("name"),
                requested = info.GetValueOrDefault("requested_name"),
                state = info.GetValueOrDefault("state"),
                productCode = info.GetValueOrDefault("product_code"),
                productName = info.GetValueOrDefault("product_name"),
                saleOrder = info.GetValueOrDefault("sale_order")
            },
            product = product == null ? null : new { product.DefaultCode, product.PcsPerBox },
            templates = templates.Select(t => new { t.Id, t.Type, t.Operation, t.Size }),
            template = template == null ? null : new
            {
                template.Id, template.Type, template.Operation, template.Size, template.ZplData,
                dpmm = ZplPreviewService.DpmmByDpi.GetValueOrDefault(template.Dpi, ZplPreviewService.DefaultDpmm)
            },
            project = usedProject,
            rows,
            warnings
        });
    }

    // Giá trị tự động của 1 khai báo (dùng chính LabelVariableResolver qua mẫu giả chỉ có biến đó)
    static string AutoValue(LabelVariableDefinition def, LabelContext context)
    {
        var probe = new LabelTemplate.LabelTemplate { ZplData = "{" + def.Key + "}", Operation = def.Project ?? "" };
        var config = new LabelVariablesOptions { Variables = [def] };
        return LabelVariableResolver.Resolve(probe, config, context).FirstOrDefault()?.Value ?? "";
    }

    [HttpPost("api/preview"), ValidateAntiForgeryToken]
    public IActionResult Preview([FromBody] ZplPreviewRequest req) => Json(ZplPreviewService.PreviewResponse(req));

    static string Project(string? p) => string.IsNullOrWhiteSpace(p) ? "dùng chung" : p;

    async Task<string?> Run(Func<Task<string?>> action)
    {
        try { return await action(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "Biến tem: không ghi được {File}", variables.FilePath);
            return $"Không ghi được file {variables.FilePath}: {ex.Message}";
        }
    }
}
