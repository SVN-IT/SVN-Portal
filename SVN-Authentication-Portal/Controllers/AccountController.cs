using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SVN_Authentication_Portal.Configurations;
using SVN_Authentication_Portal.Models;
using SVN_Authentication_Portal.Services;

namespace SVN_Authentication_Portal.Controllers
{
    public class AccountController : Controller
    {
        private readonly SVNSignInManager _signInManager;
        private readonly AccountService _accountService;
        private readonly AuthorizationApiClient _apiClient;
        private readonly AppConfig _appConfig;

        public AccountController(
            SVNSignInManager signInManager,
            AccountService accountService,
            AuthorizationApiClient apiClient,
            AppConfig appConfig)
        {
            _signInManager = signInManager;
            _accountService = accountService;
            _apiClient = apiClient;
            _appConfig = appConfig;
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> Login(int? appId = null, string? returnUrl = null)
        {
            if (_signInManager.IsSignedIn())
            {
                return RedirectToAction("Index", "Home");
            }

            ViewData["ReturnUrl"] = returnUrl;
            var model = new LoginViewModel
            {
                AppID = appId.HasValue && appId.Value > 0 ? appId.Value : _appConfig.AppID,
                CompanyID = _appConfig.CompanyID
            };

            await LoadApplicationsAsync(model);
            return View(model);
        }

        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
        {
            ViewData["ReturnUrl"] = returnUrl;
            if (!ModelState.IsValid)
            {
                await LoadApplicationsAsync(model);
                return View(model);
            }

            var (ok, message) = await _accountService.LoginAsync(model);
            if (ok)
            {
                if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
                {
                    return Redirect(returnUrl);
                }
                return RedirectToAction("Index", "Home");
            }

            ModelState.AddModelError(string.Empty, message);
            await LoadApplicationsAsync(model);
            return View(model);
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await _accountService.LogoutAsync();
            return RedirectToAction("Login", "Account");
        }

        private async Task LoadApplicationsAsync(LoginViewModel model)
        {
            var appsRes = await _apiClient.GetApplicationsAsync();
            if (appsRes.OK && appsRes.Data != null)
            {
                model.Applications = appsRes.Data.OrderBy(a => a.ID).ToList();
                if (model.AppID <= 0 && model.Applications.Count > 0)
                {
                    model.AppID = model.Applications[0].ID;
                }
            }
            else
            {
                ViewBag.ApiError = appsRes.Message ?? "Không thể tải danh sách ứng dụng từ AuthorizationApiService.";
            }
        }
    }
}
