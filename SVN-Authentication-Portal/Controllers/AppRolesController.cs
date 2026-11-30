using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SVN_Authentication_Portal.Models;
using SVN_Authentication_Portal.Services;

namespace SVN_Authentication_Portal.Controllers
{
    [Authorize]
    public class AppRolesController : Controller
    {
        private readonly AuthorizationApiClient _apiClient;
        private readonly SVNSignInManager _signInManager;

        public AppRolesController(AuthorizationApiClient apiClient, SVNSignInManager signInManager)
        {
            _apiClient = apiClient;
            _signInManager = signInManager;
        }

        public async Task<IActionResult> Index(string? search = null)
        {
            var activeApp = _signInManager.GetActiveAppContext();
            if (activeApp == null || activeApp.CompanyAppID <= 0)
            {
                TempData["Error"] = "Vui lòng chọn ứng dụng hợp lệ trước khi quản lý AppRoles.";
                return RedirectToAction("Index", "Home");
            }

            var res = await _apiClient.GetAppRolesAsync(activeApp.CompanyAppID, 1, 100, search);
            if (!res.OK)
            {
                TempData["Error"] = res.Message ?? "Không thể tải danh sách AppRoles.";
            }

            ViewBag.ActiveApp = activeApp;
            ViewBag.Search = search;
            return View(res.Data ?? new List<AppRoleDto>());
        }

