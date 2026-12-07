using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Toast.Web.Features.LabelTemplate;
using Toast.Web.Features.Printer;

namespace Toast.Web.Features.WalterInbox;

// Màn in tem carton Walter Inbox (Flex) tại /walter-inbox, không cần đăng nhập admin (WalterInboxService)
[AllowAnonymous]
[Route("walter-inbox")]
public sealed class WalterInboxController(WalterInboxService service, PrinterLookup printers) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index() => View(await printers.ListAsync());

    // Đọc WO: thông tin WO + mẫu tem + biến + các lần in gần nhất
    [HttpGet("api/wo")]
    public async Task<IActionResult> OpenWo(string? wo) => Json(await service.OpenAsync(wo));

    // Mọi mẫu tem của dự án (chọn không cần WO)
    [HttpGet("api/templates")]
    public async Task<IActionResult> Templates() => Json(new { success = true, templates = await service.TemplatesAsync() });

    // Chọn mẫu: biến + giá trị (theo WO nếu có, không thì theo sản phẩm Viindoo cùng mã với mẫu)
    [HttpPost("api/context"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Context([FromBody] WalterInboxContextRequest req) => Json(await service.ContextAsync(req.TemplateId, req.Wo));

    // PO + mã SP: pallet đang mở, số thùng / pallet + số lô lần trước, số thùng đã in
    [HttpGet("api/po")]
    public async Task<IActionResult> Po(string? code, string? po) => Json(await service.PoAsync(code, po));

    // Pallet mới: chốt pallet đang mở của PO, thùng in sau sang pallet mới
    [HttpPost("api/pallet/close"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ClosePallet([FromBody] WalterInboxPalletRequest req) => Json(await service.ClosePalletAsync(req));

    // In lại đúng tem đã in (cùng Carton ID), ghi log
    [HttpPost("api/log/{id:int}/reprint"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Reprint(int id, [FromBody] WalterInboxReprintRequest req) => Json(ToJson(await service.ReprintAsync(id, req)));

    // Kiểm tra mã nhân viên (SVN + 4 số) trước khi in
    [HttpPost("api/employee"), ValidateAntiForgeryToken]
    public async Task<IActionResult> CheckEmployee([FromBody] WalterInboxEmployeeRequest req)
    {
        var (code, name, error) = await service.CheckEmployeeAsync(req.Code);
        return Json(new { success = error == null, code, name, error });
    }

    // Carton ID / Pallet ID / Lot / QR dự kiến (số kế tiếp, số thật cấp lúc in)
    [HttpPost("api/generate"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Generate([FromBody] WalterInboxGenerateRequest req) =>
        Json(await service.GenerateAsync(req.TemplateId, req.Values, req.CartonsPerPallet, req.Pcs));

    [HttpPost("api/preview"), ValidateAntiForgeryToken]
    public IActionResult Preview([FromBody] ZplPreviewRequest req) => Json(ZplPreviewService.PreviewResponse(req));

    [HttpPost("api/print"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Print([FromBody] WalterInboxPrintRequest req)
    {
        return Json(ToJson(await service.PrintAsync(req)));
    }

    static object ToJson(WalterInboxService.PrintResult r) => new
    {
        success = r.Success,
        error = r.Error,
        field = r.Field,
        logIds = r.LogIds,
        cartonIds = r.CartonIds,
        printed = r.Printed,
        po = r.Po,
        qtys = r.Qtys,
        palletIds = r.PalletIds
    };

    // Trình duyệt báo kết quả gửi tới agent / máy in (chế độ không phải Server TCP) cho các thùng của 1 lần In
    [HttpPost("api/log/result"), ValidateAntiForgeryToken]
    public async Task<IActionResult> PrintResult([FromBody] WalterInboxResultRequest req) =>
        Json(new { success = await service.ReportResultAsync(req.Ids, req.Ok, req.Error) });

    // Tiến độ lô đang in (Server TCP): trạng thái máy in, Dừng / Chạy tiếp, Huỷ (thùng chưa in: ID bỏ)
    [HttpPost("api/printer/status"), ValidateAntiForgeryToken]
    public async Task<IActionResult> PrinterStatus([FromBody] PrintTarget req) => Json(await service.PrinterStatusAsync(req));

    [HttpPost("api/printer/pause"), ValidateAntiForgeryToken]
    public async Task<IActionResult> PrinterPause([FromBody] PrintTarget req) => Control(await service.PrinterControlAsync(req, pause: true));

    [HttpPost("api/printer/resume"), ValidateAntiForgeryToken]
    public async Task<IActionResult> PrinterResume([FromBody] PrintTarget req) => Control(await service.PrinterControlAsync(req, pause: false));

    IActionResult Control(string? error) => Json(new { success = error == null, error });

    [HttpPost("api/job/cancel"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel([FromBody] WalterInboxJobRequest req)
    {
        var (printed, total, error) = await service.CancelAsync(req.Ids, req.Printer);
        return Json(new { success = error == null, error, printed, total });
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
}
