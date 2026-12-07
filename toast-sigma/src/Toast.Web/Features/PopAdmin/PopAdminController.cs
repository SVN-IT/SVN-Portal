using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Toast.Web.Data;
using Toast.Web.Features.LabelPrint;
using Toast.Web.Features.Pop;
using Toast.Web.Features.Printer;
using Toast.Web.Features.WalterInbox;

namespace Toast.Web.Features.PopAdmin;

public class PopAdminResultRequest
{
    public List<int> Ids { get; set; } = [];
    public bool Ok { get; set; }
    public string? Error { get; set; }
}

/// <summary>
/// Màn POP /admin/pop (07/12/2026, người dùng chốt: giống /admin/walter-inbox, chỉ xem + In lại, không sửa / xoá, không CSV, không phân quyền).
/// Dữ liệu = Toast_LabelPrintLog Project POP: mỗi lần In tem ở /pop 1 dòng gốc (ReprintOfId null); In lại ở admin = dòng mới có ReprintOfId, người in "Admin <tài khoản>".
/// Danh sách theo PO + mã SP (thay pallet): số tem đã in thật (Printed + Cancelled = số in thật lúc huỷ; Pending / Error không tính), pcs = tem × CP QTY,
/// mã tuần, lần in đầu / cuối; tem in lại đếm riêng, không cộng sản lượng. Truy xuất: lần in có PO / mã tuần / mã SP / WO / mã NV chứa chuỗi (≤ 5000).
/// </summary>
[Authorize]
[Route("admin/pop")]
public sealed class PopAdminController(ToastDbContext db, IOptionsMonitor<PopOptions> options, PopService service, PrinterLookup printers) : Controller
{
    const int MaxSearch = 5000, MaxRows = 50_000;
    static readonly string[] Counted = [LabelPrintStatus.Printed, LabelPrintStatus.Cancelled];

    string Project => options.CurrentValue.Operation;

    [HttpGet("")]
    public async Task<IActionResult> Index() => View(await printers.ListAsync());

    // PO + mã SP: số lần in, số tem đã in thật, pcs, mã tuần, WO, lần in đầu / cuối, tem in lại (đã in), lần in lỗi / chờ
    [HttpGet("api")]
    public async Task<IActionResult> List()
    {
        string project = Project;
        var rows = await db.LabelPrintLogs.AsNoTracking().Where(l => l.Project == project)
            .OrderByDescending(l => l.Id).Take(MaxRows)
            .Select(l => new { l.Id, l.Po, l.DefaultCode, l.DateCode, l.WoName, l.Qty, l.Copies, l.Status, l.PrintedAt, l.ReprintOfId })
            .ToListAsync();
        var originals = rows.Where(r => r.ReprintOfId == null).ToList();
        var groupOf = originals.ToDictionary(r => r.Id, r => (r.Po ?? "", r.DefaultCode));
        var reprints = rows.Where(r => r.ReprintOfId != null && r.Status == LabelPrintStatus.Printed && groupOf.ContainsKey(r.ReprintOfId.Value))
            .GroupBy(r => groupOf[r.ReprintOfId!.Value]).ToDictionary(g => g.Key, g => g.Sum(r => r.Copies));
        var data = originals.GroupBy(r => (r.Po ?? "", r.DefaultCode)).Select(g =>
        {
            var counted = g.Where(r => Counted.Contains(r.Status)).ToList();
            return new
            {
                po = g.Key.Item1, defaultCode = g.Key.Item2,
                prints = g.Count(),
                labels = counted.Sum(r => r.Copies),
                pcs = counted.Sum(r => r.Copies * (r.Qty ?? 0)),
                reprintLabels = reprints.GetValueOrDefault(g.Key),
                failed = g.Count(r => !Counted.Contains(r.Status)),
                weeks = g.Where(r => !string.IsNullOrEmpty(r.DateCode)).Select(r => r.DateCode!).Distinct().OrderBy(w => w.Length == 4 ? w[2..] + w[..2] : w).ToList(),
                wos = g.Where(r => !string.IsNullOrEmpty(r.WoName)).Select(r => r.WoName!).Distinct().OrderBy(w => w).ToList(),
                firstPrintedAt = g.Min(r => r.PrintedAt),
                lastPrintedAt = g.Max(r => r.PrintedAt)
            };
        }).OrderByDescending(x => x.lastPrintedAt).ToList();
        return Json(new { success = true, data, limited = rows.Count >= MaxRows });
    }

