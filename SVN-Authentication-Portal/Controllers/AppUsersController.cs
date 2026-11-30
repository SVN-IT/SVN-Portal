using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SVN_Authentication_Portal.Models;
using SVN_Authentication_Portal.Services;

namespace SVN_Authentication_Portal.Controllers
{
    [Authorize]
    public class AppUsersController : Controller
    {
        private readonly AuthorizationApiClient _apiClient;
        private readonly SVNSignInManager _signInManager;

        public AppUsersController(AuthorizationApiClient apiClient, SVNSignInManager signInManager)
        {
            _apiClient = apiClient;
            _signInManager = signInManager;
        }

        public async Task<IActionResult> Index(string? search = null, int page = 1)
        {
            var activeApp = _signInManager.GetActiveAppContext();
            if (activeApp == null || activeApp.CompanyAppID <= 0)
            {
                TempData["Error"] = "Vui lòng chọn ứng dụng hợp lệ trước khi quản lý AppUsers.";
                return RedirectToAction("Index", "Home");
            }

            var usersRes = await _apiClient.GetAppUsersAsync(activeApp.CompanyAppID, page, 20, search);
            var rolesRes = await _apiClient.GetAppRolesAsync(activeApp.CompanyAppID);

            if (!usersRes.OK)
            {
                TempData["Error"] = usersRes.Message ?? "Không thể tải danh sách AppUsers.";
            }

            ViewBag.ActiveApp = activeApp;
            ViewBag.Roles = rolesRes.Data ?? new List<AppRoleDto>();
            ViewBag.Search = search;
            ViewBag.Page = page;
            ViewBag.TotalCount = usersRes.TotalCount;

            return View(usersRes.Data ?? new List<AppUserDto>());
        }

        [HttpGet]
        public async Task<IActionResult> Create()
        {
            var activeApp = _signInManager.GetActiveAppContext();
            if (activeApp == null || activeApp.CompanyAppID <= 0) return RedirectToAction("Index", "Home");

            var rolesRes = await _apiClient.GetAppRolesAsync(activeApp.CompanyAppID);
            ViewBag.Roles = rolesRes.Data ?? new List<AppRoleDto>();

            return View(new AppUserDto
            {
                CompanyAppID = activeApp.CompanyAppID,
                AppID = activeApp.AppID,
                UserType = "UserID"
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(AppUserDto model)
        {
            var activeApp = _signInManager.GetActiveAppContext();
            if (activeApp == null || activeApp.CompanyAppID <= 0) return RedirectToAction("Index", "Home");

            if (string.IsNullOrWhiteSpace(model.UserName) || string.IsNullOrWhiteSpace(model.Pwd))
            {
                ModelState.AddModelError(string.Empty, "UserName và Mật khẩu không được để trống.");
                var r = await _apiClient.GetAppRolesAsync(activeApp.CompanyAppID);
                ViewBag.Roles = r.Data ?? new List<AppRoleDto>();
                return View(model);
            }

            var user = _signInManager.GetUserName();
            model.CompanyAppID = activeApp.CompanyAppID;
            model.AppID = activeApp.AppID;
            model.UserType = string.IsNullOrWhiteSpace(model.UserType) ? "UserID" : model.UserType;
            model.CreatedBy = user;
            model.CreatedOn = DateTime.Now;
            model.ModifiedBy = user;
            model.ModifiedOn = DateTime.Now;

            var res = await _apiClient.CreateAppUserAsync(model);
            if (!res.OK)
            {
                ModelState.AddModelError(string.Empty, res.Message ?? "Tạo AppUser thất bại.");
                var r = await _apiClient.GetAppRolesAsync(activeApp.CompanyAppID);
                ViewBag.Roles = r.Data ?? new List<AppRoleDto>();
                return View(model);
            }

            TempData["Success"] = $"Đã tạo người dùng \"{model.UserName}\".";
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var activeApp = _signInManager.GetActiveAppContext();
            if (activeApp == null || activeApp.CompanyAppID <= 0) return RedirectToAction("Index", "Home");

            var res = await _apiClient.GetAppUserByIdAsync(id);
            if (!res.OK || res.Data == null)
            {
                TempData["Error"] = res.Message ?? "Không tìm thấy người dùng.";
                return RedirectToAction(nameof(Index));
            }

            var rolesRes = await _apiClient.GetAppRolesAsync(activeApp.CompanyAppID);
            ViewBag.Roles = rolesRes.Data ?? new List<AppRoleDto>();
            return View(res.Data);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(AppUserDto model)
        {
            var activeApp = _signInManager.GetActiveAppContext();
            if (activeApp == null || activeApp.CompanyAppID <= 0) return RedirectToAction("Index", "Home");

            model.CompanyAppID = activeApp.CompanyAppID;
            model.AppID = activeApp.AppID;
            model.ModifiedBy = _signInManager.GetUserName();
            model.ModifiedOn = DateTime.Now;

            var res = await _apiClient.UpdateAppUserAsync(model);
            if (!res.OK)
            {
                ModelState.AddModelError(string.Empty, res.Message ?? "Cập nhật người dùng thất bại.");
                var r = await _apiClient.GetAppRolesAsync(activeApp.CompanyAppID);
                ViewBag.Roles = r.Data ?? new List<AppRoleDto>();
                return View(model);
            }

            TempData["Success"] = $"Đã cập nhật người dùng \"{model.UserName}\".";
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> ChangePassword(int id)
        {
            var activeApp = _signInManager.GetActiveAppContext();
            if (activeApp == null) return RedirectToAction("Index", "Home");

            var res = await _apiClient.GetAppUserByIdAsync(id);
            if (!res.OK || res.Data == null)
            {
                TempData["Error"] = "Không tìm thấy người dùng.";
                return RedirectToAction(nameof(Index));
            }

            return View(new ChangePwdRequestDto
            {
                AppID = activeApp.AppID,
                CompanyID = activeApp.CompanyID,
                CompanyAppID = activeApp.CompanyAppID,
                UserID = res.Data.ID,
                UserName = res.Data.UserName,
                UserType = res.Data.UserType ?? "UserID"
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangePassword(ChangePwdRequestDto model)
        {
            if (string.IsNullOrWhiteSpace(model.NewPassword) || model.NewPassword != model.ConfirmPassword)
            {
                ModelState.AddModelError(string.Empty, "Mật khẩu mới và xác nhận mật khẩu không khớp.");
                return View(model);
            }

            model.ModifiedBy = _signInManager.GetUserName();
            var res = await _apiClient.AdminChangePassAsync(model);
            if (!res.OK)
            {
                ModelState.AddModelError(string.Empty, res.Message ?? "Đổi mật khẩu thất bại.");
                return View(model);
            }

            TempData["Success"] = $"Đã đổi mật khẩu cho \"{model.UserName}\".";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            var res = await _apiClient.MarkDeleteAppUserAsync(new AppUserDto
            {
                ID = id,
                ModifiedBy = _signInManager.GetUserName(),
                ModifiedOn = DateTime.Now
            });

            if (res.OK)
                TempData["Success"] = "Đã xóa người dùng.";
            else
                TempData["Error"] = res.Message ?? "Xóa người dùng thất bại.";

            return RedirectToAction(nameof(Index));
        }
    }
}
