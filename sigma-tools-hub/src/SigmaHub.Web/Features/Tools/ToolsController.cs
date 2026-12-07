using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using SigmaHub.Web.Data;
using SigmaHub.Web.Features.Account;
using SigmaHub.Web.Features.Viindoo;
using SigmaHub.Web.Shared;

namespace SigmaHub.Web.Features.Tools;

/// <summary>
/// Admin tool list (/admin/tools): page + JSON API, same shape as toast's Printer screen.
/// API answers <c>{ success, data | id, message | error }</c>. Permissions per tool (ADR-003) live under api/{id}/access.
/// </summary>
[Authorize]
[Route("admin/tools")]
public sealed class ToolsController(HubDbContext db, EmployeeDirectory employees, DepartmentDirectory departments,
    IStringLocalizer<SharedResource> l) : Controller
{
    const string NotFoundMessage = "Tools.Err.NotFound";
    const string BadBodyMessage = "Common.Err.BadBody";
    public const string ConcurrentAccessMessage = "Access.Err.Concurrent";

    [HttpGet("")]
    public IActionResult Index() => View();

    /// <summary>
    /// List with permission summary: counts, "not assigned to anyone" (AC-31, any active state, REQ Q8) and the number of
    /// permissions no longer on Viindoo (D11). <c>viindooAvailable: false</c> → orphan counts are null (AC-43).
    /// </summary>
    [HttpGet("api")]
    public async Task<IActionResult> GetAll()
    {
        var tools = await db.Tools.AsNoTracking()
            .OrderBy(t => t.GroupName).ThenBy(t => t.SortOrder).ThenBy(t => t.Name)
            .Select(t => new ToolDto(t.Id, t.Name, t.NameEn, t.Url, t.Icon, t.Color, t.GroupName, t.GroupNameEn, t.SortOrder, t.IsActive, t.IsPublic, t.UpdatedAt, t.UpdatedBy))
            .ToListAsync();
        var access = (await db.ToolAccess.AsNoTracking().ToListAsync()).ToLookup(a => a.ToolId);
        var (emps, depts) = (await employees.GetAsync(), await departments.GetAsync());

        var data = tools.Select(t =>
        {
            var marked = AccessCheck.Mark(access[t.Id], emps, depts);
            return new
            {
                t.Id,
                t.Name,
                t.NameEn,
                t.Url,
                t.Icon,
                t.Color,
                t.GroupName,
                t.GroupNameEn,
                t.SortOrder,
                t.IsActive,
                t.IsPublic,
                t.UpdatedAt,
                t.UpdatedBy,
                departmentCount = marked.Count(m => m.Kind == ToolAccessKinds.Department),
                employeeCount = marked.Count(m => m.Kind == ToolAccessKinds.Employee),
                unassigned = !t.IsPublic && marked.Count == 0,
                orphanCount = AccessCheck.CountOrphans(marked),
            };
        });
        return Json(new { success = true, data, viindooAvailable = emps.Available && depts.Available });
    }

    [HttpGet("api/{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var data = await db.Tools.AsNoTracking().Where(t => t.Id == id)
            .Select(t => new ToolDto(t.Id, t.Name, t.NameEn, t.Url, t.Icon, t.Color, t.GroupName, t.GroupNameEn, t.SortOrder, t.IsActive, t.IsPublic, t.UpdatedAt, t.UpdatedBy))
            .FirstOrDefaultAsync();
        return data == null ? Json(new { success = false, error = l[NotFoundMessage].Value }) : Json(new { success = true, data });
    }

    [HttpPost("api"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([FromBody] ToolRequest? req, [FromQuery] int? copyFrom = null)
    {
        // Wrong JSON types (e.g. sortOrder: "abc") bind to null: say so instead of "name is required" (review T-107 #1).
        if (!ModelState.IsValid)
            return Json(new { success = false, error = l[BadBodyMessage].Value });
        var (values, error) = (req ?? new ToolRequest()).Validate();
        if (values == null)
            return Json(new { success = false, error = error!.Text(l) });

        // Duplicate (copyFrom): the new tool also takes the source's public flag and grants, in the same SaveChanges.
        Tool? source = null;
        if (copyFrom is int sourceId)
        {
            source = await db.Tools.Include(t => t.Access).AsNoTracking().FirstOrDefaultAsync(t => t.Id == sourceId);
            if (source == null)
                return Json(new { success = false, error = l[NotFoundMessage].Value });
        }

        var tool = new Tool();
        Apply(tool, values);
        tool.CreatedAt = tool.UpdatedAt;
        if (source != null)
        {
            tool.IsPublic = source.IsPublic;
            foreach (var a in source.Access)
                tool.Access.Add(new ToolAccess { Kind = a.Kind, Value = a.Value, Label = a.Label, CreatedAt = tool.UpdatedAt, CreatedBy = tool.UpdatedBy ?? "" });
        }
        db.Tools.Add(tool);
        await db.SaveChangesAsync();
        return Json(new { success = true, id = tool.Id, message = l["Tools.Msg.Created"].Value });
    }

    [HttpPost("api/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(int id, [FromBody] ToolRequest? req)
    {
        if (!ModelState.IsValid)
            return Json(new { success = false, error = l[BadBodyMessage].Value });
        var tool = await db.Tools.FirstOrDefaultAsync(t => t.Id == id);
        if (tool == null)
            return Json(new { success = false, error = l[NotFoundMessage].Value });
        var (values, error) = (req ?? new ToolRequest()).Validate();
        if (values == null)
            return Json(new { success = false, error = error!.Text(l) });

        // Turning a tool off keeps its data and permissions (AC-24).
        Apply(tool, values);
        await db.SaveChangesAsync();
        return Json(new { success = true, id = tool.Id, message = l["Tools.Msg.Saved"].Value });
    }

    /// <summary>Deletes the tool and, by cascade, its permissions (AC-25). The page confirms with SweetAlert2 first.</summary>
    [HttpPost("api/{id:int}/delete"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var tool = await db.Tools.FirstOrDefaultAsync(t => t.Id == id);
        if (tool == null)
            return Json(new { success = false, error = l[NotFoundMessage].Value });
        db.Tools.Remove(tool);
        await db.SaveChangesAsync();
        return Json(new { success = true, message = l["Tools.Msg.Deleted"].Value });
    }

    /// <summary>Permissions of one tool with D11 marks (orphan true / false / null).</summary>
    [HttpGet("api/{id:int}/access")]
    public async Task<IActionResult> GetAccess(int id)
    {
        var tool = await db.Tools.AsNoTracking().Include(t => t.Access).FirstOrDefaultAsync(t => t.Id == id);
        if (tool == null)
            return Json(new { success = false, error = l[NotFoundMessage].Value });
        var (emps, depts) = (await employees.GetAsync(), await departments.GetAsync());
        return Json(new
        {
            success = true,
            data = new { tool.Id, tool.Name, tool.IsPublic, items = AccessCheck.Mark(tool.Access, emps, depts) },
            viindooAvailable = emps.Available && depts.Available,
        });
    }

    /// <summary>
    /// Replaces the whole permission set of a tool (public flag + departments + employee codes) in one save.
    /// New codes / departments are checked against Viindoo, existing ones are kept even if orphaned (REQ Q9, AC-32, AC-42).
    /// </summary>
    [HttpPost("api/{id:int}/access"), ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveAccess(int id, [FromBody] ToolAccessRequest? req)
    {
        if (!ModelState.IsValid || req == null)
            return Json(new { success = false, error = l[BadBodyMessage].Value });
        var tool = await db.Tools.Include(t => t.Access).FirstOrDefaultAsync(t => t.Id == id);
        if (tool == null)
            return Json(new { success = false, error = l[NotFoundMessage].Value });

        var (grants, error) = req.Plan(tool.Access, await employees.GetAsync(), await departments.GetAsync());
        if (grants == null)
            return Json(new { success = false, error = error!.Text(l) });

        string by = User.FindFirstValue(AdminAuth.CodeClaim) ?? "";
        var now = HubClock.Now;
        var wanted = grants.Select(g => (g.Kind, g.Value)).ToHashSet();
        db.ToolAccess.RemoveRange(tool.Access.Where(a => !wanted.Contains((a.Kind, a.Value))));
        foreach (var g in grants.Where(g => g.IsNew))
            db.ToolAccess.Add(new ToolAccess { ToolId = tool.Id, Kind = g.Kind, Value = g.Value, Label = g.Label, CreatedAt = now, CreatedBy = by });
        tool.IsPublic = req.IsPublic;
        tool.UpdatedAt = now;
        tool.UpdatedBy = by;
        // One SaveChanges = one transaction: the flag and the whole set change together or not at all.
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Two admins adding the same new grant at once hit the unique (ToolId, Kind, Value) index: nothing was saved
            // (review T-108 #2). Tell the admin to reload instead of failing with a 500.
            return Json(new { success = false, error = l[ConcurrentAccessMessage].Value });
        }
        return Json(new { success = true, message = l["Access.Msg.Saved"].Value });
    }

    void Apply(Tool tool, ToolRequest.Values v)
    {
        tool.Name = v.Name;
        tool.NameEn = v.NameEn;
        tool.Url = v.Url;
        tool.Icon = v.Icon;
        tool.Color = v.Color;
        tool.GroupName = v.GroupName;
        tool.GroupNameEn = v.GroupNameEn;
        tool.SortOrder = v.SortOrder;
        tool.IsActive = v.IsActive;
        tool.UpdatedAt = HubClock.Now;
        tool.UpdatedBy = User.FindFirstValue(AdminAuth.CodeClaim);
    }
}

public sealed record ToolDto(int Id, string Name, string? NameEn, string Url, string Icon, string Color, string? GroupName, string? GroupNameEn, int SortOrder,
    bool IsActive, bool IsPublic, DateTime UpdatedAt, string? UpdatedBy);
