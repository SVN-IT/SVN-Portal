using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PrintApp.Data;
using PrintApp.Models;
using PrintApp.Services;

namespace PrintApp.Controllers;

// Trang quản trị tài khoản Sakura (SM_Sakura_UserPermission) — chỉ Admin vào được. Tạo/sửa
// role/khoá/mở tài khoản/đổi mật khẩu qua UI thay vì phải tự viết INSERT SQL như trước.
[Authorize(Roles = "Admin")]
public class AdminController : Controller
{
    private readonly AppDbContext _db;
    private readonly RolePermissionService _permissions;
    private readonly OtdRawDataReportService _otdReport;
    private readonly QrSnService _qrSn;
    private readonly SerialConfigService _serialConfig;

    public AdminController(AppDbContext db, RolePermissionService permissions, OtdRawDataReportService otdReport, QrSnService qrSn, SerialConfigService serialConfig)
    {
        _db = db;
        _permissions = permissions;
        _otdReport = otdReport;
        _qrSn = qrSn;
        _serialConfig = serialConfig;
    }

    [HttpGet("/admin/users")]
    public async Task<IActionResult> Users()
    {
        var users = await _db.UserPermissions.OrderBy(x => x.Username).ToListAsync();
        ViewBag.MsgCode = TempData["MsgCode"];
        ViewBag.MsgParam = TempData["MsgParam"];
        ViewBag.ErrCode = TempData["ErrCode"];
        ViewBag.ErrParam = TempData["ErrParam"];
        return View(users);
    }

    // Thông báo thành công/lỗi lưu dưới dạng mã (key trong sakura-i18n.js, xem admin.msg*) +
    // tham số ({value}) thay vì chuỗi tiếng Việt cứng — Users.cshtml tự dịch sang EN/ZH theo
    // ngôn ngữ đang chọn (giống cơ chế errorCode/errorParams của các API JSON khác trong Sakura).
    [HttpPost("/admin/users/create")]
    public async Task<IActionResult> CreateUser([FromForm] string username, [FromForm] string password, [FromForm] string role, [FromForm] string? displayName)
    {
        username = (username ?? "").Trim();
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            TempData["ErrCode"] = "admin.msgMissingCredentials";
            return RedirectToAction(nameof(Users));
        }
        if (!UserRoles.All.Contains(role))
        {
            TempData["ErrCode"] = "admin.msgInvalidRole";
            return RedirectToAction(nameof(Users));
        }
        if (await _db.UserPermissions.AnyAsync(x => x.Username == username))
        {
            TempData["ErrCode"] = "admin.msgUserExists";
            TempData["ErrParam"] = username;
            return RedirectToAction(nameof(Users));
        }

        _db.UserPermissions.Add(new UserPermission
        {
            Username = username,
            PasswordHash = SimplePasswordHasher.Hash(password),
            CreatedAt = SakuraService.VietnamNow(),
            Role = role,
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim(),
            IsActive = true
        });
        await _db.SaveChangesAsync();

