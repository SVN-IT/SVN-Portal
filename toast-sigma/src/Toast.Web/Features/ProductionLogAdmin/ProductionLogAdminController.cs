using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Toast.Web.Data;
using Toast.Web.Features.Package;

namespace Toast.Web.Features.ProductionLogAdmin;

// Dữ liệu form Sửa dòng log: product_qty + date_finished (yyyy-MM-dd HH:mm:ss, giờ VN như trong bảng)
public class ProductionLogRequest
{
    public decimal? Qty { get; set; }
    public string? DateFinished { get; set; }
}

// Màn Log sản lượng /admin/production-log (04/12/2026, người dùng chốt): xem / sửa product_qty + date_finished / xoá dòng bảng dùng chung
// svn_pentaho.dbo.SVN_ProductionInputLogs (Toast, Twist, màn Nhập kết quả sản xuất SVN-Portal...). Mọi dòng sửa / xoá được, không thêm.
// Dòng của box Toast: sửa số thì box đổi lần sau (lô quét, sửa box) Toast tính lại dòng đang ghi; xoá thì bỏ id khỏi box.
// Mỗi lần sửa / xoá ghi log server (ai, dòng nào, cũ → mới).
[Authorize]
[Route("admin/production-log")]
public sealed class ProductionLogAdminController(ToastDbContext db, ILogger<ProductionLogAdminController> logger) : Controller
{
    const int MaxRows = 2000;
    const string DateFormat = "yyyy-MM-dd";
    static readonly string[] DateTimeFormats = ["yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm"];

    [HttpGet("")]
    public IActionResult Index() => View();

    // Dòng có date_finished trong [from, to] (ngày, mặc định hôm nay), mới nhất trước, tối đa 2000. Lọc / tìm thêm ở trình duyệt.
    [HttpGet("api")]
    public async Task<IActionResult> GetAll(string? from, string? to)
    {
        DateTime today = ToastClock.Now.Date;
        DateTime start = ParseDate(from) ?? today;
        DateTime end = (ParseDate(to) ?? start).AddDays(1);
        if (end <= start) return Json(new { success = false, error = "Ngày kết thúc phải từ ngày bắt đầu trở đi." });

        var logs = await db.ProductionInputLogs.AsNoTracking()
            .Where(l => l.DateFinished >= start && l.DateFinished < end)
            .OrderByDescending(l => l.Id).Take(MaxRows).ToListAsync();

        var productIds = logs.Where(l => l.ProductId != null).Select(l => l.ProductId!.Value).Distinct().ToList();
        var codes = await db.Products.AsNoTracking().Where(p => productIds.Contains(p.ProductId))
            .Select(p => new { p.ProductId, p.DefaultCode }).ToListAsync();
        var codeOf = codes.GroupBy(c => c.ProductId).ToDictionary(g => g.Key, g => g.First().DefaultCode);
        var boxes = await BoxesAsync(logs.Select(l => l.Id).ToHashSet(), productIds);

        var data = logs.Select(l => new
        {
            l.Id, l.ProductId, defaultCode = l.ProductId is int pid && codeOf.TryGetValue(pid, out var c) ? c : null,
            l.WoCode, l.MasterWoCode, l.ProductQty, l.DateFinished, l.Status, l.State, l.SerialCode, l.ProductType, l.TotalQty,
            box = boxes.TryGetValue(l.Id, out var b) ? b : null
        });
        return Json(new { success = true, data, limited = logs.Count == MaxRows, from = start.ToString(DateFormat), to = end.AddDays(-1).ToString(DateFormat) });
    }

