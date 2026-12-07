using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using SigmaHub.Web.Data;
using SigmaHub.Web.Shared;

namespace SigmaHub.Web.Features.Culture;

/// <summary>
/// Language switch (ADR-006). POST + antiforgery so a link or an embedded image cannot flip someone's language; only
/// whitelisted cultures; redirects only to local URLs.
/// </summary>
[AllowAnonymous]
public sealed class CultureController : Controller
{
    [HttpPost("culture")]
    [ValidateAntiForgeryToken]
    public IActionResult Set(string? culture, string? returnUrl)
    {
        if (!HubCulture.IsSupported(culture))
            return BadRequest();

        string path = Request.PathBase.HasValue ? Request.PathBase.Value! : "/";
        Response.Cookies.Append(CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(culture!)),
            new CookieOptions
            {
                Expires = HubClock.UtcNow.AddYears(1),
                Path = path,
                SameSite = SameSiteMode.Lax,
                HttpOnly = true,
                Secure = Request.IsHttps,
                IsEssential = true,
            });
        return LocalRedirect(!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : "~/");
    }
}
