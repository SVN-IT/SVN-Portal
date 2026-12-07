using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Toast.Web.Data;
using Toast.Web.Features.LabelTemplate;
using Toast.Web.Features.Printer;
using Toast.Web.Features.WalterInbox;

namespace Toast.Web.Features.Pop;

// Màn in tem thùng POP tại /pop, không cần đăng nhập admin (PopService)
[AllowAnonymous]
[Route("pop")]
public sealed class PopController(PopService service, PrinterLookup printers, ToastDbContext db) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index() => View(await printers.ListAsync());

    [HttpGet("api/wo")]
    public async Task<IActionResult> OpenWo(string? wo) => Json(await service.OpenAsync(wo));

    [HttpGet("api/templates")]
    public async Task<IActionResult> Templates() => Json(new { success = true, templates = await service.TemplatesAsync() });

    [HttpPost("api/context"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Context([FromBody] WalterInboxContextRequest req) => Json(await service.ContextAsync(req.TemplateId, req.Wo));

    [HttpPost("api/employee"), ValidateAntiForgeryToken]
    public async Task<IActionResult> CheckEmployee([FromBody] WalterInboxEmployeeRequest req)
    {
        var (code, name, error) = await service.CheckEmployeeAsync(req.Code);
        return Json(new { success = error == null, code, name, error });
    }

    [HttpPost("api/preview"), ValidateAntiForgeryToken]
    public IActionResult Preview([FromBody] ZplPreviewRequest req) => Json(ZplPreviewService.PreviewResponse(req));

    [HttpPost("api/print"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Print([FromBody] PopPrintRequest req) => Json(ToJson(await service.PrintAsync(req)));

    // In lại đúng tem đã in (giá trị đã lưu)
    [HttpPost("api/log/{id:int}/reprint"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Reprint(int id, [FromBody] PopReprintRequest req) => Json(ToJson(await service.ReprintAsync(id, req)));

    // Tiến độ in (chỉ Server TCP): trạng thái máy in (~HS), dừng / chạy tiếp, huỷ lô đang in
    [HttpPost("api/printer/status"), ValidateAntiForgeryToken]
    public async Task<IActionResult> PrinterStatus([FromBody] PrintTarget req) => Json(await service.PrinterStatusAsync(req));

    [HttpPost("api/printer/pause"), ValidateAntiForgeryToken]
    public async Task<IActionResult> PrinterPause([FromBody] PrintTarget req) => Control(await service.PrinterControlAsync(req, pause: true));

    [HttpPost("api/printer/resume"), ValidateAntiForgeryToken]
    public async Task<IActionResult> PrinterResume([FromBody] PrintTarget req) => Control(await service.PrinterControlAsync(req, pause: false));

    IActionResult Control(string? error) => Json(new { success = error == null, error });

    [HttpPost("api/log/{id:int}/cancel"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, [FromBody] PrintTarget req)
    {
        var (printed, copies, error) = await service.CancelAsync(id, req);
        return Json(new { success = error == null, error, printed, copies });
    }

    // Trình duyệt báo kết quả gửi tới agent / máy in (chế độ không phải Server TCP)
    [HttpPost("api/log/{id:int}/result"), ValidateAntiForgeryToken]
    public async Task<IActionResult> PrintResult(int id, [FromBody] PopResultRequest req) =>
        Json(new { success = await service.ReportResultAsync(id, req.Ok, req.Error) });

    // Icon mạng: gọi được server VÀ server kết nối được DB (như trạm /toast). Kèm giờ server để so đồng hồ máy in
    [HttpGet("api/ping")]
    public async Task<IActionResult> Ping()
    {
        Response.Headers.CacheControl = "no-store";
        bool ok = await DbHealth.CheckAsync(db);
        return Json(new { success = ok, db = ok, now = ToastClock.Now, error = ok ? null : "Server không kết nối được cơ sở dữ liệu." });
    }

    // Mọi mẫu POP để trình duyệt lưu sẵn, in khi mất kết nối server
    [HttpGet("api/offline")]
    public async Task<IActionResult> Offline()
    {
        Response.Headers.CacheControl = "no-store";
        return Json(new { success = true, templates = await service.OfflineTemplatesAsync(), now = ToastClock.Now });
    }

    // Có kết nối lại: ghi log các lần in lúc mất kết nối
    [HttpPost("api/offline/sync"), ValidateAntiForgeryToken]
    public async Task<IActionResult> OfflineSync([FromBody] PopOfflineSyncRequest req)
    {
        var items = req.Items ?? [];
        if (items.Count > 200) return Json(new { success = false, error = "Tối đa 200 lần in mỗi lần gửi." });
        return Json(new { success = true, added = await service.SyncOfflineAsync(items) });
    }

    [HttpGet("api/recent")]
    public async Task<IActionResult> Recent(string? code) =>
        Json(new { success = true, recent = string.IsNullOrWhiteSpace(code) ? [] : await service.RecentAsync(code.Trim()) });

    // Modal Cấu hình máy in → Kiểm tra kết nối (Server TCP): chỉ mở / đóng kết nối, không in
    [HttpPost("api/test-connection"), ValidateAntiForgeryToken]
    public async Task<IActionResult> TestConnection([FromBody] PrintTarget req)
    {
        var (printer, error) = await printers.ResolveAsync(req);
        if (printer == null || printer.Ip == null) return Json(new { success = false, error = error ?? "Chỉ kiểm tra được máy in TCP." });
        var result = await LabelPrint.TcpPrintService.TestAsync(printer.Ip, printer.Port);
        return Json(new { success = result.Ok, error = result.Error, elapsedMs = result.ElapsedMs });
    }

    static object ToJson(PopPrintResult r) => new
    {
        success = r.Success,
        error = r.Error,
        field = r.Field,
        logId = r.LogId,
        printed = r.Printed
    };
}
