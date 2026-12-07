using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using SigmaHub.Web.Data;
using SigmaHub.Web.Shared;

namespace SigmaHub.Web.Features.Portal;

/// <summary>
/// Main page (ADR-002): one page at "/", code entry and "change person" post back and redirect to "/" (PRG).
/// Identification goes only through <see cref="EmployeeAuth"/> (ADR-005); which tools show is <see cref="ToolVisibility"/>.
/// Texts come from the shared resx in the visitor's language (ADR-006); TempData carries resource keys, not text.
/// </summary>
public sealed class PortalController(EmployeeAuth auth, HubDbContext db, IStringLocalizer<SharedResource> l) : Controller
{
    // TempData keys (one request lifetime, survive the PRG redirect). Values are resource keys.
    const string EnterErrorKey = "EnterError";
    const string EnterDigitsKey = "EnterDigits";
    const string NoticeKey = "PortalNotice";

    // Resource keys of the portal messages (tests read the texts from the resx).
    public const string NotFoundMessage = "Portal.Err.NotFound";
    public const string InvalidFormatMessage = "Portal.Err.Format";
    public const string ViindooUnavailableMessage = "Portal.Err.Viindoo";
    public const string ThrottledMessage = "Portal.Err.Throttled";
    public const string RevokedMessage = "Portal.Notice.Revoked";
    public const string IdleMessage = "Portal.Notice.Idle";

    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var state = await auth.GetCurrentAsync();
        bool english = HubCulture.IsEnglish;
        return View(new PortalViewModel
        {
            Employee = state.Employee,
            Groups = await ToolVisibility.GetGroupsAsync(db, state.Employee, english, l["Group.Other"].Value),
            English = english,
            ViindooWarning = state.ViindooAvailable ? null : l[ViindooUnavailableMessage].Value,
            Notice = Text(state.Revoked ? RevokedMessage : TempData[NoticeKey] as string),
            EnterError = Text(TempData[EnterErrorKey] as string),
            Digits = TempData[EnterDigitsKey] as string,
            IdleSeconds = (int)EmployeeAuth.IdleTimeout.TotalSeconds,
        });
    }

    [HttpPost("enter")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Enter(string? digits)
    {
        var status = await auth.SignInAsync(new EmployeeCredentials(digits));
        string? error = status switch
        {
            EmployeeSignInStatus.Ok => null,
            EmployeeSignInStatus.InvalidFormat => InvalidFormatMessage,
            EmployeeSignInStatus.NotFound => NotFoundMessage,
            EmployeeSignInStatus.ViindooUnavailable => ViindooUnavailableMessage,
            EmployeeSignInStatus.Throttled => ThrottledMessage,
            _ => throw new InvalidOperationException($"Unhandled status {status}"),
        };
        if (error != null)
        {
            TempData[EnterErrorKey] = error;
            // Only echo back what fits the input (4 chars), never arbitrary text.
            TempData[EnterDigitsKey] = digits is { Length: <= 4 } ? digits : null;
        }
        return LocalRedirect("~/");
    }

    /// <summary>"Change person" and the client idle timer (idle=true, AC-13). XHR callers get 204 instead of a redirect.</summary>
    [HttpPost("leave")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Leave(bool idle = false)
    {
        await auth.SignOutAsync();
        if (idle)
            TempData[NoticeKey] = IdleMessage;
        return IsXhr() ? NoContent() : LocalRedirect("~/");
    }

    /// <summary>Slides the session while the user is active client-side (ADR-002). 401 tells other tabs the session is gone (PM-2).</summary>
    [HttpPost("touch")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Touch() => await auth.TouchAsync() ? NoContent() : Unauthorized();

    // Only known message keys are translated; anything else in TempData is ignored.
    string? Text(string? key) => key is NotFoundMessage or InvalidFormatMessage or ViindooUnavailableMessage
        or ThrottledMessage or RevokedMessage or IdleMessage ? l[key].Value : null;

    bool IsXhr() => Request.Headers.XRequestedWith == "XMLHttpRequest";
}
