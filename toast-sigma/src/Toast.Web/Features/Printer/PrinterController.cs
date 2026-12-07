using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Toast.Web.Data;
using Toast.Web.Features.LabelPrint;

namespace Toast.Web.Features.Printer;

// Màn quản lý máy in (bảng Toast_Printer), truy cập tại /admin/printer
[Authorize]
[Route("admin/printer")]
public sealed class PrinterController(ToastDbContext db, ILogger<PrinterController> logger) : Controller
{
    static readonly int[] DpiOptions = LabelTemplate.ZplDpi.Supported;

    // ===== Trang =====

    [HttpGet("")]
    public IActionResult Index() => View(DpiOptions);

    // ===== API JSON =====

    [HttpGet("api")]
    public async Task<IActionResult> GetAll()
    {
        var data = await db.Printers.AsNoTracking().OrderBy(p => p.Name).ToListAsync();
        return Json(new { success = true, data });
    }

    [HttpGet("api/{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var data = await db.Printers.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
        return data == null ? Json(new { success = false, error = "Không tìm thấy máy in." }) : Json(new { success = true, data });
    }

    [HttpPost("api"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([FromBody] PrinterRequest req)
    {
        var data = Normalize(req);
        string? error = Validate(data) ?? await DuplicateError(data, null);
        if (error != null) return Json(new { success = false, error });

        data.CreatedAt = ToastClock.Now;
        db.Printers.Add(data);
        await db.SaveChangesAsync();
        return Json(new { success = true, id = data.Id, message = "Tạo mới thành công" });
    }

    [HttpPost("api/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(int id, [FromBody] PrinterRequest req)
    {
        var current = await db.Printers.FirstOrDefaultAsync(p => p.Id == id);
        if (current == null) return Json(new { success = false, error = "Không tìm thấy máy in, có thể đã bị xoá." });

        var data = Normalize(req);
        string? error = Validate(data) ?? await DuplicateError(data, id);
        if (error != null) return Json(new { success = false, error });

        current.Code = data.Code;
        current.Name = data.Name;
        current.Ip = data.Ip;
        current.Port = data.Port;
        current.Dpi = data.Dpi;
        current.Location = data.Location;
        current.IsActive = data.IsActive;
        current.UpdatedAt = ToastClock.Now;
        await db.SaveChangesAsync();
        return Json(new { success = true, message = "Cập nhật thành công" });
    }

    // Box / lần xác nhận chỉ lưu mô tả máy in (PrintTarget), xoá máy in không mất lịch sử
    [HttpPost("api/{id:int}/delete"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var current = await db.Printers.FirstOrDefaultAsync(p => p.Id == id);
        if (current == null) return Json(new { success = false, error = "Không tìm thấy máy in, có thể đã bị xoá." });

        db.Printers.Remove(current);
        await db.SaveChangesAsync();
        return Json(new { success = true, message = "Xoá thành công" });
    }

    // Kiểm tra máy in có phản hồi không (chỉ mở/đóng kết nối, không in), dùng IP/Port đang nhập trong form
    [HttpPost("api/test"), ValidateAntiForgeryToken]
    public async Task<IActionResult> TestConnection([FromBody] PrinterTestRequest req)
    {
        if (TargetError(req, out string ip) is { } error) return Json(new { success = false, error });

        var result = await TcpPrintService.TestAsync(ip, req.Port);
        return Json(new { success = result.Ok, error = result.Error, elapsedMs = result.ElapsedMs });
    }

    // ===== Font trên máy in (PrinterFonts) =====
    // Theo IP / port gửi lên (không cần máy in trong danh sách, như Thử kết nối): nút "Font máy in" và mục Font trong modal Thêm / Sửa

    // Mỗi IP:port chỉ 1 lần nạp cùng lúc (2 admin bấm cùng lúc thì người sau chờ)
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, SemaphoreSlim> FontLocks = new();

    // Hỏi máy in (^HW) xem đã có font nào trong danh sách Toast nạp
    [HttpPost("api/fonts"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Fonts([FromBody] PrinterTestRequest req)
    {
        if (TargetError(req, out string ip) is { } error) return Json(new { success = false, error });

        var status = await PrinterFonts.ListAsync(ip, req.Port);
        var dir = status.Dir;
        var fonts = PrinterFonts.All.Select(f => new
        {
            key = f.Key,
            label = f.Label,
            file = f.PrinterFile,
            size = PrinterFonts.Bytes(f).Length,
            printerSize = dir != null && dir.Files.TryGetValue(f.PrinterFile, out long s) ? s : (long?)null
        });
        return Json(new { success = status.Error == null, error = status.Error, fonts, freeBytes = dir?.FreeBytes, printer = $"{ip}:{req.Port}" });
    }

    [HttpPost("api/fonts/{key}/install"), ValidateAntiForgeryToken]
    public async Task<IActionResult> InstallFont(string key, [FromBody] PrinterTestRequest req)
    {
        if (TargetError(req, out string ip) is { } error) return Json(new { success = false, error });
        var font = PrinterFonts.Find(key);
        if (font == null) return Json(new { success = false, error = "Font không có trong danh sách Toast nạp." });

        var gate = FontLocks.GetOrAdd($"{ip}:{req.Port}", _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();
        try
        {
            var r = await PrinterFonts.InstallAsync(ip, req.Port, font);
            logger.LogInformation("Font máy in: {User} nạp {Font} vào {Ip}:{Port}: {Result}",
                User.Identity?.Name, font.PrinterFile, ip, req.Port, r.Ok ? "thành công" : r.Error);
            return Json(new { success = r.Ok, error = r.Error, bytes = r.Bytes, elapsedMs = r.ElapsedMs, printerSize = r.PrinterSize, file = font.PrinterFile });
        }
        finally
        {
            gate.Release();
        }
    }

    static string? TargetError(PrinterTestRequest req, out string ip)
    {
        ip = (req.Ip ?? "").Trim();
        if (!PrinterLookup.Ipv4Regex.IsMatch(ip)) return "Địa chỉ IP không hợp lệ.";
        if (req.Port < 1 || req.Port > 65535) return "Port phải từ 1 đến 65535.";
        return null;
    }

    // ===== Helpers =====

    static Printer Normalize(PrinterRequest req) => new()
    {
        Code = (req.Code ?? "").Trim().ToUpperInvariant(),
        Name = (req.Name ?? "").Trim(),
        Ip = (req.Ip ?? "").Trim(),
        Port = req.Port,
        // Trống = 300 dpi (mẫu tem chuẩn); mẫu 300 dpi in trên máy 600 dpi thì tự nhân đôi ZPL
        Dpi = req.Dpi is > 0 ? req.Dpi : LabelTemplate.ZplDpi.Default,
        Location = string.IsNullOrWhiteSpace(req.Location) ? null : req.Location.Trim(),
        IsActive = req.IsActive
    };

    static string? Validate(Printer p)
    {
        if (p.Code.Length == 0) return "Vui lòng nhập mã máy in.";
        if (p.Code.Length > 50) return "Mã máy in tối đa 50 ký tự.";
        if (p.Name.Length == 0) return "Vui lòng nhập tên máy in.";
        if (p.Name.Length > 100) return "Tên máy in tối đa 100 ký tự.";
        if (!PrinterLookup.Ipv4Regex.IsMatch(p.Ip)) return "Địa chỉ IP không hợp lệ (VD 192.168.1.50).";
        if (p.Port < 1 || p.Port > 65535) return "Port phải từ 1 đến 65535.";
        if (p.Dpi != null && !DpiOptions.Contains(p.Dpi.Value)) return "DPI chỉ được là 300 hoặc 600.";
        if (p.Location?.Length > 100) return "Vị trí tối đa 100 ký tự.";
        return null;
    }

    // Mã máy in không trùng (DB cũng có unique index chặn lần cuối)
    async Task<string?> DuplicateError(Printer p, int? exceptId)
    {
        var other = await db.Printers.AsNoTracking()
            .Where(x => x.Id != exceptId && x.Code == p.Code)
            .Select(x => x.Name).FirstOrDefaultAsync();
        return other == null ? null : $"Mã {p.Code} đã dùng cho máy in {other}.";
    }
}
