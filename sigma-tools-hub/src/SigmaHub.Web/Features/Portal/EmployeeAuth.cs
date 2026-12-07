using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using SigmaHub.Web.Data;
using SigmaHub.Web.Features.Viindoo;

namespace SigmaHub.Web.Features.Portal;

/// <summary>What the employee typed. Future: add Password (ADR-005).</summary>
public sealed record EmployeeCredentials(string? Code);

/// <summary>Result of <see cref="EmployeeAuth.SignInAsync"/>. Future: WrongPassword.</summary>
public enum EmployeeSignInStatus { Ok, InvalidFormat, NotFound, ViindooUnavailable, Throttled }

public sealed record CurrentEmployee(string Code, string Name, int? DepartmentId, string? DepartmentName);

/// <summary>
/// State of the employee session for one request.
/// <see cref="ViindooAvailable"/> = false: a cookie exists but Viindoo could not be read, so the employee is treated as
/// anonymous and the cookie is kept (D2). <see cref="Revoked"/> = true: the code is no longer active on Viindoo (D11),
/// so the cookie was removed.
/// </summary>
public sealed record EmployeeState(CurrentEmployee? Employee, bool ViindooAvailable, bool Revoked)
{
    public static EmployeeState Anonymous { get; } = new(null, true, false);
}

/// <summary>
/// THE single place that knows how an employee is identified (ADR-005). Nothing else reads HubEmployee claims, signs in
/// with that scheme, or asks EmployeeDirectory "who is this". Session rules (D1, ADR-002): cookie slides 10 minutes from
/// the last request (AC-14 b), is persistent so reopening the browser keeps it (AC-14), and has a hard 12 hour cap from
/// sign-in (AC-14 a). Code entry is throttled per client IP (D18, PM-6: X-Forwarded-For is not trusted).
/// </summary>
public sealed class EmployeeAuth(EmployeeDirectory directory, LoginThrottle throttle, IHttpContextAccessor http)
{
    public const string Scheme = "HubEmployee";
    public static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan MaxSession = TimeSpan.FromHours(12);

    const string CodeClaim = "code";
    const string SignInAtClaim = "signin_at";

    HttpContext Http => http.HttpContext ?? throw new InvalidOperationException("EmployeeAuth needs an HTTP request.");

    /// <summary>
    /// "0902", "svn 0902", "SVN0902" → "SVN0902". Anything else (letters in the digits, 3 or 5 digits, other prefix) → null.
    /// </summary>
    public static string? NormalizeCode(string? input)
    {
        if (input == null)
            return null;
        string s = new string(input.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
        if (s.StartsWith("SVN", StringComparison.Ordinal))
            s = s[3..];
        return s.Length == 4 && s.All(char.IsAsciiDigit) ? "SVN" + s : null;
    }

    /// <summary>Cookie options for the HubEmployee scheme (called from Program.cs).</summary>
    public static void ConfigureCookie(CookieAuthenticationOptions o)
    {
        o.Cookie.Name = Scheme;
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.ExpireTimeSpan = IdleTimeout;
        o.SlidingExpiration = true;
        o.TimeProvider = HubClock.TimeProvider;
        o.Events.OnValidatePrincipal = async ctx =>
        {
            if (ParseSignInAt(ctx.Principal) is not { } signInAt || HubClock.UtcNow - signInAt > MaxSession)
            {
                ctx.RejectPrincipal();
                await ctx.HttpContext.SignOutAsync(Scheme);
                return;
            }
            // Re-issue on every authenticated request (not only past half-life), so expiry is exactly
            // "10 minutes after the last request" (AC-14 b).
            ctx.ShouldRenew = true;
        };
        // Nothing challenges this scheme; never redirect anywhere.
        o.Events.OnRedirectToLogin = ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
    }

    public async Task<EmployeeSignInStatus> SignInAsync(EmployeeCredentials input)
    {
        var status = await VerifyAsync(input);
        if (status.Status != EmployeeSignInStatus.Ok)
        {
            // Shared machines: a failed attempt must never leave the previous person identified.
            await SignOutAsync();
            return status.Status;
        }

        var identity = new ClaimsIdentity(
        [
            new Claim(CodeClaim, status.Code!),
            new Claim(SignInAtClaim, HubClock.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
        ], Scheme, CodeClaim, null);
        await Http.SignInAsync(Scheme, new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = true });
        return EmployeeSignInStatus.Ok;
    }

    async Task<(EmployeeSignInStatus Status, string? Code)> VerifyAsync(EmployeeCredentials input)
    {
        string? code = NormalizeCode(input.Code);
        if (code == null)
            return (EmployeeSignInStatus.InvalidFormat, null);
        string key = ThrottleKey();
        if (throttle.IsLocked(key))
            return (EmployeeSignInStatus.Throttled, null);
        var (employee, available) = await directory.FindAsync(code);
        if (!available)
            return (EmployeeSignInStatus.ViindooUnavailable, null);
        if (employee == null)
        {
            throttle.RecordFailure(key, ThrottlePolicy.Enter);
            return (EmployeeSignInStatus.NotFound, null);
        }
        return (EmployeeSignInStatus.Ok, code);
    }

    public Task SignOutAsync() => Http.SignOutAsync(Scheme);

    /// <summary>Current employee, re-checked against Viindoo (cache) on every call (ADR-002).</summary>
    public async Task<EmployeeState> GetCurrentAsync()
    {
        if (await CodeFromCookieAsync() is not string code)
            return EmployeeState.Anonymous;
        var (employee, available) = await directory.FindAsync(code);
        if (!available)
            return new EmployeeState(null, false, false);
        if (employee == null)
        {
            await SignOutAsync();
            return new EmployeeState(null, true, true);
        }
        return new EmployeeState(new CurrentEmployee(employee.Code, employee.Name, employee.DepartmentId, employee.DepartmentName), true, false);
    }

    /// <summary>Keeps the session sliding while the user works in the page (ADR-002 /touch). False when there is no session.</summary>
    public async Task<bool> TouchAsync() => await CodeFromCookieAsync() != null;

    async Task<string?> CodeFromCookieAsync()
    {
        var result = await Http.AuthenticateAsync(Scheme);
        return result.Succeeded ? result.Principal.FindFirstValue(CodeClaim) : null;
    }

    // PM-6: direct connection IP only.
    string ThrottleKey() => "enter:" + (Http.Connection.RemoteIpAddress?.ToString() ?? "unknown");

    static DateTimeOffset? ParseSignInAt(ClaimsPrincipal? principal) =>
        long.TryParse(principal?.FindFirstValue(SignInAtClaim), NumberStyles.None, CultureInfo.InvariantCulture, out long seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;
}
