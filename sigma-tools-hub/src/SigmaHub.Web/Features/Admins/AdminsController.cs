using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using SigmaHub.Web.Data;
using SigmaHub.Web.Features.Account;
using SigmaHub.Web.Features.Viindoo;

namespace SigmaHub.Web.Features.Admins;

/// <summary>
/// Admin management (/admin/accounts, ADR-004, D12): any admin may add or remove DB admins; nobody removes themselves
/// (AC-35); super admins from config are listed read-only (AC-36, AC-39). Removing an admin or resetting their password
/// signs out their open sessions at the next request (AC-34, via AdminAuth's stamp check).
/// </summary>
[Authorize]
[Route("admin/accounts")]
public sealed class AdminsController(HubDbContext db, AdminAuth auth, IOptionsMonitor<SuperAdminOptions> superAdmins,
    EmployeeDirectory employees, IStringLocalizer<SharedResource> l) : Controller
{
    [HttpGet("")]
    public IActionResult Index() => View();

    [HttpGet("api")]
    public async Task<IActionResult> GetAll()
    {
        var directory = await employees.GetAsync();
        var rows = AdminList.Build(superAdmins.CurrentValue.ValidEntries().Keys, await db.Admins.AsNoTracking().ToListAsync(),
            directory, CurrentCode);
        return Json(new { success = true, data = rows, viindooAvailable = directory.Available });
    }

    [HttpPost("api"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Add([FromBody] AddAdminRequest? req)
    {
        if (!ModelState.IsValid || req == null)
            return Error("Common.Err.BadBody");
        var (code, error) = req.Validate();
        if (code == null)
            return Json(new { success = false, error = error!.Text(l) });
        if (superAdmins.CurrentValue.ValidEntries().ContainsKey(code))
            return Error("Admins.Err.IsSuper", code);
        if (await db.Admins.AnyAsync(a => a.EmployeeCode == code))
            return Error("Admins.Err.Exists", code);

        // Only active employees can become admins (REQ rule 8); unknown when Viindoo cannot be read, so refuse.
        var (employee, available) = await employees.FindAsync(code);
        if (!available)
            return Error("Viindoo.Err.Unavailable");
        if (employee == null)
            return Error("Access.Err.CodeUnknown", code);

        var admin = new HubAdmin { EmployeeCode = code, Name = employee.Name, CreatedAt = HubClock.Now, CreatedBy = CurrentCode ?? "" };
        auth.SetPassword(admin, req.Password!);
        db.Admins.Add(admin);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Another admin added the same code at the same moment (unique EmployeeCode).
            return Error("Admins.Err.Exists", code);
        }
        return Json(new { success = true, id = admin.Id, message = l["Admins.Msg.Added", code].Value });
    }

    [HttpPost("api/{id:int}/delete"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var admin = await db.Admins.FirstOrDefaultAsync(a => a.Id == id);
        if (admin == null)
            return Error("Admins.Err.NotFound");
        if (admin.EmployeeCode == CurrentCode)
            return Error("Admins.Err.DeleteSelf");
        if (superAdmins.CurrentValue.ValidEntries().ContainsKey(admin.EmployeeCode))
            return Error("Admins.Err.SuperReadOnly");
        db.Admins.Remove(admin);
        await db.SaveChangesAsync();
        return Json(new { success = true, message = l["Admins.Msg.Deleted", admin.EmployeeCode].Value });
    }

    /// <summary>Sets a new password for another DB admin; their open sessions end (stamp). Own password: account page.</summary>
    [HttpPost("api/{id:int}/password"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(int id, [FromBody] PasswordRequest? req)
    {
        if (!ModelState.IsValid || req == null)
            return Error("Common.Err.BadBody");
        var admin = await db.Admins.FirstOrDefaultAsync(a => a.Id == id);
        if (admin == null)
            return Error("Admins.Err.NotFound");
        if (admin.EmployeeCode == CurrentCode)
            return Error("Admins.Err.ResetSelf");
        if (superAdmins.CurrentValue.ValidEntries().ContainsKey(admin.EmployeeCode))
            return Error("Admins.Err.SuperReadOnly");
        if (PasswordRequest.Check(req.Password) is { } error)
            return Json(new { success = false, error = error.Text(l) });
        auth.SetPassword(admin, req.Password!);
        await db.SaveChangesAsync();
        return Json(new { success = true, message = l["Admins.Msg.PasswordReset", admin.EmployeeCode].Value });
    }

    string? CurrentCode => User.FindFirstValue(AdminAuth.CodeClaim);

    JsonResult Error(string key, params object[] args) => Json(new { success = false, error = l[key, args].Value });
}