    [HttpPost("api/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(int id, [FromBody] ProductionLogRequest req)
    {
        var log = await db.ProductionInputLogs.FirstOrDefaultAsync(l => l.Id == id);
        if (log == null) return Json(new { success = false, error = "Không tìm thấy dòng, có thể đã bị xoá." });
        if (req.Qty is not decimal qty || qty < 0) return Json(new { success = false, error = "Số lượng phải là số ≥ 0.", field = "qty" });
        if (decimal.Round(qty, 4) != qty) return Json(new { success = false, error = "Số lượng tối đa 4 chữ số thập phân.", field = "qty" });
        if (!DateTime.TryParseExact((req.DateFinished ?? "").Trim(), DateTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var finished))
            return Json(new { success = false, error = "Giờ hoàn thành không đúng dạng.", field = "date" });

        decimal? oldQty = log.ProductQty;
        DateTime? oldDate = log.DateFinished;
        if (oldQty == qty && oldDate == finished) return Json(new { success = true, message = "Không có gì thay đổi" });
        log.ProductQty = qty;
        log.DateFinished = finished;
        await db.SaveChangesAsync();
        logger.LogInformation("Admin {User} sửa SVN_ProductionInputLogs #{Id}: product_qty {OldQty} -> {NewQty}, date_finished {OldDate} -> {NewDate}",
            User.Identity?.Name, id, oldQty, qty, oldDate, finished);
        return Json(new { success = true, message = "Đã lưu dòng #" + id });
    }

    [HttpPost("api/{id:int}/delete"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var log = await db.ProductionInputLogs.FirstOrDefaultAsync(l => l.Id == id);
        if (log == null) return Json(new { success = false, error = "Không tìm thấy dòng, có thể đã bị xoá." });
        // Box Toast đang giữ id dòng này: bỏ id khỏi box (dòng đang ghi / đã chốt)
        foreach (var p in await db.Packages.Where(p => p.InputLogId == id || (p.InputLogPrevIds != null && p.InputLogPrevIds.Contains(id.ToString()))).ToListAsync())
        {
            if (p.InputLogId == id) { p.InputLogId = null; p.InputLogConfirmId = null; }
            var prev = PackageLogIds(p.InputLogPrevIds);
            if (prev.Remove(id)) p.InputLogPrevIds = prev.Count > 0 ? string.Join(",", prev) : null;
        }
        db.ProductionInputLogs.Remove(log);
        await db.SaveChangesAsync();
        logger.LogInformation("Admin {User} xoá SVN_ProductionInputLogs #{Id}: product_id {ProductId}, wo_code {Wo}, product_qty {Qty}, date_finished {Date}, status {Status}",
            User.Identity?.Name, id, log.ProductId, log.WoCode, log.ProductQty, log.DateFinished, log.Status);
        return Json(new { success = true, message = "Đã xoá dòng #" + id });
    }

    // Box Toast giữ từng dòng log: id dòng → {id, no, wo, status, current (dòng đang ghi hay đã chốt)}
    async Task<Dictionary<int, object>> BoxesAsync(HashSet<int> logIds, List<int> productIds)
    {
        var result = new Dictionary<int, object>();
        if (logIds.Count == 0) return result;
        var packages = await db.Packages.AsNoTracking()
            .Where(p => (p.InputLogId != null && logIds.Contains(p.InputLogId.Value)) || (p.InputLogPrevIds != null && productIds.Contains(p.ProductId)))
            .Select(p => new { p.Id, p.PackageNo, p.WoName, p.Status, p.InputLogId, p.InputLogPrevIds }).ToListAsync();
        foreach (var p in packages)
        {
            if (p.InputLogId is int cur && logIds.Contains(cur)) result[cur] = new { p.Id, no = p.PackageNo, wo = p.WoName, p.Status, current = true };
            foreach (int prev in PackageLogIds(p.InputLogPrevIds).Where(logIds.Contains))
                result[prev] = new { p.Id, no = p.PackageNo, wo = p.WoName, p.Status, current = false };
        }
        return result;
    }

    static List<int> PackageLogIds(string? text) =>
        (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(v => int.TryParse(v, out int n) ? n : 0).Where(n => n > 0).ToList();

    static DateTime? ParseDate(string? s) =>
        DateTime.TryParseExact((s ?? "").Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
}