    // Chi tiết 1 PO + mã SP: mọi lần in gốc (kể cả lỗi / huỷ) + số tem in lại của từng lần
    [HttpGet("api/po")]
    public async Task<IActionResult> Detail(string? po, string? code)
    {
        string project = Project;
        po = string.IsNullOrEmpty(po) ? null : po;
        var rows = await db.LabelPrintLogs.AsNoTracking()
            .Where(l => l.Project == project && l.ReprintOfId == null && l.DefaultCode == code && (po == null ? l.Po == null || l.Po == "" : l.Po == po))
            .OrderBy(l => l.Id).ToListAsync();
        if (rows.Count == 0) return Json(new { success = false, error = "Không tìm thấy lần in nào của PO này." });
        return Json(new { success = true, po = po ?? "", defaultCode = code, rows = await ShapeAsync(rows) });
    }

    // Truy xuất: lần in gốc có PO / mã tuần / mã SP / WO / mã NV chứa chuỗi
    [HttpGet("api/search")]
    public async Task<IActionResult> Search(string? q)
    {
        q = (q ?? "").Trim();
        if (q.Length < 2) return Json(new { success = false, error = "Nhập ít nhất 2 ký tự." });
        string project = Project;
        var rows = await db.LabelPrintLogs.AsNoTracking()
            .Where(l => l.Project == project && l.ReprintOfId == null
                && ((l.Po != null && l.Po.Contains(q)) || (l.DateCode != null && l.DateCode.Contains(q)) || l.DefaultCode.Contains(q)
                    || (l.WoName != null && l.WoName.Contains(q)) || l.EmployeeCode.Contains(q)))
            .OrderByDescending(l => l.Id).Take(MaxSearch + 1).ToListAsync();
        bool limited = rows.Count > MaxSearch;
        return Json(new { success = true, limited, rows = await ShapeAsync(rows.Take(MaxSearch).ToList()) });
    }

    // Dòng gốc + tem đã in thật + tem in lại (đã in)
    async Task<List<object>> ShapeAsync(List<LabelPrintLog> rows)
    {
        var ids = rows.Select(r => r.Id).ToList();
        var reprints = (await db.LabelPrintLogs.AsNoTracking()
                .Where(l => l.ReprintOfId != null && ids.Contains(l.ReprintOfId.Value) && l.Status == LabelPrintStatus.Printed)
                .OrderBy(l => l.Id).Select(l => new { Of = l.ReprintOfId!.Value, l.Copies }).ToListAsync())
            .GroupBy(x => x.Of).ToDictionary(g => g.Key, g => g.Select(x => x.Copies).ToList());
        return rows.Select(r =>
        {
            int first = PopService.PrintedCopies(r);
            var more = reprints.GetValueOrDefault(r.Id) ?? [];
            return (object)new
            {
                r.Id, r.Po, r.DefaultCode, r.DateCode, r.WoName, r.Qty, sentCopies = r.Copies, r.EmployeeCode, r.EmployeeName, r.PrintedAt, r.Status, r.PrintError, r.PrintTarget,
                copies = new { total = first + more.Sum(), first, reprints = more.Count, reprintCopies = more }
            };
        }).ToList();
    }

    // ===== In lại =====

    [HttpGet("api/log/{id:int}/reprint")]
    public async Task<IActionResult> ReprintInfo(int id) => Json(await service.ReprintInfoAsync(id));

    [HttpPost("api/log/{id:int}/reprint"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Reprint(int id, [FromBody] PopReprintRequest req)
    {
        var r = await service.ReprintAsync(id, req, admin: User.Identity?.Name ?? "");
        return Json(new { success = r.Success, error = r.Error, logIds = r.LogId is int logId ? new[] { logId } : [], printed = r.Printed });
    }

    // HTTP trực tiếp / qua Node: trình duyệt báo kết quả lần in lại (chỉ nhận dòng in lại đang chờ, không đụng lần in gốc)
    [HttpPost("api/log/result"), ValidateAntiForgeryToken]
    public async Task<IActionResult> PrintResult([FromBody] PopAdminResultRequest req)
    {
        string project = Project;
        var ids = await db.LabelPrintLogs.AsNoTracking()
            .Where(l => req.Ids.Contains(l.Id) && l.Project == project && l.ReprintOfId != null && l.Status == LabelPrintStatus.Pending)
            .Select(l => l.Id).ToListAsync();
        bool ok = ids.Count > 0;
        foreach (int id in ids) ok &= await service.ReportResultAsync(id, req.Ok, req.Error);
        return Json(new { success = ok });
    }

    [HttpPost("api/test-connection"), ValidateAntiForgeryToken]
    public async Task<IActionResult> TestConnection([FromBody] PrintTarget req)
    {
        var (printer, error) = await printers.ResolveAsync(req);
        if (printer == null || printer.Ip == null) return Json(new { success = false, error = error ?? "Chỉ kiểm tra được máy in TCP." });
        var result = await TcpPrintService.TestAsync(printer.Ip, printer.Port);
        return Json(new { success = result.Ok, error = result.Error, elapsedMs = result.ElapsedMs });
    }
}
