using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SVN_Authentication_Portal.Models;
using SVN_Authentication_Portal.Services;

namespace SVN_Authentication_Portal.Controllers
{
    [Authorize]
    public class AppObjectsController : Controller
    {
        private readonly AuthorizationApiClient _apiClient;
        private readonly SVNSignInManager _signInManager;

        public AppObjectsController(AuthorizationApiClient apiClient, SVNSignInManager signInManager)
        {
            _apiClient = apiClient;
            _signInManager = signInManager;
        }

        public async Task<IActionResult> Index()
        {
            var activeApp = _signInManager.GetActiveAppContext();
            if (activeApp == null || activeApp.CompanyAppID <= 0)
            {
                TempData["Error"] = "Vui lòng chọn ứng dụng hợp lệ trước khi quản lý AppObjects.";
                return RedirectToAction("Index", "Home");
            }

            var res = await _apiClient.GetAppObjectsAsync(activeApp.CompanyAppID);
            if (!res.OK)
            {
                TempData["Error"] = res.Message ?? "Không thể tải danh sách AppObjects.";
            }

            ViewBag.ActiveApp = activeApp;
            return View(res.Data ?? new List<AppObjectDto>());
        }

        [HttpGet]
        public IActionResult Create()
        {
            var activeApp = _signInManager.GetActiveAppContext();
            if (activeApp == null) return RedirectToAction("Index", "Home");

            return View(new AppObjectDto { AppID = activeApp.AppID });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(AppObjectDto model)
        {
            var activeApp = _signInManager.GetActiveAppContext();
            if (activeApp == null) return RedirectToAction("Index", "Home");

            if (string.IsNullOrWhiteSpace(model.MainFunction) || string.IsNullOrWhiteSpace(model.Name))
            {
                ModelState.AddModelError(string.Empty, "MainFunction và Name không được để trống.");
                return View(model);
            }

            var user = _signInManager.GetUserName();
            model.AppID = activeApp.AppID;
            model.CreatedBy = user;
            model.CreatedOn = DateTime.Now;
            model.ModifiedBy = user;
            model.ModifiedOn = DateTime.Now;

            var res = await _apiClient.CreateAppObjectAsync(model);
            if (!res.OK)
            {
                ModelState.AddModelError(string.Empty, res.Message ?? "Tạo AppObject thất bại.");
                return View(model);
            }

            TempData["Success"] = $"Đã tạo AppObject \"{model.Name}\".";
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var res = await _apiClient.GetAppObjectByIdAsync(id);
            if (!res.OK || res.Data == null)
            {
                TempData["Error"] = res.Message ?? "Không tìm thấy AppObject.";
                return RedirectToAction(nameof(Index));
            }
            return View(res.Data);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(AppObjectDto model)
        {
            if (string.IsNullOrWhiteSpace(model.MainFunction) || string.IsNullOrWhiteSpace(model.Name))
            {
                ModelState.AddModelError(string.Empty, "MainFunction và Name không được để trống.");
                return View(model);
            }

            model.ModifiedBy = _signInManager.GetUserName();
            model.ModifiedOn = DateTime.Now;

            var res = await _apiClient.UpdateAppObjectAsync(model);
            if (!res.OK)
            {
                ModelState.AddModelError(string.Empty, res.Message ?? "Cập nhật AppObject thất bại.");
                return View(model);
            }

            TempData["Success"] = $"Đã cập nhật AppObject \"{model.Name}\".";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            var res = await _apiClient.DeleteAppObjectAsync(new AppObjectDto { ID = id });
            if (res.OK)
                TempData["Success"] = "Đã xóa AppObject.";
            else
                TempData["Error"] = res.Message ?? "Xóa AppObject thất bại.";

            return RedirectToAction(nameof(Index));
        }
    }
}
