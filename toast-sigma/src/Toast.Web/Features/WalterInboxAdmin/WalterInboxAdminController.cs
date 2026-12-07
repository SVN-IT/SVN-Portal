using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Toast.Web.Data;
using Toast.Web.Features.LabelPrint;
using Toast.Web.Features.Printer;
using Toast.Web.Features.WalterInbox;

namespace Toast.Web.Features.WalterInboxAdmin;

/// <summary>
/// Màn Pallet · Walter Inbox (Flex) /admin/walter-inbox (04/12/2026, người dùng chốt ID duy nhất theo ngày): danh sách pallet (Toast_LabelPallet) + số thùng,
/// chi tiết pallet = các thùng (Toast_LabelPrintLog), truy xuất theo Lot / Carton ID / Pallet ID / PO trên mọi PO, xuất CSV (packing list). Chỉ đọc.
/// Thùng = dòng gốc (ReprintOfId null) Printed / Pending; dòng Error / Cancelled = ID đã bỏ (chưa in), chỉ để xem lịch sử.
/// In lại (04/12/2026, người dùng chốt): nút ở bảng Truy xuất + chi tiết pallet → modal (hình tem, số bản đã in, cảnh báo mẫu tem đã sửa sau lần in),
/// máy in = modal Cấu hình máy in dùng chung (cùng cấu hình trình duyệt với /walter-inbox), người in = tài khoản admin. Không cấp số, không chiếm chỗ pallet.
/// </summary>
[Authorize]
[Route("admin/walter-inbox")]
public sealed class WalterInboxAdminController(ToastDbContext db, IOptionsMonitor<WalterInboxOptions> options, WalterInboxService service, PrinterLookup printers) : Controller
{
    // Truy xuất: tối đa 5000 thùng (trình duyệt phân trang), hơn thì dùng CSV
    const int MaxSearch = 5000, MaxList = 2000;
    static readonly string[] Holding = LabelPrintStatus.Holding;

    string Project => options.CurrentValue.Operation;

    [HttpGet("")]
    public async Task<IActionResult> Index() => View(await printers.ListAsync());

    // Pallet mới nhất của dự án (tối đa 2000) + mọi pallet đang mở; lot / pcs / lần in gần nhất theo thùng đang có trên pallet
    [HttpGet("api")]
    public async Task<IActionResult> List()
    {
        string project = Project;
        var holding = Holding;
        var pallets = await db.LabelPallets.AsNoTracking().Where(p => p.Project == project)
            .OrderByDescending(p => p.ClosedAt == null).ThenByDescending(p => p.Id).Take(MaxList).ToListAsync();
        var ids = pallets.Select(p => p.Id).ToList();
        var cartons = await db.LabelPrintLogs.AsNoTracking()
            .Where(l => l.LabelPalletId != null && ids.Contains(l.LabelPalletId.Value) && l.ReprintOfId == null && holding.Contains(l.Status))
            .Select(l => new { PalletId = l.LabelPalletId!.Value, l.LotCode, l.PrintedAt, l.Qty, l.WoName }).ToListAsync();
        var byPallet = cartons.GroupBy(c => c.PalletId).ToDictionary(g => g.Key, g => g.ToList());
        var data = pallets.Select(p =>
        {
            var mine = byPallet.GetValueOrDefault(p.Id) ?? [];
            return new
            {
                p.Id, p.PalletId, p.Po, p.DefaultCode, p.Capacity, p.Cartons, p.DateCode, p.WoName, p.CreatedBy, p.CreatedAt, p.ClosedAt, p.ClosedBy,
                open = p.ClosedAt == null, pcs = mine.Sum(c => c.Qty ?? 0),
                lots = mine.Where(c => !string.IsNullOrEmpty(c.LotCode)).Select(c => c.LotCode!).Distinct().OrderBy(x => x).ToList(),
                lastPrintedAt = mine.Count == 0 ? (DateTime?)null : mine.Max(c => c.PrintedAt)
            };
        });
        return Json(new { success = true, data, limited = pallets.Count >= MaxList });
    }

