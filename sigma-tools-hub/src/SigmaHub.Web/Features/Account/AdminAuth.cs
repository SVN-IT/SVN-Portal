using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SigmaHub.Web.Data;
using SigmaHub.Web.Features.Admins;
using SigmaHub.Web.Features.Portal;
using SigmaHub.Web.Features.Viindoo;

namespace SigmaHub.Web.Features.Account;

public enum AdminSignInStatus { Ok, Invalid, Throttled }

public enum ChangePasswordStatus { Ok, NotAllowed, WrongCurrent, TooShort, Throttled }

/// <summary>
/// Admin authentication (ADR-004): super admins from config (plain password, fixed-time compare, config wins over the DB,
/// AC-39), other admins from Hub_Admin (PasswordHasher, PBKDF2). DB admins must still be active on Viindoo when Viindoo
/// can be read (AC-46); when it cannot, the password alone is enough (AC-47). Super admins never depend on Viindoo (AC-48).
/// Wrong attempts are throttled per (IP, code): 5 failures lock for 5 minutes (D18, AC-19; PM-6: direct IP only).
/// </summary>
public sealed class AdminAuth(
    HubDbContext db,
    IOptionsMonitor<SuperAdminOptions> superAdmins,
    IPasswordHasher<HubAdmin> hasher,
    EmployeeDirectory directory,
    LoginThrottle throttle,
    IHttpContextAccessor http)
{
    public const string Scheme = "HubAdmin";
    public const int MinPasswordLength = 8;
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(8);

    /// <summary>Admin login (D18): 5 wrong attempts per (IP, code) within 15 minutes lock for 5 minutes.</summary>
    public static readonly ThrottlePolicy Policy = new(5, TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(5));

    const string InvalidCodeKey = "invalid";

    public const string CodeClaim = "code";
    public const string NameClaim = "name";
    public const string SuperClaim = "is_super";
    public const string StampClaim = "stamp";

    // Verified against when the code has no DB row, so "unknown code" and "wrong password" take about the same time.
    static readonly string DummyHash = new PasswordHasher<HubAdmin>().HashPassword(new HubAdmin(), "not-a-real-password");

    HttpContext Http => http.HttpContext ?? throw new InvalidOperationException("AdminAuth needs an HTTP request.");

    public static void ConfigureCookie(CookieAuthenticationOptions o)
    {
        o.Cookie.Name = Scheme;
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        // Relative to PathBase, so the hub also works under an IIS sub-path.
        o.LoginPath = "/admin/account/login";
        o.AccessDeniedPath = "/admin/account/login";
        o.ExpireTimeSpan = SessionLifetime;
        o.SlidingExpiration = true;
        o.TimeProvider = HubClock.TimeProvider;
        // fetch() calls (X-Requested-With) get a 401 so the page script can send the user to the login page.
        o.Events.OnRedirectToLogin = ctx =>
        {
            if (ctx.Request.Headers.XRequestedWith == "XMLHttpRequest")
                ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            else
                ctx.Response.Redirect(ctx.RedirectUri);
            return Task.CompletedTask;
        };
        // Deleted admin, removed super admin or changed password: the session dies on the next request (AC-34).
        o.Events.OnValidatePrincipal = async ctx =>
        {
            var auth = ctx.HttpContext.RequestServices.GetRequiredService<AdminAuth>();
            if (!await auth.IsStillValidAsync(ctx.Principal))
            {
                ctx.RejectPrincipal();
                await ctx.HttpContext.SignOutAsync(Scheme);
            }
        };
    }

    public async Task<AdminSignInStatus> SignInAsync(string? employeeCode, string? password)
    {
        string? code = EmployeeAuth.NormalizeCode(employeeCode);
        // Malformed codes share one key per IP, so typed garbage cannot grow the throttle cache (review T-106 finding 5).
        string key = ThrottleKey(code ?? InvalidCodeKey);
        if (throttle.IsLocked(key))
            return AdminSignInStatus.Throttled;

        var identity = code == null ? null : await VerifyAsync(code, password ?? "");
        if (identity == null)
        {
            throttle.RecordFailure(key, Policy);
            return AdminSignInStatus.Invalid;
        }

        throttle.Reset(key);
        await Http.SignInAsync(Scheme, new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = false });
        return AdminSignInStatus.Ok;
    }

    public Task SignOutAsync() => Http.SignOutAsync(Scheme);

    async Task<ClaimsIdentity?> VerifyAsync(string code, string password)
    {
        // AC-39: a code declared in config only ever uses the config password.
        if (superAdmins.CurrentValue.ValidEntries().TryGetValue(code, out string? configured))
        {
            // Also run the PBKDF2 work a DB admin login costs, so response time does not reveal which codes are super
            // admins (review T-106 finding 4). The result is ignored.
            hasher.VerifyHashedPassword(new HubAdmin(), DummyHash, password);
            if (!FixedTimeEquals(password, configured))
                return null;
            var (employee, _) = await directory.FindAsync(code);
            return Identity(code, employee?.Name ?? code, isSuper: true, SuperStamp(configured));
        }

        var admin = await db.Admins.SingleOrDefaultAsync(a => a.EmployeeCode == code);
        var check = hasher.VerifyHashedPassword(admin ?? new HubAdmin(), admin?.PasswordHash ?? DummyHash, password);
        if (admin == null || check == PasswordVerificationResult.Failed)
            return null;

        // G5 / AC-46: no longer active on Viindoo → same "wrong code or password" answer. AC-47: unreadable → allowed.
        var (current, available) = await directory.FindAsync(code);
        if (available && current == null)
            return null;

        if (check == PasswordVerificationResult.SuccessRehashNeeded)
        {
            // Hash upgrade only; the stamp (PasswordChangedAt) stays, so open sessions are not affected.
            admin.PasswordHash = hasher.HashPassword(admin, password);
            await db.SaveChangesAsync();
        }
        return Identity(admin.EmployeeCode, current?.Name ?? admin.Name, isSuper: false, Stamp(admin));
    }

    /// <summary>Session check run on every authenticated request (OnValidatePrincipal).</summary>
    public async Task<bool> IsStillValidAsync(ClaimsPrincipal? principal)
    {
        if (principal?.FindFirstValue(CodeClaim) is not string code)
            return false;
        if (principal.FindFirstValue(SuperClaim) == "true")
        {
            // Removed from config, or its password changed (e.g. leaked): the session dies (review T-106 finding 1).
            return superAdmins.CurrentValue.ValidEntries().TryGetValue(code, out string? configured)
                && SuperStamp(configured) == principal.FindFirstValue(StampClaim);
        }

        var admin = await db.Admins.AsNoTracking().SingleOrDefaultAsync(a => a.EmployeeCode == code);
        if (admin == null || Stamp(admin) != principal.FindFirstValue(StampClaim))
            return false;
        // G5 for open sessions (review T-106 finding 2): no longer active on Viindoo → signed out. Viindoo unreadable →
        // keep the session (same rule as AC-47 at login). Served from the 1 hour cache, so this costs no extra call.
        var (employee, available) = await directory.FindAsync(code);
        return !available || employee != null;
    }

    /// <summary>
    /// DB admin changes their own password (AC-37). Super admins cannot (AC-38). The current session is re-issued with the
    /// new stamp; every other session of this admin is signed out at its next request.
    /// </summary>
    public async Task<ChangePasswordStatus> ChangePasswordAsync(string? currentPassword, string? newPassword)
    {
        var user = Http.User;
        string? code = user.FindFirstValue(CodeClaim);
        if (code == null || user.FindFirstValue(SuperClaim) == "true" || superAdmins.CurrentValue.ValidEntries().ContainsKey(code))
            return ChangePasswordStatus.NotAllowed;
        var admin = await db.Admins.SingleOrDefaultAsync(a => a.EmployeeCode == code);
        if (admin == null)
            return ChangePasswordStatus.NotAllowed;
        // Review T-106 finding 3: someone sitting on an open session must not guess the current password without limit.
        // Same (IP, code) budget as the login form.
        string key = ThrottleKey(code);
        if (throttle.IsLocked(key))
            return ChangePasswordStatus.Throttled;
        if (hasher.VerifyHashedPassword(admin, admin.PasswordHash, currentPassword ?? "") == PasswordVerificationResult.Failed)
        {
            throttle.RecordFailure(key, Policy);
            return ChangePasswordStatus.WrongCurrent;
        }
        if (newPassword == null || newPassword.Length < MinPasswordLength)
            return ChangePasswordStatus.TooShort;

        SetPassword(admin, newPassword);
        await db.SaveChangesAsync();
        await Http.SignInAsync(Scheme, new ClaimsPrincipal(Identity(admin.EmployeeCode, user.FindFirstValue(NameClaim) ?? admin.Name, false, Stamp(admin))),
            new AuthenticationProperties { IsPersistent = false });
        return ChangePasswordStatus.Ok;
    }

    /// <summary>Hashes and stores a password and moves the session stamp (also used by admin management in T-109).</summary>
    public void SetPassword(HubAdmin admin, string password)
    {
        admin.PasswordHash = hasher.HashPassword(admin, password);
        var now = HubClock.Now;
        // The stamp must change even if two changes land on the same tick (frozen clock in tests).
        admin.PasswordChangedAt = now > admin.PasswordChangedAt ? now : admin.PasswordChangedAt.AddTicks(1);
    }

    public static bool IsSuperAdmin(ClaimsPrincipal user) => user.FindFirstValue(SuperClaim) == "true";

    static ClaimsIdentity Identity(string code, string name, bool isSuper, string stamp) => new(
    [
        new Claim(CodeClaim, code),
        new Claim(NameClaim, name),
        new Claim(SuperClaim, isSuper ? "true" : "false"),
        new Claim(StampClaim, stamp),
    ], Scheme, NameClaim, null);

    static string Stamp(HubAdmin admin) => admin.PasswordChangedAt.Ticks.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Super admin stamp: first 16 hex chars of SHA-256 of the config password, so editing the password in config signs out
    /// existing sessions. Only a short digest of the password ends up in the (encrypted) cookie, never the password.
    /// </summary>
    public static string SuperStamp(string configuredPassword) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(configuredPassword)))[..16];

    static bool FixedTimeEquals(string given, string expected) =>
        CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(given)), SHA256.HashData(Encoding.UTF8.GetBytes(expected)));

    string ThrottleKey(string code) => $"admin:{Http.Connection.RemoteIpAddress?.ToString() ?? "unknown"}:{code}";
}
