using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SVN_Authentication_Portal.Configurations;
using SVN_Authentication_Portal.Models;
using SVN_Authentication_Portal.Services;

namespace SVN_Authentication_Portal.Controllers
{
    [Authorize]
    public class ApplicationsController : Controller
    {
        private readonly AuthorizationApiClient _apiClient;
        private readonly SVNSignInManager _signInManager;
        private readonly AppConfig _appConfig;

        public ApplicationsController(
            AuthorizationApiClient apiClient,
            SVNSignInManager signInManager,
            AppConfig appConfig)
        {
            _apiClient = apiClient;
            _signInManager = signInManager;
            _appConfig = appConfig;
        }

        public async Task<IActionResult> Index()
        {
            var appsRes = await _apiClient.GetApplicationsAsync();
            var compAppsRes = await _apiClient.GetCompanyApplicationsAsync();

            if (!appsRes.OK)
            {
                TempData["Error"] = appsRes.Message ?? "Không thể tải danh sách Applications.";
            }

            ViewBag.CompanyApplications = compAppsRes.Data ?? new List<CompanyApplicationDto>();
            ViewBag.CompanyID = _signInManager.GetActiveAppContext()?.CompanyID ?? _appConfig.CompanyID;
            return View(appsRes.Data ?? new List<ApplicationDto>());
        }

        [HttpGet]
        public IActionResult Create()
        {
            return View(new ApplicationDto());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(ApplicationDto model)
        {
            if (string.IsNullOrWhiteSpace(model.Number) || string.IsNullOrWhiteSpace(model.Name))
            {
                ModelState.AddModelError(string.Empty, "Mã (Number) và Tên (Name) không được để trống.");
                return View(model);
            }

            var res = await _apiClient.CreateApplicationAsync(model);
            if (!res.OK)
            {
                ModelState.AddModelError(string.Empty, res.Message ?? "Tạo Application thất bại.");
                return View(model);
            }

            // Tự động tạo CompanyApplication + Role Admin mặc định + User đang đăng nhập cho App mới
            var appsRes = await _apiClient.GetApplicationsAsync();
            var createdApp = appsRes.Data?.FirstOrDefault(a =>
                a.Number.Equals(model.Number, StringComparison.OrdinalIgnoreCase));

            if (createdApp != null)
            {
                var activeApp = _signInManager.GetActiveAppContext();
                var companyId = activeApp?.CompanyID ?? _appConfig.CompanyID;
                var currentUserName = _signInManager.GetUserName();

                await _apiClient.CreateCompanyApplicationAsync(new CompanyApplicationDto
                {
                    CompanyID = companyId,
                    AppID = createdApp.ID,
                    Description = createdApp.Name,
                    AppKey = string.Empty,
                    CreatedBy = currentUserName,
                    CreatedOn = DateTime.Now,
                    ModifiedBy = currentUserName,
                    ModifiedOn = DateTime.Now
                });

                var compAppsRes = await _apiClient.GetCompanyApplicationsAsync();
                var newCompApp = compAppsRes.Data?.FirstOrDefault(c =>
                    c.CompanyID == companyId && c.AppID == createdApp.ID);

                if (newCompApp != null)
                {
                    await _apiClient.CreateAppRoleAsync(new AppRoleDto
                    {
                        CompanyAppID = newCompApp.ID,
                        Number = "admin",
                        Name = "Admin",
                        Description = "Default Administrator Role",
                        IsStoreAdmin = true,
                        CreatedBy = currentUserName,
                        CreatedOn = DateTime.Now,
                        ModifiedBy = currentUserName,
                        ModifiedOn = DateTime.Now
                    });

                    var adminRoleRes = await _apiClient.GetAppRoleByNumberAsync(newCompApp.ID, "admin");
                    if (adminRoleRes.OK && adminRoleRes.Data != null && !string.IsNullOrWhiteSpace(currentUserName))
                    {
                        AppUserDto? sourceUser = null;
                        if (activeApp != null && activeApp.CompanyAppID > 0)
                        {
                            var currentUsersRes = await _apiClient.GetAppUsersAsync(activeApp.CompanyAppID);
                            sourceUser = currentUsersRes.Data?.FirstOrDefault(u =>
                                !u.IsDeleted && u.UserName.Equals(currentUserName, StringComparison.OrdinalIgnoreCase));
                        }

                        await _apiClient.CreateAppUserAsync(new AppUserDto
                        {
                            UserName = sourceUser?.UserName ?? currentUserName,
                            UserType = sourceUser?.UserType ?? "UserID",
                            FullName = sourceUser?.FullName ?? _signInManager.GetFullName(),
                            Pwd = sourceUser?.Pwd ?? string.Empty,
                            PwdKey = sourceUser?.PwdKey ?? string.Empty,
                            CompanyAppID = newCompApp.ID,
                            AppID = createdApp.ID,
                            Email = sourceUser?.Email ?? _signInManager.GetUserEmail(),
                            Mobile = sourceUser?.Mobile,
                            IsDeleted = false,
                            RoleID = adminRoleRes.Data.ID,
                            IsManager = sourceUser?.IsManager ?? true,
                            Department = sourceUser?.Department,
                            CreatedBy = currentUserName,
                            CreatedOn = DateTime.Now,
                            ModifiedBy = currentUserName,
                            ModifiedOn = DateTime.Now
                        });
                    }
                }
            }

            TempData["Success"] = $"Đã tạo Application \"{model.Name}\" thành công.";
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var appsRes = await _apiClient.GetApplicationsAsync();
            var app = appsRes.Data?.FirstOrDefault(a => a.ID == id);
            if (app == null)
            {
                TempData["Error"] = "Không tìm thấy Application.";
                return RedirectToAction(nameof(Index));
            }
            return View(app);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(ApplicationDto model)
        {
            if (string.IsNullOrWhiteSpace(model.Number) || string.IsNullOrWhiteSpace(model.Name))
            {
                ModelState.AddModelError(string.Empty, "Mã (Number) và Tên (Name) không được để trống.");
                return View(model);
            }

            var res = await _apiClient.UpdateApplicationAsync(model);
            if (!res.OK)
            {
                ModelState.AddModelError(string.Empty, res.Message ?? "Cập nhật Application thất bại.");
                return View(model);
            }

            TempData["Success"] = $"Đã cập nhật Application \"{model.Name}\".";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            var res = await _apiClient.DeleteApplicationAsync(new ApplicationDto { ID = id });
            if (res.OK)
            {
                TempData["Success"] = "Đã xóa Application.";
            }
            else
            {
                TempData["Error"] = res.Message ?? "Xóa Application thất bại.";
            }
            return RedirectToAction(nameof(Index));
        }
    }
}