    // Chi tiết 1 pallet: mọi dòng log (thùng, in lại, thùng huỷ / lỗi)
    [HttpGet("api/{id:int}")]
    public async Task<IActionResult> Detail(int id)
    {
        var pallet = await db.LabelPallets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id && p.Project == Project);
        if (pallet == null) return Json(new { success = false, error = "Không tìm thấy pallet." });
        var rows = await db.LabelPrintLogs.AsNoTracking().Where(l => l.LabelPalletId == id).OrderBy(l => l.Id)
            .Select(l => new
            {
                l.Id, l.CartonId, l.PalletId, l.LotCode, l.Qty, l.DateCode, l.WoName, l.Copies, l.EmployeeCode, l.EmployeeName,
                l.PrintedAt, l.Status, l.PrintError, l.PrintTarget, l.ReprintOfId
            }).ToListAsync();
        return Json(new { success = true, pallet, rows });
    }

    // Tìm thùng theo Lot / Carton ID / Pallet ID / PO (chứa chuỗi, mọi PO). Chỉ thùng có thật (Printed / Pending) + số lần in lại
    [HttpGet("api/search")]
    public async Task<IActionResult> Search(string? q)
    {
        var (rows, limited, error) = await SearchAsync(q, MaxSearch);
        if (error != null) return Json(new { success = false, error });
        var copies = await service.CopiesAsync(rows);
        return Json(new
        {
            success = true,
            limited,
            rows = rows.Select(r => new
            {
                r.Id, r.LabelPalletId, r.Po, r.DefaultCode, r.CartonId, r.PalletId, r.LotCode, r.Qty, r.DateCode,
                r.EmployeeCode, r.EmployeeName, r.PrintedAt, r.Status, copies = copies[r.Id]
            })
        });
    }

    // ===== In lại =====

    // Modal In lại: thông tin thùng, số bản đã in, mẫu tem đã sửa chưa, hình tem
    [HttpGet("api/log/{id:int}/reprint")]
    public async Task<IActionResult> ReprintInfo(int id) => Json(await service.ReprintInfoAsync(id));

    [HttpPost("api/log/{id:int}/reprint"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Reprint(int id, [FromBody] WalterInboxReprintRequest req)
    {
        var r = await service.ReprintAsync(id, req, admin: User.Identity?.Name ?? "");
        return Json(new { success = r.Success, error = r.Error, logIds = r.LogIds, cartonIds = r.CartonIds, printed = r.Printed });
    }

    // HTTP trực tiếp / qua Node: trình duyệt báo kết quả lần in lại (chỉ nhận dòng in lại, không đụng thùng gốc)
    [HttpPost("api/log/result"), ValidateAntiForgeryToken]
    public async Task<IActionResult> PrintResult([FromBody] WalterInboxResultRequest req)
    {
        var ids = await db.LabelPrintLogs.AsNoTracking().Where(l => req.Ids.Contains(l.Id) && l.ReprintOfId != null).Select(l => l.Id).ToListAsync();
        return Json(new { success = ids.Count > 0 && await service.ReportResultAsync(ids, req.Ok, req.Error) });
    }

    // Modal Cấu hình máy in → Kiểm tra kết nối (Server TCP): chỉ mở / đóng kết nối, không in
    [HttpPost("api/test-connection"), ValidateAntiForgeryToken]
    public async Task<IActionResult> TestConnection([FromBody] PrintTarget req)
    {
        var (printer, error) = await printers.ResolveAsync(req);
        if (printer == null || printer.Ip == null) return Json(new { success = false, error = error ?? "Chỉ kiểm tra được máy in TCP." });
        var result = await TcpPrintService.TestAsync(printer.Ip, printer.Port);
        return Json(new { success = result.Ok, error = result.Error, elapsedMs = result.ElapsedMs });
    }

    async Task<(List<LabelPrintLog> rows, bool limited, string? error)> SearchAsync(string? q, int max)
    {
        q = (q ?? "").Trim();
        if (q.Length < 2) return ([], false, "Nhập ít nhất 2 ký tự.");
        string project = Project;
        var holding = Holding;
        var rows = await db.LabelPrintLogs.AsNoTracking()
            .Where(l => l.Project == project && l.LabelPalletId != null && l.ReprintOfId == null && holding.Contains(l.Status)
                && ((l.LotCode != null && l.LotCode.Contains(q)) || (l.CartonId != null && l.CartonId.Contains(q))
                    || (l.PalletId != null && l.PalletId.Contains(q)) || (l.Po != null && l.Po.Contains(q))))
            .OrderBy(l => l.Po).ThenBy(l => l.LabelPalletId).ThenBy(l => l.Id).Take(max + 1).ToListAsync();
        return (rows.Take(max).ToList(), rows.Count > max, null);
    }

    // Packing list: kết quả truy xuất (q) hoặc 1 pallet (id). Mỗi thùng 1 dòng (CSV UTF-8 có BOM để Excel đọc đúng tiếng Việt)
    [HttpGet("api/csv")]
    public async Task<IActionResult> Csv(string? q, int? id)
    {
        List<LabelPrintLog> rows;
        string name;
        if (id != null)
        {
            var pallet = await db.LabelPallets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id && p.Project == Project);
            if (pallet == null) return NotFound();
            var holding = Holding;
            rows = await db.LabelPrintLogs.AsNoTracking().Where(l => l.LabelPalletId == id && l.ReprintOfId == null && holding.Contains(l.Status))
                .OrderBy(l => l.Id).ToListAsync();
            name = pallet.PalletId;
        }
        else
        {
            var (found, _, error) = await SearchAsync(q, 100_000);
            if (error != null) return BadRequest(error);
            rows = found;
            name = q!.Trim();
        }
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", new[] { "PO", "Flex PN", "Pallet ID", "Carton ID", "Lot Code", "QTY", "D/C", "WO", "Printed At", "Employee", "Status" }.Select(Cell)));
        foreach (var r in rows)
            sb.AppendLine(string.Join(",", new[]
            {
                r.Po, r.DefaultCode, r.PalletId, r.CartonId, r.LotCode, r.Qty?.ToString(CultureInfo.InvariantCulture), r.DateCode, r.WoName,
                r.PrintedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), r.EmployeeCode, r.Status
            }.Select(Cell)));
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        string safe = new string(name.Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '-').ToArray());
        return File(bytes, "text/csv; charset=utf-8", $"packing-list_{safe}.csv");
    }

    // Ô CSV: bọc "" khi có dấu phẩy / ngoặc kép / xuống dòng; chặn công thức Excel (=, +, @ ở đầu) bằng dấu '
    static string Cell(string? v)
    {
        v ??= "";
        if (v.Length > 0 && "=+@".Contains(v[0])) v = "'" + v;
        return v.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
    }
}
