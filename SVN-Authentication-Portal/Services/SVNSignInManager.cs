using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Newtonsoft.Json;
using SVN_Authentication_Portal.Models;
using SVN_Authentication_Portal.Utilities;
using SVNShareLib.Response;
using SVNShareLib.Utils;
using System.Security.Claims;

namespace SVN_Authentication_Portal.Services
{
    public class SVNSignInManager
    {
        private const string SessionJwtKey = "JwtData";
        private const string SessionActiveAppKey = "ActiveAppContext";

        private readonly IHttpContextAccessor _contextAccessor;

        public SVNSignInManager(IHttpContextAccessor contextAccessor)
        {
            _contextAccessor = contextAccessor;
        }

        private HttpContext? HttpContext => _contextAccessor.HttpContext;

        public bool IsSignedIn()
        {
            var ctx = HttpContext;
            if (ctx == null) return false;
            var jwtData = ctx.Session.GetObject<JwtData>(SessionJwtKey);
            return jwtData != null && ctx.User.Identity?.IsAuthenticated == true;
        }

        public ActiveAppContext? GetActiveAppContext()
        {
            return HttpContext?.Session.GetObject<ActiveAppContext>(SessionActiveAppKey);
        }

        public void SetActiveAppContext(ActiveAppContext activeApp)
        {
            HttpContext?.Session.SetObject(SessionActiveAppKey, activeApp);
        }

        public JwtData? GetJwtData()
        {
            return HttpContext?.Session.GetObject<JwtData>(SessionJwtKey);
        }

        public async Task SignInAsync(SVNUserInfo userInfo, ActiveAppContext activeApp)
        {
            var ctx = HttpContext ?? throw new InvalidOperationException("HttpContext is not available.");
            var jwtData = userInfo.LoginInfo.JwtData;

            var claims = new JwtClientUtil().GetClaims(jwtData.AccessToken);
            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);

            var authProperties = new AuthenticationProperties
            {
                IsPersistent = userInfo.KeepLogined,
                ExpiresUtc = DateTimeOffset.UtcNow.AddHours(8)
            };

            ctx.Session.SetObject(SessionJwtKey, jwtData);
            ctx.Session.SetObject(SessionActiveAppKey, activeApp);

            await ctx.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                authProperties);
        }

        public async Task SignOutAsync()
        {
            var ctx = HttpContext;
            if (ctx == null) return;

            ctx.Session.Remove(SessionJwtKey);
            ctx.Session.Remove(SessionActiveAppKey);
            ctx.Session.Clear();

            await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }

        public string GetClaim(string claimType)
        {
            var ctx = HttpContext;
            if (ctx?.User?.Claims == null) return string.Empty;
            return ctx.User.Claims
                .FirstOrDefault(x => x.Type.Equals(claimType, StringComparison.OrdinalIgnoreCase))
                ?.Value ?? string.Empty;
        }

        public string GetUserName() => GetClaim("username");
        public string GetFullName() => GetClaim("fullname");
        public string GetUserEmail() => GetClaim("email");
        public string GetUserID() => GetClaim("id");
        public string GetUserRole() => GetClaim("roles");

        public bool HasPermission(string strRoles)
        {
            if (string.IsNullOrWhiteSpace(strRoles) || !strRoles.Contains(';')) return false;
            var parts = strRoles.Split(';');
            var objectName = parts[0].Trim().ToLowerInvariant();
            var requiredRights = parts[1].Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(r => r.Trim().ToLowerInvariant())
                .ToHashSet();

            var userRights = GetUserObjectRights(objectName);
            return userRights.Any(r => requiredRights.Contains(r.ToLowerInvariant()));
        }

        private List<string> GetUserObjectRights(string objectName)
        {
            var raw = GetClaim("objectrights");
            if (string.IsNullOrWhiteSpace(raw)) return new List<string>();
            try
            {
                var map = JsonConvert.DeserializeObject<Dictionary<string, List<string>>>(raw);
                if (map != null && map.TryGetValue(objectName, out var rights))
                {
                    return rights;
                }
            }
            catch
            {
                // ignore malformed claim
            }
            return new List<string>();
        }
    }
}