        [HttpGet]
        public async Task<IActionResult> Create()
        {
            var activeApp = _signInManager.GetActiveAppContext();
            if (activeApp == null || activeApp.CompanyAppID <= 0) return RedirectToAction("Index", "Home");

            var objectsRes = await _apiClient.GetAppObjectsAsync(activeApp.CompanyAppID);
            var vm = new RoleEditViewModel
            {
                CompanyAppID = activeApp.CompanyAppID,
                Rights = (objectsRes.Data ?? new List<AppObjectDto>())
                    .Select(o => new RoleRightItemViewModel
                    {
                        AppObjectID = o.ID,
                        ObjectName = o.Name,
                        MainFunction = o.MainFunction
                    }).ToList()
            };

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(RoleEditViewModel model)
        {
            var activeApp = _signInManager.GetActiveAppContext();
            if (activeApp == null || activeApp.CompanyAppID <= 0) return RedirectToAction("Index", "Home");

            if (string.IsNullOrWhiteSpace(model.Number) || string.IsNullOrWhiteSpace(model.Name))
            {
                ModelState.AddModelError(string.Empty, "Mã (Number) và Tên (Name) không được để trống.");
                return View(model);
            }

            var user = _signInManager.GetUserName();
            var roleDto = new AppRoleDto
            {
                CompanyAppID = activeApp.CompanyAppID,
                Number = model.Number,
                Name = model.Name,
                Description = model.Description,
                IsStoreAdmin = model.IsStoreAdmin,
                CreatedBy = user,
                CreatedOn = DateTime.Now,
                ModifiedBy = user,
                ModifiedOn = DateTime.Now,
                Rights = model.Rights
                    .Where(r => r.CanCreate || r.CanRead || r.CanUpdate || r.CanDelete)
                    .Select(r => new RoleRightDto
                    {
                        AppObjectID = r.AppObjectID,
                        CanCreate = r.CanCreate,
                        CanRead = r.CanRead,
                        CanUpdate = r.CanUpdate,
                        CanDelete = r.CanDelete,
                        CreatedBy = user,
                        CreatedOn = DateTime.Now,
                        ModifiedBy = user,
                        ModifiedOn = DateTime.Now
                    }).ToList()
            };

            var res = await _apiClient.CreateAppRoleAsync(roleDto);
            if (!res.OK)
            {
                ModelState.AddModelError(string.Empty, res.Message ?? "Tạo AppRole thất bại.");
                return View(model);
            }

            TempData["Success"] = $"Đã tạo AppRole \"{model.Name}\".";
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Edit(string number)
        {
            var activeApp = _signInManager.GetActiveAppContext();
            if (activeApp == null || activeApp.CompanyAppID <= 0) return RedirectToAction("Index", "Home");

            var roleRes = await _apiClient.GetAppRoleByNumberAsync(activeApp.CompanyAppID, number);
            if (!roleRes.OK || roleRes.Data == null)
            {
                TempData["Error"] = roleRes.Message ?? "Không tìm thấy AppRole.";
                return RedirectToAction(nameof(Index));
            }

            var role = roleRes.Data;
            var objectsRes = await _apiClient.GetAppObjectsAsync(activeApp.CompanyAppID);
            var rightsRes = await _apiClient.GetRoleRightsAsync();
            var roleRights = (rightsRes.Data ?? new List<RoleRightDto>())
                .Where(r => r.RoleID == role.ID)
                .ToList();

            var vm = new RoleEditViewModel
            {
                ID = role.ID,
                CompanyAppID = role.CompanyAppID,
                Number = role.Number ?? string.Empty,
                Name = role.Name ?? string.Empty,
                Description = role.Description,
                IsStoreAdmin = role.IsStoreAdmin,
                Rights = (objectsRes.Data ?? new List<AppObjectDto>()).Select(o =>
                {
                    var existing = roleRights.FirstOrDefault(r => r.AppObjectID == o.ID);
                    return new RoleRightItemViewModel
                    {
                        RightID = existing?.ID ?? 0,
                        AppObjectID = o.ID,
                        ObjectName = o.Name,
                        MainFunction = o.MainFunction,
                        CanCreate = existing?.CanCreate ?? false,
                        CanRead = existing?.CanRead ?? false,
                        CanUpdate = existing?.CanUpdate ?? false,
                        CanDelete = existing?.CanDelete ?? false
                    };
                }).ToList()
            };

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(RoleEditViewModel model)
        {
            var activeApp = _signInManager.GetActiveAppContext();
            if (activeApp == null || activeApp.CompanyAppID <= 0) return RedirectToAction("Index", "Home");

            if (string.IsNullOrWhiteSpace(model.Number) || string.IsNullOrWhiteSpace(model.Name))
            {
                ModelState.AddModelError(string.Empty, "Mã (Number) và Tên (Name) không được để trống.");
                return View(model);
            }

            var user = _signInManager.GetUserName();
            var roleDto = new AppRoleDto
            {
                ID = model.ID,
                CompanyAppID = activeApp.CompanyAppID,
                Number = model.Number,
                Name = model.Name,
                Description = model.Description,
                IsStoreAdmin = model.IsStoreAdmin,
                ModifiedBy = user,
                ModifiedOn = DateTime.Now
            };

            var res = await _apiClient.UpdateAppRoleAsync(roleDto);
            if (!res.OK)
            {
                ModelState.AddModelError(string.Empty, res.Message ?? "Cập nhật AppRole thất bại.");
                return View(model);
            }

            // Đồng bộ RoleRights cho từng AppObject
            foreach (var r in model.Rights)
            {
                bool hasAny = r.CanCreate || r.CanRead || r.CanUpdate || r.CanDelete;
                if (r.RightID > 0 && hasAny)
                {
                    await _apiClient.UpdateRoleRightAsync(new RoleRightDto
                    {
                        ID = r.RightID,
                        RoleID = model.ID,
                        AppObjectID = r.AppObjectID,
                        CanCreate = r.CanCreate,
                        CanRead = r.CanRead,
                        CanUpdate = r.CanUpdate,
                        CanDelete = r.CanDelete,
                        ModifiedBy = user,
                        ModifiedOn = DateTime.Now
                    });
                }
                else if (r.RightID > 0 && !hasAny)
                {
                    await _apiClient.DeleteRoleRightAsync(new RoleRightDto { ID = r.RightID });
                }
                else if (r.RightID == 0 && hasAny)
                {
                    await _apiClient.CreateRoleRightAsync(new RoleRightDto
                    {
                        RoleID = model.ID,
                        AppObjectID = r.AppObjectID,
                        CanCreate = r.CanCreate,
                        CanRead = r.CanRead,
                        CanUpdate = r.CanUpdate,
                        CanDelete = r.CanDelete,
                        CreatedBy = user,
                        CreatedOn = DateTime.Now,
                        ModifiedBy = user,
                        ModifiedOn = DateTime.Now
                    });
                }
            }

            TempData["Success"] = $"Đã cập nhật AppRole \"{model.Name}\" và phân quyền.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            var res = await _apiClient.DeleteAppRoleAsync(new AppRoleDto { ID = id });
            if (res.OK)
                TempData["Success"] = "Đã xóa AppRole.";
            else
                TempData["Error"] = res.Message ?? "Xóa AppRole thất bại.";

            return RedirectToAction(nameof(Index));
        }
    }
}
