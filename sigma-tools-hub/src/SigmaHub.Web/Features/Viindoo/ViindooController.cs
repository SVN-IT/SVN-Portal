using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using SigmaHub.Web.Features.Portal;

namespace SigmaHub.Web.Features.Viindoo;

/// <summary>
/// Read-only lookups for admin screens (permission editor, add admin), served from the 1 hour caches.
/// <c>available: false</c> means Viindoo could not be read, not "nothing found".
/// </summary>
[Authorize]
[Route("admin/viindoo")]
public sealed class ViindooController(EmployeeDirectory employees, DepartmentDirectory departments,
    IStringLocalizer<SharedResource> l) : Controller
{
    [HttpGet("departments")]
    public async Task<IActionResult> Departments()
    {
        var result = await departments.GetAsync();
        var data = result.Items.Values
            .OrderBy(d => d.Name, StringComparer.Create(System.Globalization.CultureInfo.CurrentUICulture, true))
            .Select(d => new { id = d.Id, name = d.Name });
        return Json(new { success = true, available = result.Available, data });
    }

    [HttpGet("employees/{code}")]
    public async Task<IActionResult> Employee(string code)
    {
        if (EmployeeAuth.NormalizeCode(code) is not string normalized)
            return Json(new { success = false, available = true, error = l["Access.Err.CodeFormatShort"].Value });
        var (employee, available) = await employees.FindAsync(normalized);
        if (!available)
            return Json(new { success = false, available = false, error = l["Viindoo.Err.Unavailable"].Value });
        if (employee == null)
            return Json(new { success = false, available = true, error = l["Access.Err.CodeUnknown", normalized].Value });
        return Json(new
        {
            success = true,
            available = true,
            data = new { code = employee.Code, name = employee.Name, departmentName = employee.DepartmentName },
        });
    }
}
