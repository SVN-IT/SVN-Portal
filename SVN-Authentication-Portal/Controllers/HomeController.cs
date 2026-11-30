using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SVN_Authentication_Portal.Configurations;
using SVN_Authentication_Portal.Models;
using SVN_Authentication_Portal.Services;

namespace SVN_Authentication_Portal.Controllers
{
    [Authorize]
    public class HomeController : Controller
    {
        private readonly AuthorizationApiClient _apiClient;
        private readonly SVNSignInManager _signInManager;
        private readonly AccountService _accountService;
        private readonly AppConfig _appConfig;

        public HomeController(
            AuthorizationApiClient apiClient,
            SVNSignInManager signInManager,
            AccountService accountService,
            AppConfig appConfig)
        {
            _apiClient = apiClient;
            _signInManager = signInManager;
            _accountService = accountService;
            _appConfig = appConfig;
        }

        public async Task<IActionResult> Index()
        {
            var activeApp = _signInManager.GetActiveAppContext();
            if (activeApp == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var appsRes = await _apiClient.GetApplicationsAsync();
            var compAppsRes = await _apiClient.GetCompanyApplicationsAsync();

            ViewBag.ActiveApp = activeApp;
            ViewBag.TotalApps = appsRes.Data?.Count ?? 0;

            if (activeApp.CompanyAppID > 0)
            {
                var objectsRes = await _apiClient.GetAppObjectsAsync(activeApp.CompanyAppID);
                var rolesRes = await _apiClient.GetAppRolesAsync(activeApp.CompanyAppID);
                var usersRes = await _apiClient.GetAppUsersAsync(activeApp.CompanyAppID);

                ViewBag.TotalObjects = objectsRes.Data?.Count ?? 0;
                ViewBag.TotalRoles = rolesRes.Data?.Count ?? 0;
                ViewBag.TotalUsers = usersRes.Data?.Count(u => !u.IsDeleted) ?? 0;
            }
            else
            {
                ViewBag.TotalObjects = 0;
                ViewBag.TotalRoles = 0;
                ViewBag.TotalUsers = 0;
            }

            ViewBag.Applications = appsRes.Data ?? new List<ApplicationDto>();
            ViewBag.CompanyApplications = compAppsRes.Data ?? new List<CompanyApplicationDto>();

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SwitchApp(int appId, string? returnUrl = null)
        {
            var appsRes = await _apiClient.GetApplicationsAsync();
            var compAppsRes = await _apiClient.GetCompanyApplicationsAsync();

            var app = appsRes.Data?.FirstOrDefault(a => a.ID == appId);
            if (app == null)
            {
                TempData["Error"] = "Không tìm thấy ứng dụng được chọn.";
                return RedirectToAction("Index");
            }

            var companyId = _signInManager.GetActiveAppContext()?.CompanyID ?? _appConfig.CompanyID;
            var compApp = compAppsRes.Data?.FirstOrDefault(c => c.CompanyID == companyId && c.AppID == appId);
            var currentUserName = _signInManager.GetUserName();

            bool hasUserInTargetApp = false;
            if (compApp != null && !string.IsNullOrWhiteSpace(currentUserName))
            {
                var targetUsersRes = await _apiClient.GetAppUsersAsync(compApp.ID);
                hasUserInTargetApp = targetUsersRes.OK && targetUsersRes.Data != null &&
                    targetUsersRes.Data.Any(u => !u.IsDeleted &&
                        u.UserName.Equals(currentUserName, StringComparison.OrdinalIgnoreCase));
            }

            if (!hasUserInTargetApp)
            {
                await _accountService.LogoutAsync();
                TempData["Error"] = $"Tài khoản \"{currentUserName}\" không tồn tại hoặc không có quyền truy cập ứng dụng \"{app.Name}\". Vui lòng đăng nhập lại.";
                return RedirectToAction("Login", "Account", new { appId = app.ID });
            }

            _signInManager.SetActiveAppContext(new ActiveAppContext
            {
                AppID = app.ID,
                CompanyID = companyId,
                CompanyAppID = compApp!.ID,
                AppNumber = app.Number,
                AppName = app.Name
            });

            TempData["Success"] = $"Đã chuyển sang ứng dụng: {app.Name}";

            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                return Redirect(returnUrl);
            }
            return RedirectToAction("Index");
        }

        [AllowAnonymous]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