        TempData["MsgCode"] = "admin.msgCreated";
        TempData["MsgParam"] = username;
        return RedirectToAction(nameof(Users));
    }

    [HttpPost("/admin/users/{id:int}/update")]
    public async Task<IActionResult> UpdateUser(int id, [FromForm] string role, [FromForm] string? displayName, [FromForm] bool isActive)
    {
        var user = await _db.UserPermissions.FindAsync(id);
        if (user == null)
        {
            TempData["ErrCode"] = "admin.msgUserNotFound";
            return RedirectToAction(nameof(Users));
        }
        if (!UserRoles.All.Contains(role))
        {
            TempData["ErrCode"] = "admin.msgInvalidRole";
            return RedirectToAction(nameof(Users));
        }

        // Chặn tự đổi quyền/tự khoá chính tài khoản đang đăng nhập — tránh tự khoá mình ra
        // khỏi hệ thống khi không còn Admin nào khác đang online để mở lại.
        bool isSelf = string.Equals(user.Username, User.Identity?.Name, StringComparison.OrdinalIgnoreCase);
        if (isSelf && (role != UserRoles.Admin || !isActive))
        {
            TempData["ErrCode"] = "admin.msgCannotSelfDemote";
            return RedirectToAction(nameof(Users));
        }

        user.Role = role;
        user.DisplayName = string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim();
        user.IsActive = isActive;
        await _db.SaveChangesAsync();

        TempData["MsgCode"] = "admin.msgUpdated";
        TempData["MsgParam"] = user.Username;
        return RedirectToAction(nameof(Users));
    }

    [HttpPost("/admin/users/{id:int}/reset-password")]
    public async Task<IActionResult> ResetPassword(int id, [FromForm] string newPassword)
    {
        bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";

        var user = await _db.UserPermissions.FindAsync(id);
        if (user == null)
        {
            if (isAjax) return Json(new { ok = false, errorCode = "admin.msgUserNotFound", errorParam = "" });
            TempData["ErrCode"] = "admin.msgUserNotFound";
            return RedirectToAction(nameof(Users));
        }
        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 4)
        {
            if (isAjax) return Json(new { ok = false, errorCode = "admin.msgPasswordTooShort", errorParam = "" });
            TempData["ErrCode"] = "admin.msgPasswordTooShort";
            return RedirectToAction(nameof(Users));
        }

        user.PasswordHash = SimplePasswordHasher.Hash(newPassword);
        await _db.SaveChangesAsync();

        if (isAjax) return Json(new { ok = true, msgCode = "admin.msgPasswordReset", msgParam = user.Username });
        TempData["MsgCode"] = "admin.msgPasswordReset";
        TempData["MsgParam"] = user.Username;
        return RedirectToAction(nameof(Users));
    }

    [HttpPost("/admin/users/{id:int}/delete")]
    public async Task<IActionResult> DeleteUser(int id)
    {
        var user = await _db.UserPermissions.FindAsync(id);
        if (user == null)
        {
            TempData["ErrCode"] = "admin.msgUserNotFound";
            return RedirectToAction(nameof(Users));
        }

        // Chặn tự xoá chính tài khoản đang đăng nhập — cùng lý do với chặn tự đổi quyền ở
        // UpdateUser (tránh tự khoá mình ra khỏi hệ thống).
        bool isSelf = string.Equals(user.Username, User.Identity?.Name, StringComparison.OrdinalIgnoreCase);
        if (isSelf)
        {
            TempData["ErrCode"] = "admin.msgCannotSelfDelete";
            return RedirectToAction(nameof(Users));
        }

        _db.UserPermissions.Remove(user);
        await _db.SaveChangesAsync();

        TempData["MsgCode"] = "admin.msgDeleted";
        TempData["MsgParam"] = user.Username;
        return RedirectToAction(nameof(Users));
    }

    // Xem lại nhật ký ai vào trang nào lúc mấy giờ (SM_Sakura_UserActivityLog, ghi bởi
    // Filters/LogPageVisitFilter — chỉ log các trang thao tác chính, không log History).
    [HttpGet("/admin/activity-log")]
    public async Task<IActionResult> ActivityLog([FromQuery] string? username, [FromQuery] DateTime? dateFrom, [FromQuery] DateTime? dateTo, [FromQuery] int page = 1)
    {
        const int pageSize = 30;
        page = page < 1 ? 1 : page;

        var query = _db.UserActivityLogs.AsQueryable();
        if (!string.IsNullOrWhiteSpace(username))
            query = query.Where(x => x.Username.Contains(username.Trim()));
        if (dateFrom.HasValue)
            query = query.Where(x => x.Timeline >= dateFrom.Value.Date);
        if (dateTo.HasValue)
            query = query.Where(x => x.Timeline < dateTo.Value.Date.AddDays(1));

        var total = await query.CountAsync();
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
        page = Math.Min(page, totalPages);

        var items = await query.OrderByDescending(x => x.Timeline)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync();

        ViewBag.FilterUsername = username;
        ViewBag.FilterDateFrom = dateFrom?.ToString("yyyy-MM-dd");
        ViewBag.FilterDateTo = dateTo?.ToString("yyyy-MM-dd");
        ViewBag.Page = page;
        ViewBag.TotalPages = totalPages;
        ViewBag.Total = total;
        return View(items);
    }

    // Xem lại nhật ký ai bấm "Confirm & Continue" trên modal Pallet Info thiếu trường (VD PO
    // Number/Delivery Address...), lúc nào, thiếu đúng những trường nào — SM_Sakura_PalletInfoConfirm_Log,
    // ghi bởi SakuraController.LogPalletInfoConfirm khi in tem HongKong dù thiếu dữ liệu.
    [HttpGet("/admin/pallet-info-confirm-log")]
    public async Task<IActionResult> PalletInfoConfirmLog([FromQuery] string? workOrder, [FromQuery] string? confirmedBy, [FromQuery] DateTime? dateFrom, [FromQuery] DateTime? dateTo, [FromQuery] int page = 1)
    {
        const int pageSize = 30;
        page = page < 1 ? 1 : page;

        var query = _db.PalletInfoConfirmLogs.AsQueryable();
        if (!string.IsNullOrWhiteSpace(workOrder))
            query = query.Where(x => x.WorkOrder.Contains(workOrder.Trim()));
        if (!string.IsNullOrWhiteSpace(confirmedBy))
            query = query.Where(x => x.ConfirmedBy.Contains(confirmedBy.Trim()));
        if (dateFrom.HasValue)
            query = query.Where(x => x.ConfirmedAt >= dateFrom.Value.Date);
        if (dateTo.HasValue)
            query = query.Where(x => x.ConfirmedAt < dateTo.Value.Date.AddDays(1));

        var total = await query.CountAsync();
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
        page = Math.Min(page, totalPages);

        var items = await query.OrderByDescending(x => x.ConfirmedAt)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync();

        ViewBag.FilterWorkOrder = workOrder;
        ViewBag.FilterConfirmedBy = confirmedBy;
        ViewBag.FilterDateFrom = dateFrom?.ToString("yyyy-MM-dd");
        ViewBag.FilterDateTo = dateTo?.ToString("yyyy-MM-dd");
        ViewBag.Page = page;
        ViewBag.TotalPages = totalPages;
        ViewBag.Total = total;
        return View(items);
    }

    // ── Ma trận Role x Chức năng (SM_Sakura_RolePermission) — thay cho việc phải sửa code/deploy
    // lại mỗi khi cần đổi Role nào dùng được chức năng nào. Xem RolePermissionService,
    // Filters/RequireFeatureAttribute.cs. Role "Admin" không hiện ở đây — luôn được phép mọi thứ.
    [HttpGet("/admin/permissions")]
    public async Task<IActionResult> Permissions()
    {
        var rows = await _permissions.GetAllAsync();
        var lookup = rows.ToDictionary(x => (x.Role, x.FeatureKey), x => x.IsAllowed);

        var matrix = SakuraFeatures.All.Select(f => new PermissionMatrixRow
        {
            FeatureKey = f.Key,
            FeatureLabel = f.Label,
            AllowedByRole = UserRoles.Assignable.ToDictionary(
                role => role,
                role => lookup.TryGetValue((role, f.Key), out var allowed) && allowed)
        }).ToList();

        ViewBag.PermMsg = TempData["PermMsg"];
        return View(matrix);
    }

    // Form gửi lên các checkbox đang TICK dưới dạng "Role|FeatureKey" (chỉ những ô được chọn mới
    // có mặt trong checkedCells — HTML checkbox không gửi khi bỏ tick), nên phải khởi tạo ĐỦ mọi
    // ô Role x FeatureKey = false trước, rồi bật true đúng những ô có trong checkedCells — không
    // được chỉ insert/update những ô tick (sẽ không tắt được ô vừa bỏ tick).
    [HttpPost("/admin/permissions/save")]
    public async Task<IActionResult> SavePermissions([FromForm] List<string>? checkedCells)
    {
        var updates = new Dictionary<(string Role, string FeatureKey), bool>();
        foreach (var role in UserRoles.Assignable)
            foreach (var feature in SakuraFeatures.All)
                updates[(role, feature.Key)] = false;

        foreach (var cell in checkedCells ?? new List<string>())
        {
            var parts = cell.Split('|', 2);
            if (parts.Length != 2) continue;
            var key = (Role: parts[0], FeatureKey: parts[1]);
            if (updates.ContainsKey(key)) updates[key] = true;
        }

        await _permissions.SaveAsync(updates, User.Identity?.Name);

        TempData["PermMsg"] = "✓ Permissions saved.";
        return RedirectToAction(nameof(Permissions));
    }

    // ── OTD_RawData Report (soát completeness TRƯỚC khi bật Sakura:ExtApi:EnableOtdRawDataAppend
    // cho khách hàng thật) — xem OtdRawDataReportService. Admin-only (KHÔNG đưa vào ma trận
    // RolePermission, giống các trang /admin/* khác — hardcode [Authorize(Roles="Admin")] ở đầu
    // class này). ──────────────────────────────────────────────────────────────────────────────

    [HttpGet("/admin/api-report")]
    public IActionResult ApiReport()
    {
        return View();
    }

    [HttpGet("/api/admin/api-report")]
    public async Task<IActionResult> GetApiReport([FromQuery] DateTime fromDate, [FromQuery] DateTime toDate)
    {
        try
        {
            var result = await _otdReport.GetReportAsync(fromDate, toDate);
            return Ok(new { ok = true, data = result });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { ok = false, error = ex.Message });
        }
    }

    [HttpPost("/api/admin/api-report/backfill")]
    public async Task<IActionResult> BackfillApiReport([FromBody] OtdReportBackfillRequest? req)
    {
        if (req == null)
            return BadRequest(new { ok = false, error = "Thiếu khoảng ngày cần backfill." });

        try
        {
            int count = await _otdReport.BackfillAsync(req.FromDate, req.ToDate);
            return Ok(new { ok = true, data = new { backfilledCount = count } });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { ok = false, error = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { ok = false, error = ex.Message });
        }
    }

    // ── QR SN Counter seed ────────────────────────────────────────────────────

    [HttpGet("/admin/qrsn-counter")]
    public async Task<IActionResult> QrSnCounter()
    {
        var variants = await _serialConfig.GetVariantsAsync();
        ViewBag.Variants = variants;
        return View();
    }

    // Đọc MAX RunningNumberInt hiện tại cho tổ hợp date + variant + line.
    [HttpGet("/api/admin/qrsn/counter")]
    public async Task<IActionResult> GetQrSnCounter([FromQuery] string date, [FromQuery] string variant, [FromQuery] string line)
    {
        if (!DateTime.TryParse(date, out var prodDate))
            return BadRequest(new { ok = false, error = "Ngày không hợp lệ." });

        int? maxRunning = await _db.QrSnPrintLogs.AsNoTracking()
            .Where(x => x.ProductionDate == prodDate.Date && x.Variant == variant && x.ProductionLine == line && x.Type == "sn")
            .Select(x => (int?)x.RunningNumberInt)
            .MaxAsync();

        int current = maxRunning ?? -1;
        string currentStr = current >= 0 ? QrSnService.Base34Encode(current).PadLeft(3, '0') : "—";
        string nextSerial = current < QrSnService.MaxRunningNumberInt
            ? QrSnService.BuildSerial(variant, prodDate, line, QrSnService.Base34Encode(current + 1).PadLeft(3, '0'))
            : "(Full)";

        return Ok(new { ok = true, data = new { currentInt = current, currentStr, nextSerial } });
    }

    // Chèn seed record để đặt lại counter. RunningNumberInt = giá trị cần đặt (serial kế tiếp = value + 1).
    [HttpPost("/api/admin/qrsn/counter")]
    public async Task<IActionResult> SetQrSnCounter([FromBody] QrSnCounterSeedRequest? req)
    {
        if (req == null) return BadRequest(new { ok = false, error = "Thiếu dữ liệu." });
        if (!DateTime.TryParse(req.Date, out var prodDate))
            return BadRequest(new { ok = false, error = "Ngày không hợp lệ." });
        if (req.RunningNumberInt < 0 || req.RunningNumberInt > QrSnService.MaxRunningNumberInt)
            return BadRequest(new { ok = false, error = $"Giá trị phải từ 0 đến {QrSnService.MaxRunningNumberInt}." });

        var variantMap = await _serialConfig.GetVariantColorMapAsync();
        if (!variantMap.TryGetValue(req.Variant, out string? color))
            return BadRequest(new { ok = false, error = $"Variant '{req.Variant}' không tồn tại." });

        if (!await _serialConfig.IsValidProductionLineAsync(req.Line))
            return BadRequest(new { ok = false, error = "Line không hợp lệ." });

        // Không cho set thấp hơn giá trị đang có — tránh tạo ra trùng serial.
        int? existingMax = await _db.QrSnPrintLogs.AsNoTracking()
            .Where(x => x.ProductionDate == prodDate.Date && x.Variant == req.Variant && x.ProductionLine == req.Line && x.Type == "sn")
            .Select(x => (int?)x.RunningNumberInt)
            .MaxAsync();

        if (existingMax.HasValue && req.RunningNumberInt <= existingMax.Value)
            return BadRequest(new { ok = false, error = $"Giá trị phải lớn hơn counter hiện tại ({existingMax.Value}). Nếu muốn giảm, xoá trực tiếp trong DB." });

        string runningStr = QrSnService.Base34Encode(req.RunningNumberInt).PadLeft(3, '0');
        string serial = QrSnService.BuildSerial(req.Variant, prodDate, req.Line, runningStr);

        var seed = new QrSnPrintLog
        {
            SerialNumber  = serial,
            FullSerial    = serial,
            Type          = "sn",
            Source        = "Seed",
            Model         = QrSnService.Model,
            Variant       = req.Variant,
            Color         = color,
            ProductionLine= req.Line,
            ProductionDate= prodDate.Date,
            RunningNumber = runningStr,
            RunningNumberInt = req.RunningNumberInt,
            PrintedAt     = DateTime.UtcNow,
            PrintedBy     = User.Identity?.Name ?? "admin",
            BatchId       = Guid.NewGuid(),
        };

        _db.QrSnPrintLogs.Add(seed);
        await _db.SaveChangesAsync();

        return Ok(new { ok = true, data = new { serial, runningNumberInt = req.RunningNumberInt, runningStr } });
    }
}

public class QrSnCounterSeedRequest
{
    public string Date    { get; set; } = "";
    public string Variant { get; set; } = "";
    public string Line    { get; set; } = "";
    public int RunningNumberInt { get; set; }
}

public class PermissionMatrixRow
{
    public string FeatureKey { get; set; } = "";
    public string FeatureLabel { get; set; } = "";
    public Dictionary<string, bool> AllowedByRole { get; set; } = new();
}
