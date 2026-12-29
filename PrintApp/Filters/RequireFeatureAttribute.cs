using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using PrintApp.Services;

namespace PrintApp.Filters;

// Gate 1 action theo FeatureKey (xem Models/SakuraRolePermission.cs) — thay cho
// [Authorize(Roles = "...")] cứng, để Admin có thể chỉnh Role nào dùng được chức năng nào ngay
// trên UI (/admin/permissions) mà không cần sửa code/deploy lại. Quyền đọc qua
// RolePermissionService (có cache). Role "Admin" luôn được phép (hardcode trong service).
//
// PHẢI đứng SAU [Authorize] (đảm bảo đã đăng nhập) — nếu chưa đăng nhập, AuthorizeFilter đã chặn
// từ trước, filter này không cần tự kiểm tra IsAuthenticated (bỏ qua nếu chưa có Role claim).
public class RequireFeatureAttribute : Attribute, IAsyncAuthorizationFilter
{
    private readonly string _featureKey;

    public RequireFeatureAttribute(string featureKey)
    {
        _featureKey = featureKey;
    }

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var user = context.HttpContext.User;
        if (user.Identity?.IsAuthenticated != true) return; // để [Authorize] xử lý, không phải việc của filter này

        string role = user.FindFirst(ClaimTypes.Role)?.Value ?? "";
        var permissions = context.HttpContext.RequestServices.GetRequiredService<RolePermissionService>();

        bool allowed = await permissions.IsAllowedAsync(role, _featureKey);
        if (allowed) return;

        bool isApi = context.HttpContext.Request.Path.StartsWithSegments("/api");
        if (isApi)
        {
            context.Result = new ObjectResult(new
            {
                ok = false,
                error = "Tài khoản của bạn không có quyền sử dụng chức năng này.",
                errorCode = "common.forbidden"
            })
            { StatusCode = StatusCodes.Status403Forbidden };
        }
        else
        {
            context.Result = new RedirectResult("~/account/denied");
        }
    }
}
