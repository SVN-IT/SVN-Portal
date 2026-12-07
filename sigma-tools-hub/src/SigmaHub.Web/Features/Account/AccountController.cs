using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace SigmaHub.Web.Features.Account;

/// <summary>Admin sign-in, sign-out and own password change (ADR-004). Logic lives in <see cref="AdminAuth"/>.</summary>
[Route("admin/account")]
public sealed class AccountController(AdminAuth auth, IStringLocalizer<SharedResource> l) : Controller
{
    public const string InvalidMessage = "Account.Err.Invalid";
    public const string ThrottledMessage = "Account.Err.Throttled";

    /// <summary>Admin home. The tool list (T-107) is the landing page.</summary>
    [Authorize]
    [HttpGet("~/admin")]
    public IActionResult Home() => LocalRedirect("~/admin/tools");

    [HttpGet("login")]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
            return LocalRedirect(SafeReturnUrl(returnUrl));
        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(string? employeeCode, string? password, string? returnUrl = null)
    {
        var status = await auth.SignInAsync(employeeCode, password);
        if (status == AdminSignInStatus.Ok)
            return LocalRedirect(SafeReturnUrl(returnUrl));
        return View(new LoginViewModel
        {
            ReturnUrl = returnUrl,
            EmployeeCode = employeeCode,
            Error = l[status == AdminSignInStatus.Throttled ? ThrottledMessage : InvalidMessage],
        });
    }

    [Authorize]
    [HttpPost("logout")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await auth.SignOutAsync();
        return LocalRedirect("~/admin/account/login");
    }

    [Authorize]
    [HttpGet("password")]
    public IActionResult ChangePassword() => View(new ChangePasswordViewModel { IsSuperAdmin = AdminAuth.IsSuperAdmin(User) });

    [Authorize]
    [HttpPost("password")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(string? currentPassword, string? newPassword, string? confirmPassword)
    {
        var model = new ChangePasswordViewModel { IsSuperAdmin = AdminAuth.IsSuperAdmin(User) };
        if (newPassword != confirmPassword)
            return View(model with { Error = l["Account.Err.ConfirmMismatch"] });

        var status = await auth.ChangePasswordAsync(currentPassword, newPassword);
        if (status == ChangePasswordStatus.Ok)
        {
            TempData["Message"] = l["Account.Msg.PasswordChanged"].Value;
            return LocalRedirect("~/admin/account/password");
        }
        return View(model with
        {
            Error = status switch
            {
                ChangePasswordStatus.WrongCurrent => l["Account.Err.WrongCurrent"],
                ChangePasswordStatus.Throttled => l[ThrottledMessage],
                ChangePasswordStatus.TooShort => l["Account.Err.TooShort", AdminAuth.MinPasswordLength],
                _ => l["Account.SuperNote"],
            },
        });
    }

    // Only local paths, so the login form cannot be used as an open redirect.
    string SafeReturnUrl(string? returnUrl) => !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : "~/admin";
}

public sealed record LoginViewModel
{
    public string? ReturnUrl { get; init; }
    public string? EmployeeCode { get; init; }
    public string? Error { get; init; }
}

public sealed record ChangePasswordViewModel
{
    public bool IsSuperAdmin { get; init; }
    public string? Error { get; init; }
}
