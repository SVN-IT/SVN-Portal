using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;

namespace SigmaHub.Web.Features.Signage;

/// <summary>
/// REQ-002 AC-28/29: the screen pages and media files need no login but answer 403 outside <c>Signage:AllowedNetworks</c>.
/// A signed-in admin passes anywhere (previews from the admin pages).
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class SignageNetworkAttribute : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        if (http.User.Identity?.IsAuthenticated == true)
            return;
        var options = http.RequestServices.GetRequiredService<IOptionsMonitor<SignageOptions>>().CurrentValue;
        if (!options.IsAllowed(http.Connection.RemoteIpAddress))
            context.Result = new StatusCodeResult(StatusCodes.Status403Forbidden);
    }
}
