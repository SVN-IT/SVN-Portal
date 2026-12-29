using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PrintApp.Data;
using PrintApp.Filters;
using PrintApp.Models;
using PrintApp.Services;

namespace PrintApp.Controllers;

// Controller chung cho các chức năng thuộc dự án Sakura.
// SN Label Print là chức năng đầu tiên — các chức năng Sakura khác sẽ được thêm vào đây.
//
// [Authorize] ở đây chỉ bắt buộc ĐĂNG NHẬP (bất kỳ Role nào) cho MỌI action trong controller này
// (xem AccountController/Program.cs — cookie auth). Việc Role nào dùng được chức năng nào do
// [RequireFeature(SakuraFeatures.XXX)] trên từng action quyết định — đọc từ ma trận Role x
// FeatureKey trong DB (SM_Sakura_RolePermission), Admin chỉnh trực tiếp qua /admin/permissions
// KHÔNG cần sửa code/deploy lại (xem Filters/RequireFeatureAttribute.cs,
// Services/RolePermissionService.cs). Role "Admin" luôn được phép mọi FeatureKey (hardcode).
[Authorize]
public class SakuraController : Controller
{
    private readonly SakuraService _snLabel;
    private readonly IConfiguration _config;
    private readonly AppDbContext _db;
    private readonly ViidooService _viidoo;
    private readonly ProductionResultApiService _productionApi;
    private readonly SakuraLookupService _lookup;
    private readonly RolePermissionService _permissions;
    private readonly SerialConfigService _serialConfig;
    private readonly PmcService _pmc;
    private readonly PmcWhService _pmcWh;
    private readonly PmcWarehouseService _pmcWarehouse;
    private readonly QrSnService _qrSn;

    public SakuraController(SakuraService snLabel, IConfiguration config, AppDbContext db, ViidooService viidoo, ProductionResultApiService productionApi, SakuraLookupService lookup, RolePermissionService permissions, SerialConfigService serialConfig, PmcService pmc, PmcWhService pmcWh, PmcWarehouseService pmcWarehouse, QrSnService qrSn)
    {
        _snLabel = snLabel;
        _config = config;
        _db = db;
        _viidoo = viidoo;
        _productionApi = productionApi;
        _lookup = lookup;
        _permissions = permissions;
        _serialConfig = serialConfig;
        _pmc = pmc;
        _pmcWh = pmcWh;
        _pmcWarehouse = pmcWarehouse;
        _qrSn = qrSn;
    }

    // Gói 1 exception thành JSON lỗi có errorCode/errorParams (nếu có) để front-end tự
    // dịch theo EN/ZH đang chọn (xem sakura-i18n.js -> translateApiError). Exception
    // không có mã (vd lỗi .NET/network chung chung) vẫn được dịch qua mã dùng chung
    // "common.unexpectedError", kèm message gốc làm tham số.
    private static object BuildError(Exception ex)
    {
        if (ex is ISakuraCodedException coded)
            return new { ok = false, error = ex.Message, errorCode = coded.Code, errorParams = coded.Params };
        return new { ok = false, error = ex.Message, errorCode = "common.unexpectedError", errorParams = new { message = ex.Message } };
    }

    // ── View ──────────────────────────────────────────────────────────────────

    // Trang chủ Sakura — tổng hợp các chức năng dưới dạng ô chọn (app tile).
    // Thêm chức năng mới: thêm 1 SakuraAppTile vào danh sách bên dưới.
    [TypeFilter(typeof(LogPageVisitFilter))]
    [HttpGet("/sakura")]
    public async Task<IActionResult> Index()
    {
        // Title/Subtitle o day la fallback tieng Anh hien khi JS chua chay kip;
        // ban dich day du (EN/ZH) nam trong wwwroot/js/sakura-i18n.js, khoa theo Key.
        //
        // Tile hiện ra hay không tra qua RolePermissionService (ma trận Role x FeatureKey, Admin
        // chỉnh ở /admin/permissions) — KHÔNG còn hardcode theo IsInRole nữa, trừ 2 trường hợp:
        //   1. "adminusers" — luôn hardcode IsInRole(Admin), không đưa vào ma trận (tránh Admin tự
        //      khoá quyền quản trị của chính mình).
        //   2. "laserstation"/"fqcgroup"/"middlepanelgroup" — CHƯA có FeatureKey vì các trang phía
        //      sau (BackPanelController/MiddleController, FQC là link ngoài) hiện KHÔNG có gate
        //      [Authorize] nào cả (ai có URL cũng vào được, kể cả chưa đăng nhập). Ẩn tile với
        //      Warehouse ở đây chỉ là ẩn lối vào trên UI, KHÔNG PHẢI chặn thật — muốn chặn thật
        //      phải thêm [Authorize] vào 2 controller đó (việc khác, chưa làm ở đây).
        string role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? "";
        async Task<bool> Can(string featureKey) => await _permissions.IsAllowedAsync(role, featureKey);

        var tiles = new List<SakuraAppTile>();

        if (await Can(SakuraFeatures.Lookup))
        {
            tiles.Add(new SakuraAppTile
            {
                Key = "lookup",
                Icon = "🔎",
                Title = "Universal Lookup",
                Subtitle = "Scan to get data",
                Href = Url.Content("~/sakura/lookup"),
                Enabled = true,
                Wide = true
            });
        }

        if (await Can(SakuraFeatures.SnLabel))
        {
            tiles.Add(new SakuraAppTile
            {
                Key = "snlabelgroup",
                Icon = "🏷️",
                Title = "SN label on Gift box",
                Subtitle = "Serial number label printing",
                Enabled = true,
                Items = new List<SakuraAppTile>
                {
                    new SakuraAppTile
                    {
                        Key = "snlabel",
                        Icon = "🖨️",
                        Title = "Print",
                        Subtitle = "Print serial number labels",
                        Href = Url.Content("~/sakura/snlabel"),
                        Enabled = true
                    },
                    new SakuraAppTile
                    {
                        Key = "history",
                        Icon = "🕘",
                        Title = "History",
                        Subtitle = "SN Label print history",
                        Href = Url.Content("~/sakura/snlabel/history"),
                        Enabled = true
                    }
                }
            });
        }

        if (await Can(SakuraFeatures.QrSn))
        {
            tiles.Add(new SakuraAppTile
            {
                Key = "qrsngroup",
                Icon = "📲",
                Title = "Print QR Code SN",
                Subtitle = "Auto / Manual / Reprint QR serial labels",
                Enabled = true,
                Items = new List<SakuraAppTile>
                {
                    new SakuraAppTile
                    {
                        Key = "qrsn",
                        Icon = "🖨️",
                        Title = "Print",
                        Subtitle = "Print QR Code SN labels",
                        Href = Url.Content("~/sakura/qrsn"),
                        Enabled = true
                    },
                    new SakuraAppTile
                    {
                        Key = "qrsnhistory",
                        Icon = "🕘",
                        Title = "History",
                        Subtitle = "QR SN label print history",
                        Href = Url.Content("~/sakura/qrsn/history"),
                        Enabled = true
                    }
                }
            });
        }

        if (await Can(SakuraFeatures.CartonSn))
        {
            var cartonItems = new List<SakuraAppTile>
            {
                new SakuraAppTile
                {
                    Key = "cartonsn",
                    Icon = "🖨️",
                    Title = "Print",
                    Subtitle = "Print Carton SN & Pallet Label",
                    Href = Url.Content("~/sakura/cartonsn"),
                    Enabled = true
                },
                new SakuraAppTile
                {
                    Key = "cartonsnhistory",
                    Icon = "🕘",
                    Title = "History",
                    Subtitle = "Carton SN Label print history",
                    Href = Url.Content("~/sakura/cartonsn/history"),
                    Enabled = true
                }
            };
            if (await Can(SakuraFeatures.CartonSnReprint))
            {
                cartonItems.Add(new SakuraAppTile
                {
                    Key = "cartonsnreprint",
                    Icon = "↺",
                    Title = "Reprint",
                    Subtitle = "Reprint damaged/misprinted carton or pallet labels",
                    Href = Url.Content("~/sakura/cartonsn/reprint"),
                    Enabled = true
                });
            }

            tiles.Add(new SakuraAppTile
            {
                Key = "cartonsngroup",
                Icon = "📦",
                Title = "Carton SN & Pallet Label Print",
                Subtitle = "Carton serial number label printing",
                Enabled = true,
                Items = cartonItems
            });
        }

        // Xem ghi chú ở đầu hàm — 3 tile dưới đây CHƯA có gate server-side thật, chỉ ẩn UI.
        if (role != UserRoles.Warehouse)
        {
            tiles.Add(new SakuraAppTile
            {
                Key = "laserstation",
                Icon = "🔦",
                Title = "Back Panel Station",
                Subtitle = "Back Panel laser marking check",
                Enabled = true,
                Items = new List<SakuraAppTile>
                {
                    new SakuraAppTile
                    {
                        Key = "laser",
                        Icon = "🔦",
                        Title = "Enter Production Result & Print Laser",
                        Subtitle = "Scan Work Order & Serial Number",
                        Href = Url.Content("~/backpanel/laser"),
                        Enabled = true
                    },
                    new SakuraAppTile
                    {
                        Key = "logLaser",
                        Icon = "📋",
                        Title = "Back Panel Input History",
                        Subtitle = "Laser scan history",
                        Href = Url.Content("~/backpanel/laser/history"),
                        Enabled = true
                    }
                }
            });

            tiles.Add(new SakuraAppTile
            {
                Key = "fqcgroup",
                Icon = "✅",
                Title = "FQC Station",
                Subtitle = "Final QC scan stations",
                Enabled = true,
                Items = new List<SakuraAppTile>
                {
                    new SakuraAppTile
                    {
                        Key = "fqc02",
                        Icon = "🔍",
                        Title = "FQC02",
                        Subtitle = "Trạm FQC02",
                        Href = "https://ds.sigmaworldwide.io/ScanCheck/FQC/FQC02",
                        OpenInNewTab = true,
                        Enabled = true
                    },
                    new SakuraAppTile
                    {
                        Key = "fqc04",
                        Icon = "🔍",
                        Title = "FQC04",
                        Subtitle = "Trạm FQC04",
                        Href = "https://ds.sigmaworldwide.io/ScanCheck/FQC/FQC04",
                        OpenInNewTab = true,
                        Enabled = true
                    },
                    new SakuraAppTile
                    {
                        Key = "fqcfg",
                        Icon = "🔍",
                        Title = "Final Yield",
                        Subtitle = "Trạm FQCFG",
                        Href = "https://ds.sigmaworldwide.io/ScanCheck/FQC/FQCBP",
                        OpenInNewTab = true,
                        Enabled = true
                    },
                    new SakuraAppTile
                    {
                        Key = "fpy",
                        Icon = "🔍",
                        Title = "First Pass Yield",
                        Subtitle = "Trạm FPY",
                        Href = "https://ds.sigmaworldwide.io/ScanCheck/FQC/FPY",
                        OpenInNewTab = true,
                        Enabled = true
                    }
                }
            });

            tiles.Add(new SakuraAppTile
            {
                Key = "middlepanelgroup",
                Icon = "🧲",
                Title = "Middle Panel",
                Subtitle = "Middle station tools",
                Enabled = true,
                Items = new List<SakuraAppTile>
                {
                    new SakuraAppTile
                    {
                        Key = "middleinput",
                        Icon = "📝",
                        Title = "Enter Production Result",
                        Subtitle = "Scan Work Order & Serial Number",
                        Href = Url.Content("~/middle/inputresult"),
                        Enabled = true
                    },
                    new SakuraAppTile
                    {
                        Key = "middleinputhistory",
                        Icon = "🕘",
                        Title = "Input Result History — Middle Panel",
                        Subtitle = "Production result scan history",
                        Href = Url.Content("~/middle/inputresult/history"),
                        Enabled = true
                    },
                    new SakuraAppTile
                    {
                        Key = "middletestresult",
                        Icon = "📊",
                        Title = "Middle Panel Test Result",
                        Subtitle = "Dimension check results",
                        Href = Url.Content("~/middle/result"),
                        Enabled = true
                    }
                }
            });
        }

        var reworkItems = new List<SakuraAppTile>();
        if (await Can(SakuraFeatures.Rework))
        {
            reworkItems.Add(new SakuraAppTile
            {
                Key = "rework",
                Icon = "🔁",
                Title = "Rework Unbind",
                Subtitle = "Unbind Carton",
                Href = Url.Content("~/sakura/rework"),
                Enabled = true
            });
        }
        if (await Can(SakuraFeatures.ReworkHistory))
        {
            reworkItems.Add(new SakuraAppTile
            {
                Key = "reworkhistory",
                Icon = "🕘",
                Title = "Rework History",
                Subtitle = "Rework scan history",
                Href = Url.Content("~/sakura/rework/history"),
                Enabled = true
            });
        }
        if (reworkItems.Count > 0)
        {
            tiles.Add(new SakuraAppTile
            {
                Key = "reworkgroup",
                Icon = "🔁",
                Title = "Rework",
                Subtitle = "Rework station",
                Enabled = true,
                Items = reworkItems
            });
        }

        if (await Can(SakuraFeatures.CustomerUnpackCheck))
        {
            tiles.Add(new SakuraAppTile
            {
                Key = "unpackcheckgroup",
                Icon = "🎁",
                Title = "OBA Viidoo Check",
                Subtitle = "Check & reprint Giftbox / Cartonbox SN",
                Enabled = true,
                Items = new List<SakuraAppTile>
                {
                    new SakuraAppTile
                    {
                        Key = "unpackcheckstep1",
                        Icon = "🪄",
                        Title = "Step 1 - Unbox Pallet",
                        Subtitle = "Unbox Pallet",
                        Href = Url.Content("~/sakura/unpackcheck/step1"),
                        Enabled = true
                    },
                    new SakuraAppTile
                    {
                        Key = "unpackcheckstep2",
                        Icon = "🎁",
                        Title = "Step 2 - Check & Reprint Giftbox",
                        Subtitle = "Check & Reprint Giftbox SN",
                        Href = Url.Content("~/sakura/unpackcheck/step2"),
                        Enabled = true
                    },
                    new SakuraAppTile
                    {
                        Key = "unpackcheckstep3",
                        Icon = "📦",
                        Title = "Step 3 - Check the Giftbox inside The Carton",
                        Subtitle = "Check Giftbox SN inside Carton",
                        Href = Url.Content("~/sakura/unpackcheck/step3"),
                        Enabled = true
                    },
                    new SakuraAppTile
                    {
                        Key = "unpackcheckhistory",
                        Icon = "🕘",
                        Title = "History",
                        Subtitle = "Customer Unpack Check history",
                        Href = Url.Content("~/sakura/unpackcheck/history"),
                        Enabled = true
                    }
                }
            });
        }

        if (await Can(SakuraFeatures.PmcPalletInfo))
        {
            tiles.Add(new SakuraAppTile
            {
                Key = "pmc",
                Icon = "📋",
                Title = "PMC",
                Subtitle = "",
                Href = Url.Content("~/sakura/pmc"),
                Enabled = true,
                Wide = true
            });
        }

        if (await Can(SakuraFeatures.WhLabel))
        {
            tiles.Insert(0, new SakuraAppTile
            {
                Key = "whlabel",
                Icon = "🏭",
                Title = "Warehouse",
                Subtitle = "Print Label & Shipment",
                Href = Url.Content("~/sakura/whlabel"),
                Enabled = true,
                Wide = true
            });
        }

        // Chỉ Admin thấy tile này — trỏ tới /admin/users (AdminController, [Authorize(Roles="Admin")]).
        // Hardcode IsInRole (KHÔNG đưa vào ma trận RolePermission) để Admin không thể tự khoá quyền
        // quản trị của chính mình qua /admin/permissions.
        if (User.IsInRole(UserRoles.Admin))
        {
            tiles.Insert(0, new SakuraAppTile
            {
                Key = "adminusers",
                Icon = "🛡️",
                Title = "Administrator",
                Subtitle = "Manage Account",
                Href = Url.Content("~/admin/users"),
                Enabled = true,
                Wide = true
            });
        }

        return View("~/Views/Sakura/Index.cshtml", tiles);
    }

    [RequireFeature(SakuraFeatures.SnLabel)]
    [TypeFilter(typeof(LogPageVisitFilter))]
    [HttpGet("/sakura/snlabel")]
    public async Task<IActionResult> SnLabelIndex()
    {
        // Tab Reprint + luồng Rework trong trang này chỉ dành cho Role có quyền FeatureKey
        // "SnLabelReprint" (xem [RequireFeature(SakuraFeatures.SnLabelReprint)] trên các action
        // Reprint/ReworkReprintSnLabel/... bên dưới, ma trận Role x FeatureKey chỉnh ở
        // /admin/permissions) — view dùng cờ này để ẩn hẳn tab/luồng đó thay vì để bấm vào rồi mới bị 403.
        string role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? "";
        ViewBag.CanReprint = await _permissions.IsAllowedAsync(role, SakuraFeatures.SnLabelReprint);
        return View("~/Views/Sakura/SnLabel.cshtml");
    }

    [RequireFeature(SakuraFeatures.SnLabel)]
    [HttpGet("/sakura/snlabel/history")]
    public IActionResult SnLabelHistory()
    {
        return View("~/Views/Sakura/History.cshtml");
    }

    // ── Chữa cháy: SN Label Quick Print — bản rút gọn của SnLabelIndex, bỏ hẳn bước 3
    // (Enter Production Result), bỏ luôn bước nhập/lookup Work Order, và KHÔNG ghi gì vào DB
    // (không SM_SNLabelScanLog, không SM_SNLabelPrint) — chỉ Check EAN (tra thẳng
    // SM_Sakura_ProductVariant, không qua Odoo) -> Check Serial (màu) -> in luôn. Dùng khi cần
    // in gấp mà luồng nhập KQSX đang có sự cố/chưa sẵn sàng. Cùng quyền với Reprint
    // (LineLeader/Admin) vì bỏ qua toàn bộ chặn trùng + lịch sử — xem QuickCheckSnLabel().
    [RequireFeature(SakuraFeatures.SnLabelReprint)]
    [TypeFilter(typeof(LogPageVisitFilter))]
    [HttpGet("/sakura/snlabel/quick")]
    public IActionResult SnLabelQuickIndex()
    {
        return View("~/Views/Sakura/SnLabelQuick.cshtml");
    }

    [RequireFeature(SakuraFeatures.CartonSn)]
    [TypeFilter(typeof(LogPageVisitFilter))]
    [HttpGet("/sakura/cartonsn")]
    public async Task<IActionResult> CartonSnIndex()
    {
        // Pallet Manage/Manage Templates/Repack (Rework WO) chỉ dành cho Role có quyền FeatureKey
        // "CartonSnReprint" — xem ghi chú CanReprint ở SnLabelIndex().
        string role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? "";
        ViewBag.CanReprint = await _permissions.IsAllowedAsync(role, SakuraFeatures.CartonSnReprint);
        return View("~/Views/Sakura/CartonSN.cshtml");
    }

    [RequireFeature(SakuraFeatures.CartonSn)]
    [HttpGet("/sakura/cartonsn/history")]
    public IActionResult CartonSnHistory()
    {
        return View("~/Views/Sakura/CartonSnHistory.cshtml");
    }

    // ── Universal Lookup — scan 1 mã bất kỳ (Pallet/Carton/Serial), tự nhận diện loại mã ────────

    [RequireFeature(SakuraFeatures.Lookup)]
    [TypeFilter(typeof(LogPageVisitFilter))]
    [HttpGet("/sakura/lookup")]
    public IActionResult LookupIndex()
    {
        return View("~/Views/Sakura/Lookup.cshtml");
    }

    [RequireFeature(SakuraFeatures.Lookup)]
    [HttpGet("/api/sakura/lookup/resolve")]
    public async Task<IActionResult> LookupResolveApi([FromQuery] string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
            return BadRequest(new { ok = false, error = "Thiếu mã cần tra cứu.", errorCode = "common.missingData" });

        try
        {
            var result = await _lookup.ResolveAsync(code);
            if (result == null)
                return Ok(new { ok = true, found = false, data = (object?)null });

            return Ok(new { ok = true, found = true, data = result });
        }
        catch (Exception ex)
        {
            // Trước đây KHÔNG có try/catch ở đây — lỗi bất kỳ từ 1 trong các ISakuraLookupHandler
            // (VD lỗi SQL ở 1 truy vấn phụ) làm response rỗng hẳn, phía client gặp "Unexpected end
            // of JSON input" thay vì thấy được thông báo lỗi rõ ràng. Giờ luôn trả JSON hợp lệ.
            return StatusCode(500, BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.CartonSnReprint)]
    [TypeFilter(typeof(LogPageVisitFilter))]
    [HttpGet("/sakura/cartonsn/reprint")]
    public IActionResult CartonSnReprint()
    {
        return View("~/Views/Sakura/CartonSnReprint.cshtml");
    }

    // Placeholder — chức năng Rework, chưa có logic, sẽ bổ sung sau.
    [RequireFeature(SakuraFeatures.Rework)]
    [TypeFilter(typeof(LogPageVisitFilter))]
    [HttpGet("/sakura/rework")]
    public IActionResult ReworkIndex()
    {
        return View("~/Views/Sakura/Rework.cshtml");
    }

    [RequireFeature(SakuraFeatures.CustomerUnpackCheck)]
    [HttpGet("/sakura/unpackcheck")]
    public IActionResult UnpackCheck()
    {
        return RedirectToAction(nameof(UnpackCheckStep1));
    }

    [RequireFeature(SakuraFeatures.CustomerUnpackCheck)]
    [TypeFilter(typeof(LogPageVisitFilter))]
    [HttpGet("/sakura/unpackcheck/step1")]
    public IActionResult UnpackCheckStep1()
    {
        return View("~/Views/Sakura/UnpackCheckStep1.cshtml");
    }

    [RequireFeature(SakuraFeatures.CustomerUnpackCheck)]
    [TypeFilter(typeof(LogPageVisitFilter))]
    [HttpGet("/sakura/unpackcheck/step2")]
    public IActionResult UnpackCheckStep2()
    {
        return View("~/Views/Sakura/UnpackCheckStep2.cshtml");
    }

    [RequireFeature(SakuraFeatures.CustomerUnpackCheck)]
    [TypeFilter(typeof(LogPageVisitFilter))]
    [HttpGet("/sakura/unpackcheck/step3")]
    public IActionResult UnpackCheckStep3()
    {
        return View("~/Views/Sakura/UnpackCheckStep3.cshtml");
    }

    [RequireFeature(SakuraFeatures.CustomerUnpackCheck)]
    [HttpGet("/sakura/unpackcheck/history")]
    public IActionResult UnpackCheckHistory()
    {
        return View("~/Views/Sakura/UnpackCheckHistory.cshtml");
    }

    [RequireFeature(SakuraFeatures.ReworkHistory)]
    [HttpGet("/sakura/rework/history")]
    public IActionResult ReworkHistoryPage()
    {
        return View("~/Views/Sakura/ReworkHistory.cshtml");
    }

    // ── Print Label WH — quét Picking Name (stock.picking, VD "WH/INT/00107"), tra qua Odoo
    // (ViidooService) và in 1 tem WHtoPDLabel cho mỗi dòng stock.move.line (lot) thuộc picking đó ──

    [RequireFeature(SakuraFeatures.WhLabel)]
    [TypeFilter(typeof(LogPageVisitFilter))]
    [HttpGet("/sakura/whlabel")]
    public IActionResult WhLabelIndex()
    {
        return View("~/Views/Sakura/WhLabel.cshtml");
    }

    [RequireFeature(SakuraFeatures.WhLabel)]
    [HttpGet("/api/sakura/whlabel/lookup")]
    public async Task<IActionResult> WhLabelLookup([FromQuery] string pickingCode, [FromQuery] string printerType = "zebra")
    {
        if (string.IsNullOrWhiteSpace(pickingCode))
            return BadRequest(new { ok = false, error = "Thiếu Picking Name.", errorCode = "whLabel.missingPickingCode" });

        string code = pickingCode.Trim();
        bool isTsc = string.Equals(printerType, "tsc", StringComparison.OrdinalIgnoreCase);
        try
        {
            var moveLines = await _viidoo.GetPickingMoveLinesAsync(code);
            if (moveLines.Count == 0)
                return BadRequest(new { ok = false, error = $"Không tìm thấy Picking '{code}' trên Odoo (hoặc picking không có dòng nào).", errorCode = "whLabel.pickingNotFound", errorParams = new { picking = code } });

            var lines = new List<object>();
            foreach (var l in moveLines)
            {
                string pickingName = l.PickingName ?? code;
                string zpl = isTsc
                    ? await _snLabel.BuildWhToPdLabelTscZplAsync(l.LotName, pickingName, l.ProductName, l.QtyDone)
                    : await _snLabel.BuildWhToPdLabelZplAsync(l.LotName, pickingName, l.ProductName, l.QtyDone);
                lines.Add(new
                {
                    lotNumber = l.LotName,
                    pickingName,
                    product = l.ProductName,
                    qty = l.QtyDone,
                    locationName = l.LocationName,
                    locationDestName = l.LocationDestName,
                    zpl
                });
            }

            return Ok(new { ok = true, data = new { pickingName = code, lines } });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // ── Tab "Shipment" ở /sakura/whlabel — WH quét Pallet Number để đối chiếu + cộng dồn vào Order
    // Line của phiếu PMC đã lập (xem PmcWhService). Cùng feature gate WhLabel (cùng trang). ──────

    [RequireFeature(SakuraFeatures.WhLabel)]
    [HttpGet("/api/sakura/whlabel/shipments")]
    public async Task<IActionResult> WhListShipments([FromQuery] string? status, [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        try
        {
            var result = await _pmcWh.GetShipmentsAsync(status, search, page, pageSize);
            return Ok(new { ok = true, data = result });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.WhLabel)]
    [HttpGet("/api/sakura/whlabel/shipments/{id:int}")]
    public async Task<IActionResult> WhShipmentDetail(int id)
    {
        try
        {
            var detail = await _pmcWh.GetShipmentDetailAsync(id);
            if (detail == null)
                return BadRequest(new { ok = false, error = $"Không tìm thấy Shipment #{id}.", errorCode = "whShipment.notFound" });

            return Ok(new { ok = true, data = detail });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.WhLabel)]
    [HttpPost("/api/sakura/whlabel/shipments/{id:int}/scan")]
    public async Task<IActionResult> WhScanPallet(int id, [FromBody] WhScanPalletRequest req)
    {
        try
        {
            var detail = await _pmcWh.ScanPalletAsync(id, req?.PalletNumber ?? "", User.Identity?.Name);
            return Ok(new { ok = true, data = detail });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.WhLabel)]
    [HttpPost("/api/sakura/whlabel/scans/{scanId:int}/undo")]
    public async Task<IActionResult> WhUndoScan(int scanId)
    {
        try
        {
            var detail = await _pmcWh.UndoScanAsync(scanId, User.Identity?.Name);
            return Ok(new { ok = true, data = detail });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.WhLabel)]
    [HttpPost("/api/sakura/whlabel/shipments/{id:int}/ship")]
    public async Task<IActionResult> WhMarkShipped(int id)
    {
        try
        {
            var detail = await _pmcWh.MarkShippedAsync(id, User.Identity?.Name);
            return Ok(new { ok = true, data = detail });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // Alias của /api/sakura/pmc/products, gate theo WhLabel THAY VÌ PmcPalletInfo — Product picker
    // của tab "Nhập kho" cần gọi API này, nhưng Role WH chưa chắc được cấp quyền PmcPalletInfo (2
    // quyền độc lập nhau trong ma trận Role x FeatureKey). Cùng data nguồn (_pmc.SearchProductsAsync),
    // tách route riêng chỉ để tránh phụ thuộc chéo permission, không đổi gì phía PmcController/PMC.
    [RequireFeature(SakuraFeatures.WhLabel)]
    [HttpGet("/api/sakura/whlabel/products")]
    public async Task<IActionResult> WhLabelProducts([FromQuery] string? search)
    {
        try
        {
            var rows = await _pmc.SearchProductsAsync(search);
            return Ok(new { ok = true, data = rows });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // ── Tab "Nhập kho" / "Xuất kho" ở /sakura/whlabel — HOÀN TOÀN độc lập với tab "Shipment"/PMC ở
    // trên (xem PmcWarehouseService). Cơ chế: mỗi lần quét gọi .../scan/validate CHỈ để kiểm tra +
    // trả về thông tin hiển thị lên bảng đang quét trên UI, KHÔNG ghi DB; bấm Confirm mới gọi
    // .../confirm để lưu thật 1 lần (toàn bộ danh sách, 1 transaction, timestamp server tự set). ──

    [RequireFeature(SakuraFeatures.WhLabel)]
    [HttpPost("/api/sakura/whlabel/inbound/scan/validate")]
    public async Task<IActionResult> WhInboundValidatePallet([FromBody] PmcWarehouseValidateInboundRequest req)
    {
        try
        {
            var info = await _pmcWarehouse.ValidateInboundPalletAsync(req?.ProductId, req?.ProductName, req?.PalletNumber ?? "", req?.SessionPallets);
            return Ok(new { ok = true, data = info });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.WhLabel)]
    [HttpPost("/api/sakura/whlabel/inbound/confirm")]
    public async Task<IActionResult> WhInboundConfirm([FromBody] PmcWarehouseConfirmInboundRequest req)
    {
        try
        {
            var detail = await _pmcWarehouse.ConfirmInboundAsync(req?.ProductId, req?.ProductName, req?.Pallets, User.Identity?.Name);
            return Ok(new { ok = true, data = detail });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.WhLabel)]
    [HttpGet("/api/sakura/whlabel/inbound/stock-summary")]
    public async Task<IActionResult> WhInboundStockSummary()
    {
        try
        {
            var result = await _pmcWarehouse.GetStockSummaryAsync();
            return Ok(new { ok = true, data = result });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.WhLabel)]
    [HttpGet("/api/sakura/whlabel/dashboard")]
    public async Task<IActionResult> WhDashboard([FromQuery] DateTime? dateFrom, [FromQuery] DateTime? dateTo, [FromQuery] string? product)
    {
        try
        {
            var result = await _pmcWarehouse.GetDashboardAsync(dateFrom, dateTo, product);
            return Ok(new { ok = true, data = result });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.WhLabel)]
    [HttpGet("/api/sakura/whlabel/inbound")]
    public async Task<IActionResult> WhInboundList([FromQuery] string? search, [FromQuery] string? status, [FromQuery] DateTime? dateFrom, [FromQuery] DateTime? dateTo, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        try
        {
            var result = await _pmcWarehouse.GetInboundListAsync(search, status, dateFrom, dateTo, page, pageSize);
            return Ok(new { ok = true, data = result });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.WhLabel)]
    [HttpGet("/api/sakura/whlabel/inbound/{id:int}")]
    public async Task<IActionResult> WhInboundDetail(int id)
    {
        try
        {
            var detail = await _pmcWarehouse.GetInboundDetailAsync(id);
            if (detail == null)
                return BadRequest(new { ok = false, error = $"Không tìm thấy phiếu Nhập kho #{id}.", errorCode = "warehouse.inboundNotFound" });

            return Ok(new { ok = true, data = detail });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.WhLabel)]
    [HttpPost("/api/sakura/whlabel/inbound/pallets/{inboundPalletId:int}/undo")]
    public async Task<IActionResult> WhInboundUndoPallet(int inboundPalletId)
    {
        try
        {
            var detail = await _pmcWarehouse.UndoInboundPalletAsync(inboundPalletId, User.Identity?.Name);
            return Ok(new { ok = true, data = detail });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.WhLabel)]
    [HttpPost("/api/sakura/whlabel/inbound/{id:int}/add-pallet/validate")]
    public async Task<IActionResult> WhInboundAddPalletValidate(int id, [FromBody] PmcWarehouseValidateAddInboundPalletRequest req)
    {
        try
        {
            var info = await _pmcWarehouse.ValidateAddInboundPalletAsync(id, req?.PalletNumber ?? "", req?.SessionPallets);
            return Ok(new { ok = true, data = info });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.WhLabel)]
    [HttpPost("/api/sakura/whlabel/inbound/{id:int}/add-pallets")]
    public async Task<IActionResult> WhInboundAddPallets(int id, [FromBody] PmcWarehouseAddInboundPalletsRequest req)
    {
        try
        {
            var detail = await _pmcWarehouse.AddPalletsToInboundAsync(id, req?.Pallets, User.Identity?.Name);
            return Ok(new { ok = true, data = detail });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.WhLabel)]
    [HttpPost("/api/sakura/whlabel/inbound/bulk-delete")]
    public async Task<IActionResult> WhInboundBulkDelete([FromBody] PmcWarehouseBulkDeleteRequest req)
    {
        try
        {
            var result = await _pmcWarehouse.BulkDeleteInboundAsync(req?.Ids, User.Identity?.Name);
            return Ok(new { ok = true, data = result });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.WhLabel)]
    [HttpPost("/api/sakura/whlabel/outbound/scan/validate")]
    public async Task<IActionResult> WhOutboundValidatePallet([FromBody] PmcWarehouseValidateOutboundRequest req)
    {
        try
        {
            var info = await _pmcWarehouse.ValidateOutboundPalletAsync(req?.PalletNumber ?? "", req?.SessionPallets);
            return Ok(new { ok = true, data = info });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.WhLabel)]
    [HttpPost("/api/sakura/whlabel/outbound/confirm")]
    public async Task<IActionResult> WhOutboundConfirm([FromBody] PmcWarehouseConfirmOutboundRequest req)
    {
        try
        {
            var detail = await _pmcWarehouse.ConfirmOutboundAsync(req?.Pallets, User.Identity?.Name);
            return Ok(new { ok = true, data = detail });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.WhLabel)]
    [HttpGet("/api/sakura/whlabel/outbound")]
    public async Task<IActionResult> WhOutboundList([FromQuery] string? search, [FromQuery] DateTime? dateFrom, [FromQuery] DateTime? dateTo, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        try
        {
            var result = await _pmcWarehouse.GetOutboundListAsync(search, dateFrom, dateTo, page, pageSize);
            return Ok(new { ok = true, data = result });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.WhLabel)]
    [HttpGet("/api/sakura/whlabel/outbound/{id:int}")]
    public async Task<IActionResult> WhOutboundDetail(int id)
    {
        try
        {
            var detail = await _pmcWarehouse.GetOutboundDetailAsync(id);
            if (detail == null)
                return BadRequest(new { ok = false, error = $"Không tìm thấy phiếu Xuất kho #{id}.", errorCode = "warehouse.outboundNotFound" });

            return Ok(new { ok = true, data = detail });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.WhLabel)]
    [HttpPost("/api/sakura/whlabel/outbound/bulk-delete")]
    public async Task<IActionResult> WhOutboundBulkDelete([FromBody] PmcWarehouseBulkDeleteRequest req)
    {
        try
        {
            var result = await _pmcWarehouse.BulkDeleteOutboundAsync(req?.Ids, User.Identity?.Name);
            return Ok(new { ok = true, data = result });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // ── API: danh sách Variant/Color đang active (SM_Sakura_ProductVariant) — dùng cho các trang
    // JS cần hiện dropdown/badge màu (SnLabel, History, CartonSnReprint, CartonSnHistory) THAY VÌ
    // hardcode Blue/Pink/Green ở từng file như trước (xem wwwroot/js/sakura-variant-config.js).
    // [AllowAnonymous] — override [Authorize] ở class vì trạm Back Panel/Middle (BackPanelController/
    // MiddleController) KHÔNG có [Authorize] (đang mở, không cần đăng nhập) nhưng vẫn cần gọi được
    // endpoint này để tô đúng màu badge. Dữ liệu trả về không nhạy cảm (chỉ tên màu/mã variant).
    [AllowAnonymous]
    [HttpGet("/api/sakura/config/variants")]
    public async Task<IActionResult> GetVariantConfig()
    {
        var variants = await _serialConfig.GetVariantsWithDescriptionAsync();
        return Ok(new { ok = true, data = variants.Select(v => new { variantCode = v.Variant, colorName = v.Color, description = v.Description, defaultProductionLine = v.DefaultProductionLine }) });
    }

    [AllowAnonymous]
    [HttpGet("/api/sakura/config/production-lines")]
    public async Task<IActionResult> GetProductionLineConfig()
    {
        var lines = await _serialConfig.GetProductionLinesAsync();
        return Ok(new { ok = true, data = lines.Select(l => new { identifier = l.Identifier, name = l.Name }) });
    }

    // ── API: printer list (for other Sakura pages that need it) ────────────────

    [RequireFeature(SakuraFeatures.General)]
    [HttpGet("/api/sakura/printers")]
    public async Task<IActionResult> GetPrinters()
    {
        var list = await _db.PrinterInfos
            .Where(p => p.target == "Sakura")
            .Select(p => new { p.ID_Printer, p.Name_Printer, p.IP_Printer, p.Port_Printer })
            .ToListAsync();
        return Ok(list);
    }

    // ── API: status ───────────────────────────────────────────────────────────

    [RequireFeature(SakuraFeatures.SnLabel)]
    [HttpGet("/api/sakura/snlabel/status")]
    public async Task<IActionResult> Status([FromQuery] DateTime date, [FromQuery] string variant, [FromQuery] string line)
    {
        try
        {
            var result = await _snLabel.GetStatusAsync(date, variant, line);
            return Ok(new { ok = true, data = result });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // ── API: Work Order lookup (mode "In qua Work Order") ──────────────────────

    [RequireFeature(SakuraFeatures.SnLabel)]
    [HttpGet("/api/sakura/snlabel/workorder-lookup")]
    public async Task<IActionResult> WorkOrderLookup([FromQuery] string workOrder)
    {
        if (string.IsNullOrWhiteSpace(workOrder))
            return BadRequest(new { ok = false, error = "Thiếu Work Order.", errorCode = "workOrder.missing" });

        string wo = workOrder.Trim();
        try
        {
            var result = await _viidoo.SearchAsync(wo);
            if (result == null)
                return BadRequest(new { ok = false, error = $"Không tìm thấy Work Order '{wo}' trên Odoo.", errorCode = "workOrder.notFoundOdoo", errorParams = new { wo } });

            if (string.IsNullOrWhiteSpace(result.Color))
                return BadRequest(new { ok = false, error = $"Không xác định được màu cho Work Order '{wo}'.", errorCode = "workOrder.colorUnknown", errorParams = new { wo } });

            if (result.Quantity is not decimal qty || qty < 1)
                return BadRequest(new { ok = false, error = $"Work Order '{wo}' không có số lượng hợp lệ.", errorCode = "workOrder.invalidQuantity", errorParams = new { wo } });

            string? variant = await _snLabel.TryResolveVariantFromColorAsync(result.Color);
            if (variant == null)
                return BadRequest(new { ok = false, error = $"Không nhận diện được màu '{result.Color}' trả về từ Odoo.", errorCode = "workOrder.unresolvedColor", errorParams = new { color = result.Color } });

            int totalQuantity = (int)qty;
            int printedQuantity = await _snLabel.GetWorkOrderPrintedCountAsync(wo);
            int remainingQuantity = Math.Max(0, totalQuantity - printedQuantity);

            if (remainingQuantity <= 0)
                return BadRequest(new { ok = false, error = $"Work Order '{wo}' đã in đủ số lượng ({printedQuantity}/{totalQuantity}).", errorCode = "workOrder.exhausted", errorParams = new { wo, printed = printedQuantity, total = totalQuantity } });

            // Nếu WO này đã in dở, ngày sản xuất bị khóa theo lần in đầu tiên — chỉ được
            // chọn ngày tự do khi đây là lần in đầu tiên (chưa có dòng nào trong DB).
            DateTime? lockedDate = printedQuantity > 0
                ? await _snLabel.GetWorkOrderProductionDateAsync(wo)
                : null;

            var response = new WorkOrderLookupResponse
            {
                WorkOrder = wo,
                Variant = variant,
                Color = await _snLabel.ResolveColorAsync(variant),
                TotalQuantity = totalQuantity,
                PrintedQuantity = printedQuantity,
                RemainingQuantity = remainingQuantity,
                LockedProductionDate = lockedDate,
                ProductId = result.ProductId,
                ProductCode = result.ProductCode
            };
            return Ok(new { ok = true, data = response });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // ── API: EAN lookup (bước "Check EAN" ở Process) ────────────────────────────
    // Tra lại Work Order để lấy product_id (giống WorkOrderLookup), rồi gọi Odoo
    // product.product/read để lấy mã EAN (x_custcode) — dùng để so khớp với mã EAN
    // người vận hành quét/nhập trước khi cho qua bước Check Serial Number.

    [RequireFeature(SakuraFeatures.SnLabel)]
    [HttpGet("/api/sakura/snlabel/ean-lookup")]
    public async Task<IActionResult> EanLookup([FromQuery] string workOrder)
    {
        if (string.IsNullOrWhiteSpace(workOrder))
            return BadRequest(new { ok = false, error = "Thiếu Work Order.", errorCode = "workOrder.missing" });

        string wo = workOrder.Trim();
        try
        {
            string? ean = await _viidoo.GetEanByWorkOrderAsync(wo);
            if (string.IsNullOrEmpty(ean))
                return BadRequest(new { ok = false, error = $"Không tìm thấy mã EAN cho Work Order '{wo}'.", errorCode = "ean.notFound", errorParams = new { wo } });

            return Ok(new { ok = true, data = new { workOrder = wo, ean } });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // ── API: Rework — Work Order lookup (Product Code + EAN) ────────────────────
    // Tra Work Order trên Odoo để lấy Mã sản phẩm (bracket code trong product_id[1], vd
    // "[RM15A-1001RW] Sakura - Desert Pink (Rework)" -> "RM15A-1001RW" — xem
    // ViidooService.ExtractCodeFromDescription) và mã EAN (x_custcode) của đúng sản phẩm đó
    // (giống cách EanLookup/GetEanByWorkOrderAsync tra EAN cho SnLabel). EAN có thể null nếu
    // sản phẩm chưa cấu hình x_custcode trên Odoo — không coi đó là lỗi, chỉ hiển thị "—".

    [RequireFeature(SakuraFeatures.Rework)]
    [HttpGet("/api/sakura/rework/workorder-lookup")]
    public async Task<IActionResult> ReworkWorkOrderLookup([FromQuery] string workOrder)
    {
        if (string.IsNullOrWhiteSpace(workOrder))
            return BadRequest(new { ok = false, error = "Thiếu Work Order.", errorCode = "workOrder.missing" });

        string wo = workOrder.Trim();
        try
        {
            var result = await _viidoo.SearchAsync(wo);
            if (result == null)
                return BadRequest(new { ok = false, error = $"Không tìm thấy Work Order '{wo}' trên Odoo.", errorCode = "workOrder.notFoundOdoo", errorParams = new { wo } });

            string? ean = result.ProductId is int productId ? await _viidoo.GetProductEanAsync(productId) : null;

            return Ok(new { ok = true, data = new { workOrder = wo, productCode = result.ProductCode, ean, color = result.Color, productId = result.ProductId } });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // ── API: Rework — Check Color & EAN. Tra ngược mã EAN người vận hành quét trên sản phẩm
    // thật (KHÔNG dựa vào product_id của Work Order) -> tìm ra màu của đúng sản phẩm sở hữu EAN
    // đó, để front-end tự so khớp với màu của Work Order đã lookup ở bước 1. Trả lỗi nếu không
    // tìm thấy sản phẩm nào có EAN này, hoặc không suy ra được màu từ tên sản phẩm. ───────────

    [RequireFeature(SakuraFeatures.Rework)]
    [HttpGet("/api/sakura/rework/ean-color-lookup")]
    public async Task<IActionResult> ReworkEanColorLookup([FromQuery] string ean)
    {
        if (string.IsNullOrWhiteSpace(ean))
            return BadRequest(new { ok = false, error = "Thiếu mã EAN.", errorCode = "ean.missing" });

        string e = ean.Trim();
        try
        {
            string? color = await _viidoo.GetProductColorByEanAsync(e);
            if (string.IsNullOrEmpty(color))
                return BadRequest(new { ok = false, error = $"Không xác định được màu cho EAN '{e}'.", errorCode = "ean.colorNotFound", errorParams = new { ean = e } });

            return Ok(new { ok = true, data = new { ean = e, color } });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // ── API: Rework — ghi log audit trail (SM_LabelPvidEANLog). Front-end gọi tại mỗi điểm kết
    // thúc 1 lần thử trong Process (1 Check Work Order fail, 2 Check Color & EAN of The Gift Box
    // fail, hoặc 3 Print Label pass/fail) — LUÔN insert dòng MỚI, không tìm/ghi đè dòng cũ, để
    // giữ lại toàn bộ lịch sử mọi lần thử (kể cả FAIL), giống SM_SNLabelScanLog ở trạm SnLabel. ──

    [RequireFeature(SakuraFeatures.Rework)]
    [HttpPost("/api/sakura/rework/log-attempt")]
    public async Task<IActionResult> ReworkLogAttempt([FromBody] ReworkLogAttemptRequest req)
    {
        if (req == null || string.IsNullOrWhiteSpace(req.WorkOrder))
            return BadRequest(new { ok = false, error = "Thiếu Work Order.", errorCode = "workOrder.missing" });

        var entry = new LabelPvidEanLog
        {
            WorkOrder = req.WorkOrder.Trim(),
            Pvid = req.Pvid?.Trim(),
            WoColor = req.WoColor?.Trim(),
            EanRw = req.EanRw?.Trim(),
            EanGiftBox = req.EanGiftBox?.Trim(),
            EanColor = req.EanColor?.Trim(),
            Status = string.IsNullOrWhiteSpace(req.Status) ? "FAIL" : req.Status.Trim(),
            FailedStep = req.FailedStep,
            // Bảng này lưu giờ Trung Quốc (UTC+8) theo yêu cầu riêng — sớm hơn giờ Việt Nam
            // (UTC+7, VietnamNow()) đúng 1 tiếng. Khác với mọi log khác trong Sakura (SnLabel,
            // Laser, Middle...) đều lưu giờ Việt Nam.
            Timeline = SakuraService.VietnamNow().AddHours(1)
        };

        try
        {
            _db.LabelPvidEanLogs.Add(entry);
            await _db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            return StatusCode(500, BuildError(ex));
        }

        return Ok(new { ok = true, data = new { logId = entry.Id } });
    }

    // ── API: Rework — history (trang /sakura/rework/history), đọc từ SM_CartonUnpack_Log —
    // trạm Unpack/Repack mới (thay cho SM_LabelPvidEANLog của tính năng EAN/PVID Label cũ, tắt
    // đi nhưng KHÔNG xoá — GetReworkHistoryAsync/SM_LabelPvidEANLog vẫn còn nguyên trong service
    // nếu cần bật lại). ─────────────────────────────────────────────────────────────────────

    [RequireFeature(SakuraFeatures.ReworkHistory)]
    [HttpGet("/api/sakura/rework/history")]
    public async Task<IActionResult> ReworkHistory([FromQuery] DateTime? dateFrom, [FromQuery] DateTime? dateTo, [FromQuery] string? cartonNumber, [FromQuery] string? serialNumber, [FromQuery] string? reworkWorkOrder, [FromQuery] string? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var result = await _snLabel.GetUnpackHistoryAsync(dateFrom, dateTo, cartonNumber, serialNumber, reworkWorkOrder, status, page, pageSize);
        return Ok(new { ok = true, data = result });
    }

    // ── API: Rework — Unpack Carton (bước 1). Quét 1 Carton Number đã in để xem N serial hiện
    // có, rồi gỡ k serial ra rework — xem SakuraService.GetCartonForUnpackAsync/UnpackCartonSerialsAsync. ──

    [RequireFeature(SakuraFeatures.Rework)]
    [HttpGet("/api/sakura/rework/carton-lookup")]
    public async Task<IActionResult> UnpackCartonLookup([FromQuery] string cartonNumber)
    {
        try
        {
            var result = await _snLabel.GetCartonForUnpackAsync(cartonNumber);
            return Ok(new { ok = true, data = result });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.Rework)]
    [HttpPost("/api/sakura/rework/unpack")]
    public async Task<IActionResult> UnpackCarton([FromBody] UnpackCartonRequest req)
    {
        if (req == null || string.IsNullOrWhiteSpace(req.CartonNumber))
            return BadRequest(new { ok = false, error = "Thiếu Carton Number.", errorCode = "unpackCarton.cartonNumberMissing" });

        try
        {
            var result = await _snLabel.UnpackCartonSerialsAsync(req.CartonNumber, req.SerialNumbers ?? new List<string>());
            return Ok(new { ok = true, data = new { count = result.Count, serials = result.Select(x => x.SerialNumber) } });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(BuildError(ex));
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(BuildError(ex));
        }
    }

    // ── API: Rework — Repack Carton (bước 3). Quét lại ĐỦ N serial gốc của carton, in lại tem
    // Carton với Condition=Refurb + SKU/PVID/EAN theo Rework WO — xem
    // SakuraService.GetRepackStatusAsync/BuildRepackCartonZplAsync/RecordRepackResultAsync. ─────

    [RequireFeature(SakuraFeatures.Rework)]
    [HttpGet("/api/sakura/rework/repack-status")]
    public async Task<IActionResult> RepackStatus([FromQuery] string cartonNumber)
    {
        try
        {
            var result = await _snLabel.GetRepackStatusAsync(cartonNumber);
            return Ok(new { ok = true, data = result });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.Rework)]
    [HttpGet("/api/sakura/rework/verify-repack-serial")]
    public async Task<IActionResult> VerifyRepackSerial([FromQuery] string cartonNumber, [FromQuery] string serial)
    {
        bool ok = await _snLabel.VerifyRepackSerialAsync(cartonNumber, serial);
        if (!ok)
            return BadRequest(new { ok = false, error = $"Serial '{serial}' không thuộc Carton '{cartonNumber}'.", errorCode = "unpackCarton.serialNotInCarton", errorParams = new { serial, cartonNumber } });
        return Ok(new { ok = true });
    }

    [RequireFeature(SakuraFeatures.Rework)]
    [HttpPost("/api/sakura/rework/repack-print")]
    public async Task<IActionResult> RepackPrint([FromBody] RepackPrintRequest req)
    {
        if (req == null || string.IsNullOrWhiteSpace(req.CartonNumber) || string.IsNullOrWhiteSpace(req.ReworkWorkOrder))
            return BadRequest(new { ok = false, error = "Thiếu Carton Number hoặc Rework WO.", errorCode = "common.missingData" });

        try
        {
            var wo = await _viidoo.SearchAsync(req.ReworkWorkOrder.Trim());
            if (wo == null)
                return BadRequest(new { ok = false, error = $"Không tìm thấy Work Order '{req.ReworkWorkOrder}' trên Odoo.", errorCode = "workOrder.notFoundOdoo", errorParams = new { wo = req.ReworkWorkOrder } });

            string? ean = wo.ProductId is int productId ? await _viidoo.GetProductEanAsync(productId) : null;

            var result = await _snLabel.BuildRepackCartonZplAsync(req.CartonNumber, req.ScannedSerials ?? new List<string>(), wo.ProductCode ?? "", ean);
            return Ok(new
            {
                ok = true,
                zpl = result.Zpl,
                productCode = wo.ProductCode,
                ean,
                color = wo.Color,
                cartonDeliveryZpl = result.CartonDeliveryZpl,
                cartonDeliveryWarning = result.CartonDeliveryWarning
            });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(BuildError(ex));
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.Rework)]
    [HttpPost("/api/sakura/rework/repack-report-result")]
    public async Task<IActionResult> RepackReportResult([FromBody] RepackReportResultRequest req)
    {
        if (req == null || string.IsNullOrWhiteSpace(req.CartonNumber) || string.IsNullOrWhiteSpace(req.ReworkWorkOrder))
            return BadRequest(new { ok = false, error = "Thiếu dữ liệu.", errorCode = "common.missingData" });

        try
        {
            await _snLabel.RecordRepackResultAsync(req.CartonNumber, req.ReworkWorkOrder);
            return Ok(new { ok = true });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // Customer Unpack Check (/sakura/unpackcheck) — 2 tab:
    //   - "Reprint"     — Check & Reprint Giftbox: quét Carton Number + Serial Number, kiểm tra
    //                     SN thuộc đúng Carton rồi mới cho reprint tem SnLabel (dùng lại
    //                     MarkReprintedAsync/BuildConcatenatedZpl y hệt /api/sakura/snlabel/reprint).
    //   - "CartonCheck" — Check Cartonbox & SN Giftbox: quét Carton Number lấy danh sách SN, quét
    //                     lần lượt từng SN đối chiếu; quét đủ + tick Print thì reprint tem Carton
    //                     (dùng lại ReprintCartonLabelAsync — API reprint Carton đã có sẵn).
    // Toàn bộ audit trail ghi vào SM_CustomerUnpackCheck_Log (insert-only) qua LogUnpackCheckAsync.
    // ═══════════════════════════════════════════════════════════════════════════

    // Tab "CartonCheck" — load danh sách SN của 1 Carton Number để hiện mờ trên UI trước khi quét
    // từng cái. Không ghi log (chỉ là bước load, chưa phải 1 lần "check").
    [RequireFeature(SakuraFeatures.CustomerUnpackCheck)]
    [HttpGet("/api/sakura/unpackcheck/carton")]
    public async Task<IActionResult> UnpackCheckCarton([FromQuery] string cartonNumber)
    {
        try
        {
            await _snLabel.ValidateCartonInPalletUnboxAsync(cartonNumber);
            var result = await _snLabel.GetCartonForUnpackCheckAsync(cartonNumber);
            return Ok(new { ok = true, data = result });
        }
        catch (ArgumentException ex)
        {
            return NotFound(BuildError(ex));
        }
    }

    // Dùng chung cho cả 2 tab — kiểm tra 1 SN có thuộc đúng Carton Number vừa quét không, LUÔN ghi
    // 1 dòng log MỚI (kể cả FAIL) trước khi trả kết quả. "Carton Number không tồn tại" là lỗi
    // riêng (404, KHÔNG ghi log vì chưa có gì để check) — khác với "matched=false" (vẫn 200, đã
    // check xong, chỉ là không khớp).
    [RequireFeature(SakuraFeatures.CustomerUnpackCheck)]
    [HttpPost("/api/sakura/unpackcheck/verify")]
    public async Task<IActionResult> UnpackCheckVerify([FromBody] UnpackCheckVerifyRequest req)
    {
        if (req == null || string.IsNullOrWhiteSpace(req.CartonNumber) || string.IsNullOrWhiteSpace(req.SerialNumber))
            return BadRequest(new { ok = false, error = "Thiếu Carton Number hoặc Serial Number.", errorCode = "common.missingData" });

        string tab = req.Tab == "CartonCheck" ? "CartonCheck" : "Reprint";
        string carton = req.CartonNumber.Trim();
        string serial = req.SerialNumber.Trim();

        bool matched;
        try
        {
            matched = await _snLabel.VerifyUnpackCheckSerialAsync(carton, serial);
        }
        catch (ArgumentException ex)
        {
            return NotFound(BuildError(ex));
        }

        await _snLabel.LogUnpackCheckAsync(tab, carton, serial, matched ? "PASS" : "FAIL",
            matched ? null : $"Serial '{serial}' không thuộc Carton '{carton}'.", didPrint: false, printResult: null, performedBy: null);

        return Ok(new { ok = true, data = new UnpackCheckVerifyResultDto { Matched = matched, CartonNumber = carton, SerialNumber = serial } });
    }

    // Tab "Reprint" — SAU KHI UnpackCheckVerify đã trả matched=true, gọi endpoint này để thật sự
    // đánh dấu reprint (tăng ReprintCount) + lấy ZPL, y hệt /api/sakura/snlabel/reprint. Verify lại
    // 1 lần nữa ở server (phòng trường hợp FE gọi thẳng endpoint này bỏ qua bước verify).
    [RequireFeature(SakuraFeatures.CustomerUnpackCheck)]
    [HttpPost("/api/sakura/unpackcheck/reprint")]
    public async Task<IActionResult> UnpackCheckReprint([FromBody] UnpackCheckReprintRequest req)
    {
        if (req == null || string.IsNullOrWhiteSpace(req.CartonNumber) || string.IsNullOrWhiteSpace(req.SerialNumber))
            return BadRequest(new { ok = false, error = "Thiếu Carton Number hoặc Serial Number.", errorCode = "common.missingData" });

        string carton = req.CartonNumber.Trim();
        string serial = req.SerialNumber.Trim();

        bool matched;
        try
        {
            matched = await _snLabel.VerifyUnpackCheckSerialAsync(carton, serial);
        }
        catch (ArgumentException ex)
        {
            return NotFound(BuildError(ex));
        }
        if (!matched)
            return Conflict(new { ok = false, error = $"Serial '{serial}' không thuộc Carton '{carton}'.", errorCode = "unpackCheck.serialNotInCarton", errorParams = new { serial, cartonNumber = carton } });

        var row = await _snLabel.MarkReprintedAsync(serial, reprintedBy: null);
        if (row == null)
            return NotFound(new { ok = false, error = $"Không tìm thấy serial '{serial}' trong dữ liệu SN Label đã in.", errorCode = "reprint.notFound", errorParams = new { serial } });

        string template = await _snLabel.GetZplTemplateAsync("SnLabel");
        string zpl = SakuraService.BuildConcatenatedZpl(template, new[] { row.SerialNumber });

        return Ok(new
        {
            ok = true,
            data = new
            {
                row.SerialNumber,
                row.Variant,
                row.Color,
                row.ProductionLine,
                row.ProductionDate,
                row.WorkOrder,
                row.PrintedAt,
                row.ReprintCount,
                cartonNumber = carton,
                zpl
            }
        });
    }

    // Tab "CartonCheck" — quét đủ SN của carton + tick Print thì gọi endpoint này để reprint tem
    // Carton (dùng lại đúng logic ReprintCartonLabelAsync/nhánh ReworkWorkOrder của
    // /api/sakura/cartonsn/reprint/carton, chỉ khác là tra Id từ CartonNumber thay vì nhận thẳng Id).
    [RequireFeature(SakuraFeatures.CustomerUnpackCheck)]
    [HttpPost("/api/sakura/unpackcheck/reprint-carton")]
    public async Task<IActionResult> UnpackCheckReprintCarton([FromBody] UnpackCheckCartonReprintRequest req)
    {
        if (req == null || string.IsNullOrWhiteSpace(req.CartonNumber))
            return BadRequest(new { ok = false, error = "Thiếu Carton Number.", errorCode = "common.missingData" });

        try
        {
            int id = await _snLabel.GetCartonIdByCartonNumberAsync(req.CartonNumber);

            string? overrideSkuPvId = null;
            string? overrideEan = null;
            string? reworkWo = await _snLabel.GetCartonReworkWorkOrderAsync(id);
            if (!string.IsNullOrWhiteSpace(reworkWo))
            {
                var wo = await _viidoo.SearchAsync(reworkWo);
                if (wo == null || wo.ProductId is not int productId)
                    return BadRequest(new { ok = false, error = $"Không tìm thấy Rework Work Order '{reworkWo}' trên Odoo để in lại đúng tem carton này.", errorCode = "workOrder.notFoundOdoo", errorParams = new { wo = reworkWo } });

                overrideSkuPvId = wo.ProductCode ?? "";
                overrideEan = await _viidoo.GetProductEanAsync(productId);
            }

            var result = await _snLabel.ReprintCartonLabelAsync(id, overrideSkuPvId, overrideEan);
            return Ok(new { ok = true, data = result });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(BuildError(ex));
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(BuildError(ex));
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // Gọi SAU KHI trình duyệt đã gửi ZPL tới bridge cục bộ xong (thành công/thất bại/bỏ qua) —
    // server không biết máy in vật lý có in thành công hay không, phải đợi FE báo lại (đúng kiến
    // trúc "server never talks directly to a printer"). Ghi 1 dòng MỚI, không sửa dòng verify đã
    // ghi trước đó.
    [RequireFeature(SakuraFeatures.CustomerUnpackCheck)]
    [HttpPost("/api/sakura/unpackcheck/log-print")]
    public async Task<IActionResult> UnpackCheckLogPrint([FromBody] UnpackCheckLogPrintRequest req)
    {
        if (req == null || string.IsNullOrWhiteSpace(req.CartonNumber) || string.IsNullOrWhiteSpace(req.PrintResult))
            return BadRequest(new { ok = false, error = "Thiếu dữ liệu.", errorCode = "common.missingData" });

        string tab = req.Tab == "CartonCheck" ? "CartonCheck" : "Reprint";
        await _snLabel.LogUnpackCheckAsync(tab, req.CartonNumber.Trim(), req.SerialNumber, "PASS", null, didPrint: true, printResult: req.PrintResult.Trim(), performedBy: null);
        return Ok(new { ok = true });
    }

    [RequireFeature(SakuraFeatures.CustomerUnpackCheck)]
    [HttpPost("/api/sakura/unpackcheck/pallet-unbox")]
    public async Task<IActionResult> PalletUnboxRecord([FromBody] PalletUnboxRecordRequest req)
    {
        if (req == null || string.IsNullOrWhiteSpace(req.PalletNumber) || string.IsNullOrWhiteSpace(req.CartonNumber))
            return BadRequest(new { ok = false, error = "Thiếu Pallet Number hoặc Carton Number.", errorCode = "common.missingData" });

        try
        {
            await _snLabel.GetCartonForUnpackCheckAsync(req.CartonNumber);
            bool isNew = await _snLabel.LogPalletUnboxAsync(req.PalletNumber, req.CartonNumber, User.Identity?.Name);
            var session = await _snLabel.GetPalletUnboxSessionAsync(req.PalletNumber);
            return Ok(new { ok = true, data = session, isNew });
        }
        catch (SakuraValidationException ex) { return BadRequest(BuildError(ex)); }
        catch (ArgumentException ex) { return BadRequest(BuildError(ex)); }
    }

    [RequireFeature(SakuraFeatures.CustomerUnpackCheck)]
    [HttpDelete("/api/sakura/unpackcheck/pallet-unbox")]
    public async Task<IActionResult> PalletUnboxRemove([FromBody] PalletUnboxRecordRequest req)
    {
        if (req == null || string.IsNullOrWhiteSpace(req.PalletNumber) || string.IsNullOrWhiteSpace(req.CartonNumber))
            return BadRequest(new { ok = false, error = "Thiếu Pallet Number hoặc Carton Number.", errorCode = "common.missingData" });
        var session = await _snLabel.RemovePalletUnboxAsync(req.PalletNumber, req.CartonNumber);
        return Ok(new { ok = true, data = session });
    }

    [RequireFeature(SakuraFeatures.CustomerUnpackCheck)]
    [HttpGet("/api/sakura/unpackcheck/pallet-unbox")]
    public async Task<IActionResult> PalletUnboxSession([FromQuery] string palletNumber)
    {
        if (string.IsNullOrWhiteSpace(palletNumber))
            return BadRequest(new { ok = false, error = "Thiếu Pallet Number.", errorCode = "common.missingData" });

        var session = await _snLabel.GetPalletUnboxSessionAsync(palletNumber);
        return Ok(new { ok = true, data = session });
    }

    [RequireFeature(SakuraFeatures.CustomerUnpackCheck)]
    [HttpPost("/api/sakura/unpackcheck/replace")]
    public async Task<IActionResult> UnpackCheckReplace([FromBody] UnpackCheckReplaceRequest req)
    {
        if (req == null || string.IsNullOrWhiteSpace(req.CartonNumber) ||
            string.IsNullOrWhiteSpace(req.OldSerialNumber) || string.IsNullOrWhiteSpace(req.NewSerialNumber))
            return BadRequest(new { ok = false, error = "Thiếu CartonNumber, OldSerialNumber hoặc NewSerialNumber.", errorCode = "common.missingData" });
        try
        {
            string zpl = await _snLabel.ReplaceGiftboxAsync(req.CartonNumber, req.OldSerialNumber, req.NewSerialNumber, User.Identity?.Name);
            return Ok(new { ok = true, data = new { zpl, oldSerialNumber = req.OldSerialNumber.Trim(), newSerialNumber = req.NewSerialNumber.Trim() } });
        }
        catch (SakuraValidationException ex) { return BadRequest(BuildError(ex)); }
        catch (ArgumentException ex) { return BadRequest(BuildError(ex)); }
    }

    [RequireFeature(SakuraFeatures.CustomerUnpackCheck)]
    [HttpGet("/api/sakura/unpackcheck/pallet-replace-count")]
    public async Task<IActionResult> PalletReplaceCount([FromQuery] string palletNumber)
    {
        if (string.IsNullOrWhiteSpace(palletNumber))
            return BadRequest(new { ok = false, error = "Thiếu Pallet Number.", errorCode = "common.missingData" });
        int count = await _snLabel.GetPalletReplacementCountAsync(palletNumber);
        return Ok(new { ok = true, data = count });
    }

    [RequireFeature(SakuraFeatures.CustomerUnpackCheck)]
    [HttpGet("/api/sakura/unpackcheck/history")]
    public async Task<IActionResult> UnpackCheckHistoryApi(
        [FromQuery] DateTime? dateFrom, [FromQuery] DateTime? dateTo, [FromQuery] string? tab,
        [FromQuery] string? cartonNumber, [FromQuery] string? serialNumber,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var result = await _snLabel.GetUnpackCheckHistoryAsync(dateFrom, dateTo, tab, cartonNumber, serialNumber, page, pageSize);
        return Ok(new { ok = true, data = result });
    }

    [HttpGet("/api/sakura/unpackcheck/history/export")]
    public async Task<IActionResult> UnpackCheckHistoryExport(
        [FromQuery] DateTime? dateFrom, [FromQuery] DateTime? dateTo, [FromQuery] string? tab,
        [FromQuery] string? cartonNumber, [FromQuery] string? serialNumber)
    {
        var items = await _snLabel.GetUnpackCheckHistoryExportAsync(dateFrom, dateTo, tab, cartonNumber, serialNumber);
        return Ok(new { ok = true, data = items });
    }

    // ── API: ghi log 1 lần Check EAN bị FAIL ngay ở bước quét EAN — bước này chặn không cho
    // quét sang Serial Number nên KHÔNG đi qua verify-serial, phải ghi log riêng ở đây,
    // nếu không lần fail EAN sẽ mất dấu hoàn toàn trong SM_SNLabelScanLog. ─────────────────

    [RequireFeature(SakuraFeatures.SnLabel)]
    [HttpPost("/api/sakura/snlabel/log-ean-fail")]
    public async Task<IActionResult> LogEanFail([FromBody] SnLabelEanFailLogRequest req)
    {
        if (req == null || string.IsNullOrWhiteSpace(req.WorkOrder))
            return BadRequest(new { ok = false, error = "Thiếu Work Order.", errorCode = "workOrder.missing" });

        var logEntry = new SnLabelScanLog
        {
            WorkOrder = req.WorkOrder.Trim(),
            Ean = req.Ean?.Trim(),
            SerialNumber = "", // chưa quét tới Serial Number ở bước này
            Status = "FAIL",
            FailedStep = 1,
            // Log/audit trail thuần tuý -> lưu giờ Trung Quốc (UTC+8, sớm hơn giờ Việt Nam đúng
            // 1 tiếng) theo yêu cầu riêng. KHÔNG áp dụng cho dữ liệu nghiệp vụ thật (SnLabelPrint,
            // CartonSnScanLog...) — những bảng đó vẫn giữ nguyên giờ Việt Nam.
            Timeline = SakuraService.VietnamNow().AddHours(1)
        };

        try
        {
            _db.SnLabelScanLogs.Add(logEntry);
            await _db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            return StatusCode(500, BuildError(ex));
        }

        return Ok(new { ok = true, data = new { logId = logEntry.Id } });
    }

    // ── API: verify EAN + Color + Serial (Process: Check EAN -> Check Color & Serial
    // Number -> Print Label) — MỖI lần quét đều ghi 1 dòng MỚI vào SM_SNLabelScanLog (audit
    // trail đầy đủ, kể cả các lần FAIL — không ghi đè), trả về ZPL sẵn sàng in cho đúng
    // SerialNumber đã quét nếu pass hết 3 bước đầu. SM_SNLabelPrint (kho nhãn đã in thật +
    // tracking Reprint) chỉ nhận dòng mới ở ReportSnLabelPrintResult, sau khi in thành công. ──

    [RequireFeature(SakuraFeatures.SnLabel)]
    [HttpPost("/api/sakura/snlabel/verify-serial")]
    public async Task<IActionResult> VerifySnLabelSerial([FromBody] SnLabelVerifyRequest req)
    {
        if (req == null || string.IsNullOrWhiteSpace(req.SerialNumber))
            return BadRequest(new { ok = false, error = "Thiếu Serial Number.", errorCode = "serial.missing" });
        if (string.IsNullOrWhiteSpace(req.WorkOrder))
            return BadRequest(new { ok = false, error = "Thiếu Work Order.", errorCode = "workOrder.missing" });
        if (req.ProductId <= 0)
            return BadRequest(new { ok = false, error = "Thiếu Product ID — vui lòng lookup lại Work Order.", errorCode = "serial.missingProductId" });
        if (string.IsNullOrWhiteSpace(req.ExpectedColor))
            return BadRequest(new { ok = false, error = "Thiếu màu Work Order để đối chiếu.", errorCode = "serial.missingExpectedColor" });

        string serial = req.SerialNumber.Trim();
        string workOrder = req.WorkOrder.Trim();
        string ean = req.Ean?.Trim() ?? "";

        // Serial đã in THÀNH CÔNG trước đó (dòng trong SM_SNLabelPrint có Status = PASS, hoặc
        // NULL = dòng cũ từ flow tự sinh serial trước đây) -> chặn in trùng. Muốn in lại thì
        // phải qua tab Reprint (không đi qua endpoint này). Không được chặn theo kiểu "có dòng
        // là chặn" — dữ liệu cũ (trước khi tách SM_SNLabelScanLog) có thể còn sót dòng
        // FAIL/PENDING trong chính bảng này, không phải là "đã in".
        bool alreadyPrinted = await _db.SnLabelPrints.AnyAsync(x => x.SerialNumber == serial && (x.Status == null || x.Status == "PASS"));
        if (alreadyPrinted)
            return Conflict(new { ok = false, error = $"Serial '{serial}' đã được in trước đó.", errorCode = "serial.alreadyPrinted", errorParams = new { serial } });

        if (!SakuraService.TryParseSerialParts(serial, out string variant, out string line, out string runningNumber, out int runningNumberInt))
            return BadRequest(new { ok = false, error = $"Serial '{serial}' không đúng định dạng.", errorCode = "serial.invalidFormat", errorParams = new { serial } });

        int? failedStep = null;
        string? failMessage = null;
        bool eanOk, colorOk = false;

        // Bước 1: Check EAN — đối chiếu lại với Odoo (không tin mã client đã tự so khớp trước đó).
        string? realEan;
        try
        {
            realEan = await _viidoo.GetProductEanAsync(req.ProductId);
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
        eanOk = !string.IsNullOrEmpty(realEan) && string.Equals(realEan!.Trim(), ean, StringComparison.OrdinalIgnoreCase);
        if (!eanOk)
        {
            failedStep = 1;
            failMessage = "Mã EAN không khớp với Work Order.";
        }

        // Bước 2: Check Color — màu embed trong Serial (theo TryResolveColorFromSerial) phải
        // khớp màu của Work Order.
        if (failedStep == null)
        {
            string? serialColor = await _snLabel.TryResolveColorFromSerialAsync(serial);
            colorOk = serialColor != null && string.Equals(serialColor, req.ExpectedColor.Trim(), StringComparison.OrdinalIgnoreCase);
            if (!colorOk)
            {
                failedStep = 2;
                failMessage = "Màu của Serial không khớp với Work Order.";
            }
        }

        // failedStep 1/2 dừng ở đây — bước "Enter Production Result" (Process step 3, chia
        // nhỏ 3.1 Check / 3.2 Enter) và Print Label (step 4) đi qua 2 endpoint riêng
        // (EnterProductionResult / report-print-result) để Try Again có thể retry ĐÚNG 1 bước
        // đang fail, không phải chạy lại từ đầu (EAN/Color check ở trên là tất định).
        string status = failedStep != null ? "FAIL" : "PENDING";
        string zpl = "";
        if (failedStep == null)
        {
            string template = await _snLabel.GetZplTemplateAsync("SnLabel");
            zpl = SakuraService.BuildConcatenatedZpl(template, new[] { serial });
        }

        // Luôn insert dòng MỚI — không tìm/ghi đè dòng cũ, để giữ lại toàn bộ lịch sử mọi
        // lần quét (kể cả các lần FAIL trước đó của cùng 1 serial).
        var logEntry = new SnLabelScanLog
        {
            WorkOrder = workOrder,
            Ean = ean,
            SerialNumber = serial,
            Model = SakuraService.Model,
            Variant = variant,
            Color = req.ExpectedColor.Trim(),
            ProductionLine = line,
            RunningNumber = runningNumber,
            RunningNumberInt = runningNumberInt,
            Status = status,
            FailedStep = failedStep,
            // Log/audit trail thuần tuý -> lưu giờ Trung Quốc (UTC+8), xem chú thích ở LogEanFail.
            Timeline = SakuraService.VietnamNow().AddHours(1)
        };

        try
        {
            _db.SnLabelScanLogs.Add(logEntry);
            await _db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            return StatusCode(500, BuildError(ex));
        }

        return Ok(new
        {
            ok = true,
            data = new
            {
                serialNumber = serial,
                status,
                failedStep,
                failMessage,
                eanOk,
                colorOk,
                logId = logEntry.Id,
                zpl
            }
        });
    }

    // ── API: SN Label Quick — EAN lookup (KHÔNG qua Work Order/Odoo) ────────────────────────
    // Trang Quick Check SN (/sakura/snlabel/quick) chỉ quét EAN + Serial, không nhập Work Order
    // nữa — màu mong đợi tra thẳng từ EAN qua SM_Sakura_ProductVariant (nguồn EAN<->Color duy
    // nhất, xem SerialConfigService.TryResolveColorFromEanAsync), không cần gọi Odoo.
    [RequireFeature(SakuraFeatures.SnLabelReprint)]
    [HttpGet("/api/sakura/snlabel/quick/ean-lookup")]
    public async Task<IActionResult> QuickEanLookup([FromQuery] string ean)
    {
        if (string.IsNullOrWhiteSpace(ean))
            return BadRequest(new { ok = false, error = "Thiếu EAN.", errorCode = "ean.missing" });

        string trimmedEan = ean.Trim();
        string? color = await _serialConfig.TryResolveColorFromEanAsync(trimmedEan);
        if (color == null)
            return BadRequest(new { ok = false, error = $"Không tìm thấy màu ứng với EAN '{trimmedEan}'.", errorCode = "quickEan.notFound", errorParams = new { ean = trimmedEan } });

        return Ok(new { ok = true, data = new { ean = trimmedEan, color } });
    }

    // ── API: SN Label — Quick Check & Print (chữa cháy, /sakura/snlabel/quick) ──────────────
    // Bản rút gọn của VerifySnLabelSerial ở trên: CHỈ check EAN (đối chiếu SM_Sakura_ProductVariant,
    // KHÔNG qua Odoo/Work Order nữa) + Check màu (embed trong Serial) rồi trả ZPL ngay nếu pass.
    // KHÔNG có bước Enter Production Result (step 3 cũ), KHÔNG check trùng serial đã in, và KHÔNG
    // ghi bất kỳ dòng nào vào SM_SNLabelScanLog/SM_SNLabelPrint — endpoint này chỉ đọc (DB config +
    // ZPL template), không ghi DB. Vì bỏ qua toàn bộ chặn trùng/lịch sử nên chỉ dành cho
    // LineLeader/Admin (SnLabelReprint) — xem SnLabelQuickIndex().
    [RequireFeature(SakuraFeatures.SnLabelReprint)]
    [HttpPost("/api/sakura/snlabel/quick-check")]
    public async Task<IActionResult> QuickCheckSnLabel([FromBody] SnLabelQuickCheckRequest req)
    {
        if (req == null || string.IsNullOrWhiteSpace(req.SerialNumber))
            return BadRequest(new { ok = false, error = "Thiếu Serial Number.", errorCode = "serial.missing" });
        if (string.IsNullOrWhiteSpace(req.Ean))
            return BadRequest(new { ok = false, error = "Thiếu EAN.", errorCode = "ean.missing" });

        string serial = req.SerialNumber.Trim();
        string ean = req.Ean.Trim();

        if (!SakuraService.TryParseSerialParts(serial, out _, out _, out _, out _))
            return BadRequest(new { ok = false, error = $"Serial '{serial}' không đúng định dạng.", errorCode = "serial.invalidFormat", errorParams = new { serial } });

        string? expectedColor = await _serialConfig.TryResolveColorFromEanAsync(ean);
        bool eanOk = expectedColor != null;
        if (!eanOk)
            return Ok(new { ok = true, data = new { serialNumber = serial, status = "FAIL", failedStep = (int?)1, eanOk = false, colorOk = false, zpl = "" } });

        string? serialColor = await _snLabel.TryResolveColorFromSerialAsync(serial);
        bool colorOk = serialColor != null && string.Equals(serialColor, expectedColor, StringComparison.OrdinalIgnoreCase);
        if (!colorOk)
            return Ok(new { ok = true, data = new { serialNumber = serial, status = "FAIL", failedStep = (int?)2, eanOk = true, colorOk = false, zpl = "" } });

        string template = await _snLabel.GetZplTemplateAsync("SnLabel");
        string zpl = SakuraService.BuildConcatenatedZpl(template, new[] { serial });

        return Ok(new { ok = true, data = new { serialNumber = serial, status = "PASS", failedStep = (int?)null, eanOk = true, colorOk = true, zpl } });
    }

    // Lấy số thứ tự WO con lớn nhất HIỆN CÓ (chưa +1) của master_wo_code này từ
    // SVN_ProductionInputLogs — dùng để tính subName tiếp theo cho bước Enter Production
    // Result. Giống hệt BackPanelController.GetCurrentMaxSubNameSuffixAsync (trạm Laser).
    private async Task<int> GetCurrentMaxSubNameSuffixAsync(string masterWoCode)
    {
        return await _db.Database
            .SqlQuery<int>($@"
                SELECT ISNULL(MAX(
                    CASE WHEN CHARINDEX('-', REVERSE(wo_code)) > 0
                         THEN TRY_CAST(RIGHT(wo_code, CHARINDEX('-', REVERSE(wo_code)) - 1) AS INT)
                         ELSE NULL END
                ), 0) AS Value
                FROM [svn_pentaho].[dbo].[SVN_ProductionInputLogs]
                WHERE master_wo_code = {masterWoCode}")
            .SingleAsync();
    }

    // Lấy số thứ tự WO con lớn nhất hiện có của master_wo_code này, +1, để tính subName tiếp
    // theo ("{masterWoCode}-{max+1:000}"). Ném exception nếu query fail — caller phải dừng lại,
    // không được tự đoán subName khi mất kết nối DB.
    private async Task<string> BuildNextSubNameAsync(string masterWoCode)
    {
        int maxSuffix = await GetCurrentMaxSubNameSuffixAsync(masterWoCode);
        return $"{masterWoCode}-{(maxSuffix + 1):D3}";
    }

    // ── API: Process step 3 "Enter Production Result" — chỉ gọi sau khi verify-serial trả
    // status="PENDING" (đã pass Check EAN + Check Color + Check Serial) với đúng logId vừa
    // tạo. Tách riêng khỏi verify-serial để Try Again khi bước này fail chỉ cần gọi lại ĐÚNG
    // endpoint này (không phải verify lại EAN/Color/Serial — vốn đã pass và tất định). ─────

    [RequireFeature(SakuraFeatures.SnLabel)]
    [HttpPost("/api/sakura/snlabel/enter-production-result")]
    public async Task<IActionResult> EnterProductionResult([FromBody] SnLabelEnterProductionResultRequest req)
    {
        if (req == null)
            return BadRequest(new { ok = false, error = "Thiếu dữ liệu.", errorCode = "common.missingData" });
        if (string.IsNullOrWhiteSpace(req.WorkOrder) || string.IsNullOrWhiteSpace(req.SerialNumber))
            return BadRequest(new { ok = false, error = "Thiếu Work Order hoặc Serial Number.", errorCode = "common.missingData" });

        var entry = await _db.SnLabelScanLogs.FindAsync(req.LogId);
        if (entry == null)
            return NotFound(new { ok = false, error = $"Không tìm thấy log Id={req.LogId}.", errorCode = "common.missingData" });

        string workOrder = req.WorkOrder.Trim();
        string serial = req.SerialNumber.Trim();

        // Bước 3.1: Check đã nhập KQSX (ProductionInputLog) cho serial này chưa — dùng
        // CheckLotSerialFG của trạm Laser, ĐÚNG ý nghĩa gốc của nó (ok=true nghĩa là CHƯA
        // nhập). Khác trạm Laser: ở đây "đã nhập rồi" (ok=false) là FAIL — vì trạm SnLabel tự
        // đảm nhiệm việc nhập, không cần chờ trạm khác — trạng thái vĩnh viễn với serial này
        // (không khoá Try Again, chỉ xóa Serial Number rồi cho quét serial tiếp theo ngay, EAN
        // giữ nguyên — xem $btnSnlTryAgain/restartSerialOnly phía client).
        var checkResult = await _productionApi.CheckLotSerialFgAsync(req.ProductId, serial);
        if (!checkResult.Ok)
        {
            entry.Status = "FAIL";
            entry.FailedStep = 5; // 3.1 — xem chú thích FailedStep ở SnLabelScanLog.
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                return StatusCode(500, BuildError(ex));
            }

            return Ok(new
            {
                ok = true,
                data = new { checkResultOk = false, checkResultMessage = checkResult.Message, failedStep = 5, logId = entry.Id }
            });
        }

        // Bước 3.2: Nhập KQSX — "products" phải kèm 1 phần tử tự tham chiếu chính sản
        // phẩm/serial đang xử lý (yêu cầu riêng của API cho trạm này, khác trạm Laser).
        string? subName = null;
        const int maxAttempts = 3;
        Exception? lastEx = null;
        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                subName = await BuildNextSubNameAsync(workOrder);
                lastEx = null;
                break;
            }
            catch (Exception ex)
            {
                lastEx = ex;
                if (attempt < maxAttempts) await Task.Delay(1000);
            }
        }

        bool inputResultOk;
        string? inputResultMessage = null;
        if (lastEx != null)
        {
            Console.WriteLine($"[Sakura] Loi query SVN_ProductionInputLogs de tinh subName (sau {maxAttempts} lan thu): {lastEx.Message}");
            inputResultOk = false;
            inputResultMessage = "Không lấy được số thứ tự WO từ database.";
        }
        else
        {
            var inputResult = await _productionApi.InputProductionResultLogAsync(
                workOrder, subName!, serial, req.ProductId, req.TotalQuantity ?? 0,
                new[] { new ProductionResultProduct { Product_id = req.ProductId, Has_tracking = "serial", Serial_code = serial } });
            inputResultOk = inputResult.Ok;
            inputResultMessage = inputResult.Message;
            if (!inputResult.Ok) subName = null; // API nhập fail -> không tính là đã dùng subName này.
        }

        entry.ProductionResultSubName = subName;
        entry.Status = inputResultOk ? "PENDING" : "FAIL";
        entry.FailedStep = inputResultOk ? null : 6; // 3.2 — xem chú thích FailedStep ở SnLabelScanLog.

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            return StatusCode(500, BuildError(ex));
        }

        return Ok(new
        {
            ok = true,
            data = new
            {
                checkResultOk = true,
                inputResultOk,
                inputResultMessage,
                subName,
                failedStep = entry.FailedStep,
                logId = entry.Id
            }
        });
    }

    // ── API: trình duyệt báo kết quả in nhãn cục bộ qua bridge — chỉ gọi sau khi
    // verify-serial trả status="PENDING" (đã pass Check EAN + Check Color + Check Serial).
    // Cập nhật dòng log (logId) + nếu in thành công, tạo luôn dòng "đã in thật" trong
    // SM_SNLabelPrint (kho nhãn, dùng cho tính remaining quantity + tracking Reprint). ──────

    [RequireFeature(SakuraFeatures.SnLabel)]
    [HttpPost("/api/sakura/snlabel/report-print-result")]
    public async Task<IActionResult> ReportSnLabelPrintResult([FromBody] SnLabelReportPrintResultRequest req)
    {
        if (req == null)
            return BadRequest(new { ok = false, error = "Thiếu dữ liệu.", errorCode = "common.missingData" });

        var entry = await _db.SnLabelScanLogs.FindAsync(req.LogId);
        if (entry == null)
            return NotFound(new { ok = false, error = $"Không tìm thấy log Id={req.LogId}.", errorCode = "common.missingData" });

        entry.Status = req.Success ? "PASS" : "FAIL";
        entry.FailedStep = req.Success ? null : 4;

        if (req.Success)
        {
            _db.SnLabelPrints.Add(new SnLabelPrint
            {
                SerialNumber = entry.SerialNumber,
                Model = entry.Model ?? SakuraService.Model,
                Variant = entry.Variant ?? "",
                Color = entry.Color ?? "",
                ProductionLine = entry.ProductionLine ?? "",
                ProductionDate = SakuraService.VietnamNow().AddHours(1).Date,
                RunningNumber = entry.RunningNumber ?? "",
                RunningNumberInt = entry.RunningNumberInt ?? 0,
                PrintedAt = SakuraService.VietnamNow().AddHours(1),
                BatchId = Guid.NewGuid(),
                WorkOrder = entry.WorkOrder,
                Ean = entry.Ean,
                Status = "PASS",
                FailedStep = null
            });
        }

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            return StatusCode(500, BuildError(ex));
        }

        return Ok(new { ok = true });
    }

    // ── API: print ────────────────────────────────────────────────────────────

    [RequireFeature(SakuraFeatures.SnLabel)]
    [HttpPost("/api/sakura/snlabel/print")]
    public async Task<IActionResult> Print([FromBody] SnLabelPrintRequest req)
    {
        if (req == null)
            return BadRequest(new { ok = false, error = "Thiếu dữ liệu.", errorCode = "common.missingData" });

        // Không tin số lượng WO mà client gửi lên — tự tra lại tổng số lượng thật từ
        // Odoo ngay lúc in, để không ai (kể cả gọi thẳng API, bỏ qua UI) có thể né
        // giới hạn "còn lại bao nhiêu" của Work Order.
        int? workOrderTotalQuantity = null;
        if (!string.IsNullOrWhiteSpace(req.WorkOrder))
        {
            try
            {
                var woResult = await _viidoo.SearchAsync(req.WorkOrder.Trim());
                if (woResult == null || woResult.Quantity is not decimal woQty || woQty < 1)
                {
                    string wo = req.WorkOrder.Trim();
                    return BadRequest(new { ok = false, error = $"Không xác định được tổng số lượng của Work Order '{wo}'.", errorCode = "workOrder.totalUnavailable", errorParams = new { wo } });
                }
                workOrderTotalQuantity = (int)woQty;
            }
            catch (Exception ex)
            {
                return BadRequest(BuildError(ex));
            }
        }

        List<SnLabelPrint> rows;
        try
        {
            rows = await _snLabel.GenerateNextSerialsAsync(req.Date, req.Variant, req.Line, req.Quantity, req.PrintedBy, req.WorkOrder, workOrderTotalQuantity);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(BuildError(ex));
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(BuildError(ex));
        }

        string template = await _snLabel.GetZplTemplateAsync("SnLabel");
        string zpl = SakuraService.BuildConcatenatedZpl(template, rows.Select(r => r.SerialNumber));
        string printMode = _config["Sakura:SnLabel:PrintMode"] ?? "FileDownload";

        var response = new SnLabelPrintResponse
        {
            Ok = true,
            BatchId = rows[0].BatchId,
            Serials = rows.Select(r => new SnLabelSerialDto
            {
                SerialNumber = r.SerialNumber,
                RunningNumber = r.RunningNumber,
                RunningNumberInt = r.RunningNumberInt
            }).ToList(),
            Zpl = zpl,
            PrintMode = printMode
        };

        if (string.Equals(printMode, "DirectTcp", StringComparison.OrdinalIgnoreCase))
        {
            string printerIp = _config["Sakura:SnLabel:PrinterIp"] ?? "";
            int printerPort = int.TryParse(_config["Sakura:SnLabel:PrinterPort"], out var p) ? p : 9100;

            if (string.IsNullOrWhiteSpace(printerIp))
            {
                response.DirectPrintSent = false;
                response.DirectPrintError = "Chưa cấu hình IP máy in (Sakura:SnLabel:PrinterIp trong appsettings.json).";
            }
            else
            {
                try
                {
                    await _snLabel.SendZplAsync(printerIp, printerPort, zpl);
                    response.DirectPrintSent = true;
                }
                catch (Exception ex)
                {
                    response.DirectPrintSent = false;
                    response.DirectPrintError = ex.Message;
                }
            }
        }

        return Ok(response);
    }

    // ── API: reprint by serial (Manual mode) ────────────────────────────────────

    [RequireFeature(SakuraFeatures.SnLabelReprint)]
    [HttpGet("/api/sakura/snlabel/reprint")]
    public async Task<IActionResult> Reprint([FromQuery] string serialNumber)
    {
        if (string.IsNullOrWhiteSpace(serialNumber))
            return BadRequest(new { ok = false, error = "Thiếu Serial Number.", errorCode = "reprint.missingSerial" });

        // Đánh dấu reprint ngay trên dòng gốc (tăng ReprintCount, ghi lại thời điểm) —
        // không tạo dòng mới nên không đụng tới bộ đếm RunningNumber.
        var row = await _snLabel.MarkReprintedAsync(serialNumber, reprintedBy: null);
        if (row == null)
        {
            string sn = serialNumber.Trim();
            return NotFound(new { ok = false, error = $"Không tìm thấy serial '{sn}'.", errorCode = "reprint.notFound", errorParams = new { serial = sn } });
        }

        string template = await _snLabel.GetZplTemplateAsync("SnLabel");
        string zpl = SakuraService.BuildConcatenatedZpl(template, new[] { row.SerialNumber });

        return Ok(new
        {
            ok = true,
            data = new
            {
                row.SerialNumber,
                row.Variant,
                row.Color,
                row.ProductionLine,
                row.ProductionDate,
                row.WorkOrder,
                row.PrintedAt,
                row.ReprintCount,
                zpl
            }
        });
    }

    // ── API: SN Label — reprint dưới Rework WO (mode "Rework" ở trang /sakura/snlabel). Reprint
    // tem gift box Y NGUYÊN nội dung cho 1 serial đã qua Unpack (đang chờ rework ở
    // /sakura/rework) — gắn ReworkWorkOrder trên dòng SnLabelPrint, insert 1 dòng vào
    // SM_SerialNumber_Rework TRƯỚC khi nhập kết quả sản xuất dưới Rework WO (hệ thống nhập kết
    // quả sản xuất bên ngoài tự check bảng đó để bỏ qua validate trùng serial), rồi chuyển dòng
    // Unpack Log tương ứng UNPACKED -> REWORKED. ───────────────────────────────────────────────

    // Ghi 1 dòng MỚI vào SM_SNLabelScanLog cho lần thử Rework này — cùng bảng/cùng quy ước
    // FailedStep với luồng Work Order bình thường (1=Check EAN, 2=Check Color, 4=Print Label,
    // 6=nhập KQSX lỗi) để trang /sakura/snlabel/history hiển thị đúng nhãn có sẵn, không cần
    // sửa gì thêm ở đó. Trả về entity đã lưu (có Id) để các bước sau (retry KQSX/report kết quả
    // in) cập nhật TẠI CHỖ, không insert dòng mới — đúng 1 dòng/1 lần thử, y hệt verify-serial.
    private async Task<SnLabelScanLog> LogReworkAttemptAsync(string reworkWo, string? ean, string serial, string? color, string status, int? failedStep)
    {
        SakuraService.TryParseSerialParts(serial, out string variant, out string line, out string runningNumber, out int runningNumberInt);
        var entry = new SnLabelScanLog
        {
            WorkOrder = reworkWo,
            Ean = ean,
            SerialNumber = serial,
            Model = SakuraService.Model,
            Variant = variant,
            Color = color,
            ProductionLine = line,
            RunningNumber = runningNumber,
            RunningNumberInt = runningNumberInt,
            Status = status,
            FailedStep = failedStep,
            Timeline = SakuraService.VietnamNow().AddHours(1)
        };
        _db.SnLabelScanLogs.Add(entry);
        await _db.SaveChangesAsync();
        return entry;
    }

    [RequireFeature(SakuraFeatures.SnLabelReprint)]
    [HttpPost("/api/sakura/snlabel/rework-reprint")]
    public async Task<IActionResult> ReworkReprintSnLabel([FromBody] ReworkReprintRequest req)
    {
        if (req == null || string.IsNullOrWhiteSpace(req.SerialNumber) || string.IsNullOrWhiteSpace(req.ReworkWorkOrder))
            return BadRequest(new { ok = false, error = "Thiếu Serial Number hoặc Rework WO.", errorCode = "common.missingData" });

        string serial = req.SerialNumber.Trim();
        string reworkWo = req.ReworkWorkOrder.Trim();
        string scannedEan = (req.Ean ?? "").Trim();

        var pending = await _snLabel.FindPendingUnpackLogAsync(serial);
        if (pending == null)
            return BadRequest(new { ok = false, error = $"Serial '{serial}' chưa được Unpack hoặc đã qua Rework rồi.", errorCode = "unpackCarton.serialNotPending", errorParams = new { serial } });

        var wo = await _viidoo.SearchAsync(reworkWo);
        if (wo == null || wo.ProductId is not int productId)
            return BadRequest(new { ok = false, error = $"Không tìm thấy Work Order '{reworkWo}' trên Odoo.", errorCode = "workOrder.notFoundOdoo", errorParams = new { wo = reworkWo } });

        // Re-check EAN ngay tại server (không tin riêng client đã so khớp) — giống bước Check EAN
        // của tab Work Order (verify-serial), áp dụng cho đúng Rework WO đang dùng.
        string? realEan = await _viidoo.GetProductEanAsync(productId);
        if (string.IsNullOrEmpty(realEan) || !string.Equals(realEan.Trim(), scannedEan, StringComparison.OrdinalIgnoreCase))
        {
            await LogReworkAttemptAsync(reworkWo, scannedEan, serial, wo.Color, "FAIL", 1);
            return BadRequest(new { ok = false, error = $"EAN '{scannedEan}' không khớp với Rework WO '{reworkWo}'.", errorCode = "rework.eanMismatch", errorParams = new { ean = scannedEan, expected = realEan ?? "" } });
        }

        // Check Color — màu embed trong Serial (theo TryResolveColorFromSerial) phải khớp màu của
        // Rework WO, giống hệt Bước 2 "Check Color" của luồng verify-serial thông thường. EAN đúng
        // không đủ đảm bảo — quét nhầm 1 serial khác màu (nhưng gõ đúng EAN theo trí nhớ) vẫn phải
        // bị chặn ở đây.
        string? serialColor = await _snLabel.TryResolveColorFromSerialAsync(serial);
        if (serialColor == null || !string.Equals(serialColor, wo.Color, StringComparison.OrdinalIgnoreCase))
        {
            await LogReworkAttemptAsync(reworkWo, scannedEan, serial, wo.Color, "FAIL", 2);
            return BadRequest(new { ok = false, error = $"Màu của Serial '{serial}' ({serialColor ?? "?"}) không khớp với Rework WO '{reworkWo}' ({wo.Color}).", errorCode = "rework.colorMismatch", errorParams = new { serial, actual = serialColor ?? "", expected = wo.Color ?? "" } });
        }

        var printRow = await _snLabel.MarkReworkedReprintAsync(serial, reworkWo, reprintedBy: null);
        if (printRow == null)
            return NotFound(new { ok = false, error = $"Không tìm thấy tem SN Label đã in cho serial '{serial}'.", errorCode = "reprint.notFound", errorParams = new { serial } });

        // Insert TRƯỚC khi gọi bước nhập kết quả sản xuất, đúng yêu cầu.
        _db.SerialNumberReworks.Add(new SerialNumberRework
        {
            WorkOrder = reworkWo,
            SerialNumber = serial,
            CreatedAt = SakuraService.VietnamNow().AddHours(1),
            ReworkType = wo.DropReworkType
        });
        await _db.SaveChangesAsync();

        // EAN + Color đã pass -> ghi 1 dòng PENDING (giống verify-serial thường), các bước sau
        // (retry KQSX / report kết quả in) cập nhật TIẾP trên đúng dòng này, không insert mới.
        var logEntry = await LogReworkAttemptAsync(reworkWo, scannedEan, serial, wo.Color, "PENDING", null);

        // Nhập kết quả sản xuất dưới Rework WO — KHÔNG gọi CheckLotSerialFgAsync (bỏ qua bước
        // Check trùng): serial này chắc chắn đã có bản ghi KQSX từ lần sản xuất gốc (đó là lý do
        // nó tồn tại để rework), Check trùng chắc chắn sẽ báo "đã nhập" và chặn mất Input. Gọi
        // thẳng InputProductionResultLogAsync để thêm 1 bản ghi KQSX MỚI song song, dưới Rework
        // WO (khác WO gốc) — dòng vừa insert vào SM_SerialNumber_Rework ở trên là để hệ thống
        // nhập KQSX bên ngoài (nếu có validate trùng ở phía họ) biết đây là serial rework hợp lệ.
        // Fail ở đây -> giống bước 3.2 của luồng thường: KHOÁ lại (Try Again/Skip phía client),
        // KHÔNG cho in tem cho tới khi KQSX vào được (hoặc Skip bỏ qua serial này).
        bool inputResultOk;
        string? inputResultMessage;
        try
        {
            string subName = await BuildNextSubNameAsync(reworkWo);
            var inputResult = await _productionApi.InputProductionResultLogAsync(
                reworkWo, subName, serial, productId, 0,
                new[] { new ProductionResultProduct { Product_id = productId, Has_tracking = "serial", Serial_code = serial } });
            inputResultOk = inputResult.Ok;
            inputResultMessage = inputResult.Message;
        }
        catch (Exception ex)
        {
            inputResultOk = false;
            inputResultMessage = ex.Message;
        }

        if (!inputResultOk)
        {
            logEntry.Status = "FAIL";
            logEntry.FailedStep = 6;
            await _db.SaveChangesAsync();
        }

        // KHÔNG đánh dấu REWORKED ở đây — trình duyệt còn phải gửi ZPL tới bridge cục bộ mới
        // thật sự "in xong". Chỉ chuyển UNPACKED -> REWORKED sau khi client báo in THÀNH CÔNG
        // qua /api/sakura/snlabel/rework-reprint-report-result (xem ReworkReprintReportResult).
        // In lỗi thì Unpack Log giữ nguyên UNPACKED, operator quét lại đúng serial này để thử
        // lại là an toàn (gọi lại endpoint này không phá dữ liệu gì, chỉ tăng ReprintCount/insert
        // thêm dòng SM_SerialNumber_Rework).
        string reworkTemplate = await _snLabel.GetZplTemplateAsync("SnLabel");
        string reworkZpl = SakuraService.BuildConcatenatedZpl(reworkTemplate, new[] { serial });

        return Ok(new
        {
            ok = true,
            data = new
            {
                serialNumber = serial,
                reworkWorkOrder = reworkWo,
                printRow.Color,
                printRow.ReprintCount,
                inputResultOk,
                inputResultMessage,
                unpackLogId = pending.Id,
                logId = logEntry.Id,
                zpl = reworkZpl
            }
        });
    }

    // ── API: retry riêng bước nhập KQSX (3.2) khi lần đầu fail — KHÔNG re-check EAN/Color (đã
    // pass, tất định), KHÔNG insert lại SM_SerialNumber_Rework (đã có từ lần gọi rework-reprint
    // đầu tiên) — chỉ gọi lại InputProductionResultLogAsync, cập nhật TẠI CHỖ dòng log (logId)
    // đã tạo ở ReworkReprintSnLabel. ─────────────────────────────────────────────────────────────

    [RequireFeature(SakuraFeatures.SnLabelReprint)]
    [HttpPost("/api/sakura/snlabel/rework-reprint-retry-kqsx")]
    public async Task<IActionResult> ReworkRetryKqsx([FromBody] ReworkRetryKqsxRequest req)
    {
        if (req == null || req.LogId <= 0 || string.IsNullOrWhiteSpace(req.SerialNumber) || string.IsNullOrWhiteSpace(req.ReworkWorkOrder))
            return BadRequest(new { ok = false, error = "Thiếu dữ liệu.", errorCode = "common.missingData" });

        var entry = await _db.SnLabelScanLogs.FindAsync(req.LogId);
        if (entry == null)
            return NotFound(new { ok = false, error = $"Không tìm thấy log Id={req.LogId}.", errorCode = "common.missingData" });

        string serial = req.SerialNumber.Trim();
        string reworkWo = req.ReworkWorkOrder.Trim();

        var wo = await _viidoo.SearchAsync(reworkWo);
        if (wo == null || wo.ProductId is not int productId)
            return BadRequest(new { ok = false, error = $"Không tìm thấy Work Order '{reworkWo}' trên Odoo.", errorCode = "workOrder.notFoundOdoo", errorParams = new { wo = reworkWo } });

        bool inputResultOk;
        string? inputResultMessage;
        try
        {
            string subName = await BuildNextSubNameAsync(reworkWo);
            var inputResult = await _productionApi.InputProductionResultLogAsync(
                reworkWo, subName, serial, productId, 0,
                new[] { new ProductionResultProduct { Product_id = productId, Has_tracking = "serial", Serial_code = serial } });
            inputResultOk = inputResult.Ok;
            inputResultMessage = inputResult.Message;
        }
        catch (Exception ex)
        {
            inputResultOk = false;
            inputResultMessage = ex.Message;
        }

        entry.Status = inputResultOk ? "PENDING" : "FAIL";
        entry.FailedStep = inputResultOk ? null : 6;
        await _db.SaveChangesAsync();

        return Ok(new { ok = true, data = new { inputResultOk, inputResultMessage } });
    }

    // ── API: báo kết quả in thật của rework-reprint (SAU KHI trình duyệt gửi ZPL tới bridge cục
    // bộ) — CHỈ khi Success mới chuyển Unpack Log UNPACKED -> REWORKED + chốt log Status=PASS.
    // In lỗi thì log Status=FAIL/FailedStep=4 (giống "Print Label" của luồng thường) nhưng Unpack
    // Log vẫn giữ UNPACKED — xem chú thích ở ReworkReprintSnLabel. ─────────────────────────────

    [RequireFeature(SakuraFeatures.SnLabelReprint)]
    [HttpPost("/api/sakura/snlabel/rework-reprint-report-result")]
    public async Task<IActionResult> ReworkReprintReportResult([FromBody] ReworkReprintReportResultRequest req)
    {
        if (req == null || req.UnpackLogId <= 0 || string.IsNullOrWhiteSpace(req.ReworkWorkOrder))
            return BadRequest(new { ok = false, error = "Thiếu dữ liệu.", errorCode = "common.missingData" });

        var entry = await _db.SnLabelScanLogs.FindAsync(req.LogId);
        if (entry != null)
        {
            entry.Status = req.Success ? "PASS" : "FAIL";
            entry.FailedStep = req.Success ? null : 4;
        }

        if (!req.Success)
        {
            await _db.SaveChangesAsync();
            return Ok(new { ok = true, data = new { marked = false } });
        }

        try
        {
            string reworkWo = req.ReworkWorkOrder.Trim();
            var wo = await _viidoo.SearchAsync(reworkWo);
            await _snLabel.MarkSerialReworkedAsync(req.UnpackLogId, reworkWo, wo?.DropReworkType);
            await _db.SaveChangesAsync();
            return Ok(new { ok = true, data = new { marked = true } });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // ── API: history ──────────────────────────────────────────────────────────

    [RequireFeature(SakuraFeatures.SnLabel)]
    [HttpGet("/api/sakura/snlabel/history")]
    public async Task<IActionResult> History([FromQuery] DateTime? dateFrom, [FromQuery] DateTime? dateTo, [FromQuery] string? workOrder, [FromQuery] string? serialNumber, [FromQuery] string? ean, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var result = await _snLabel.GetHistoryAsync(dateFrom, dateTo, workOrder, serialNumber, ean, page, pageSize);
        return Ok(new { ok = true, data = result });
    }

    [RequireFeature(SakuraFeatures.SnLabel)]
    [HttpGet("/api/sakura/snlabel/history/export")]
    public async Task<IActionResult> HistoryExport([FromQuery] DateTime? dateFrom, [FromQuery] DateTime? dateTo, [FromQuery] string? workOrder, [FromQuery] string? serialNumber, [FromQuery] string? ean)
    {
        var items = await _snLabel.GetHistoryExportAsync(dateFrom, dateTo, workOrder, serialNumber, ean);
        return Ok(new { ok = true, data = items });
    }

    // Danh sách Work Order để đổ vào dropdown filter — nếu có ngày thì chỉ lấy WO của
    // đúng ngày đó (vd ngày 9 có 3 WO thì dropdown chỉ hiện đúng 3 WO đó).
    [RequireFeature(SakuraFeatures.SnLabel)]
    [HttpGet("/api/sakura/snlabel/workorders")]
    public async Task<IActionResult> GetWorkOrders([FromQuery] DateTime? date)
    {
        var list = await _snLabel.GetWorkOrdersAsync(date);
        return Ok(new { ok = true, data = list });
    }

    // ── API: re-download ZPL file for a batch ────────────────────────────────

    [RequireFeature(SakuraFeatures.SnLabel)]
    [HttpGet("/api/sakura/snlabel/download/{batchId:guid}")]
    public async Task<IActionResult> Download(Guid batchId)
    {
        var rows = await _snLabel.GetByBatchAsync(batchId);
        if (rows.Count == 0)
            return NotFound(new { ok = false, error = "Không tìm thấy batch." });

        string template = await _snLabel.GetZplTemplateAsync("SnLabel");
        string zpl = SakuraService.BuildConcatenatedZpl(template, rows.Select(r => r.SerialNumber));
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(zpl);
        return File(bytes, "text/plain", $"sn-labels-{batchId}.zpl");
    }

    // ── API: Carton SN Label — Work Order lookup (lấy Color + Total Quantity từ Odoo, giống
    // SnLabel — tính thêm Printed/Remaining từ SM_Sakura_CartonLabel_Data + ExpectedQuantity cho
    // carton hiện tại: đủ hộp (CartonPcsPerCarton) hay lẻ hộp (phần dư còn lại)). ─────────────

    [RequireFeature(SakuraFeatures.CartonSn)]
    [HttpGet("/api/sakura/cartonsn/workorder-lookup")]
    public async Task<IActionResult> CartonWorkOrderLookup([FromQuery] string workOrder)
    {
        if (string.IsNullOrWhiteSpace(workOrder))
            return BadRequest(new { ok = false, error = "Thiếu Work Order.", errorCode = "workOrder.missing" });

        string wo = workOrder.Trim();
        try
        {
            var result = await _viidoo.SearchAsync(wo);
            if (result == null)
                return BadRequest(new { ok = false, error = $"Không tìm thấy Work Order '{wo}' trên Odoo.", errorCode = "workOrder.notFoundOdoo", errorParams = new { wo } });

            if (string.IsNullOrWhiteSpace(result.Color))
                return BadRequest(new { ok = false, error = $"Không xác định được màu cho Work Order '{wo}'.", errorCode = "workOrder.colorUnknown", errorParams = new { wo } });

            if (result.Quantity is not decimal qty || qty < 1)
                return BadRequest(new { ok = false, error = $"Work Order '{wo}' không có số lượng hợp lệ.", errorCode = "workOrder.invalidQuantity", errorParams = new { wo } });

            string? variant = await _snLabel.TryResolveVariantFromColorAsync(result.Color);
            if (variant == null)
                return BadRequest(new { ok = false, error = $"Không nhận diện được màu '{result.Color}' trả về từ Odoo.", errorCode = "workOrder.unresolvedColor", errorParams = new { color = result.Color } });

            string color = await _snLabel.ResolveColorAsync(variant);
            var colorMeta = await _serialConfig.GetColorMetaMapAsync();
            if (!colorMeta.ContainsKey(color))
                return BadRequest(new { ok = false, error = $"Màu '{color}' chưa có cấu hình Carton Label.", errorCode = "cartonLabel.unknownColor", errorParams = new { color } });

            int totalQuantity = (int)qty;
            int printedQuantity = await _snLabel.GetCartonWorkOrderPrintedCountAsync(wo);
            int remainingQuantity = Math.Max(0, totalQuantity - printedQuantity);

            if (remainingQuantity <= 0)
                return BadRequest(new { ok = false, error = $"Work Order '{wo}' đã in đủ số lượng ({printedQuantity}/{totalQuantity}).", errorCode = "workOrder.exhausted", errorParams = new { wo, printed = printedQuantity, total = totalQuantity } });

            int expectedQuantity = Math.Min(remainingQuantity, SakuraService.CartonPcsPerCarton);
            int totalCarton = (int)Math.Ceiling(totalQuantity / (double)SakuraService.CartonPcsPerCarton);
            int remainingCarton = (int)Math.Ceiling(remainingQuantity / (double)SakuraService.CartonPcsPerCarton);

            string? ean = result.ProductId is int cartonWoProductId ? await _viidoo.GetProductEanAsync(cartonWoProductId) : null;

            // PO Number/Inbound Reference/Warehouse Reference đọc thẳng từ Work Order trên Odoo
            // (field "x_informationpallet"/"x_inboundreferences"/"x_warehousereference", xem
            // ViidooService.SearchAsync) — result đã có sẵn từ lượt tra ở trên, không cần gọi thêm.
            // null nếu Odoo chưa có dữ liệu cho WO này, CartonSN.cshtml tự khoá "bước tiếp theo"
            // (xem validatePalletInfoFields()).
            var response = new CartonWorkOrderLookupResponse
            {
                WorkOrder = wo,
                Color = color,
                TotalQuantity = totalQuantity,
                PrintedQuantity = printedQuantity,
                RemainingQuantity = remainingQuantity,
                ExpectedQuantity = expectedQuantity,
                TotalCarton = totalCarton,
                RemainingCarton = remainingCarton,
                ProductId = result.ProductId,
                ProductCode = result.ProductCode,
                Ean = ean,
                PoNumber = result.PoNumber,
                InboundReference = result.InboundReference,
                WarehouseReference = result.WarehouseReference
            };
            return Ok(new { ok = true, data = response });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // ── API: Carton SN Label — verify 1 serial NGAY lúc quét vào 1 ô SN (định dạng + đã
    // quét/in ở carton khác chưa) — check trùng trong lần quét hiện tại do client tự làm bằng
    // string/array, không cần gọi server. ───────────────────────────────────────────────────

    [RequireFeature(SakuraFeatures.CartonSn)]
    [HttpGet("/api/sakura/cartonsn/verify-serial")]
    public async Task<IActionResult> CartonVerifySerial([FromQuery] string serial, [FromQuery] string? color)
    {
        if (string.IsNullOrWhiteSpace(serial))
            return BadRequest(new { ok = false, error = "Thiếu Serial Number.", errorCode = "serial.missing" });

        var (ok, errorCode, message) = await _snLabel.ValidateCartonSerialAsync(serial.Trim(), color);
        if (!ok)
        {
            var body = new { ok = false, error = message, errorCode };
            return errorCode == "cartonLabel.serialAlreadyUsed" ? Conflict(body) : BadRequest(body);
        }

        return Ok(new { ok = true });
    }

    // ── API: Carton SN Label — tự sinh Carton Number cho thị trường HongKong (mã sản phẩm KHÔNG
    // chứa "C54") — thị trường này không quét Carton Number bằng tay, xem CartonSN.cshtml
    // autoAssignCartonNumber(). ──────────────────────────────────────────────────────────────

    [RequireFeature(SakuraFeatures.CartonSn)]
    [HttpGet("/api/sakura/cartonsn/auto-carton-number")]
    public async Task<IActionResult> CartonAutoNumber([FromQuery] string workOrder)
    {
        if (string.IsNullOrWhiteSpace(workOrder))
            return BadRequest(new { ok = false, error = "Thiếu Work Order.", errorCode = "workOrder.missing" });

        try
        {
            string cartonNumber = await _snLabel.GenerateAutoCartonNumberAsync();
            return Ok(new { ok = true, data = new { cartonNumber } });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // ── API: Carton SN Label — verify Carton Number NGAY lúc nhập/quét (chặn nhập trùng — mỗi
    // carton là 1 định danh vật lý riêng, đã in rồi thì không cho dùng lại). ───────────────────

    [RequireFeature(SakuraFeatures.CartonSn)]
    [HttpGet("/api/sakura/cartonsn/verify-carton-number")]
    public async Task<IActionResult> CartonVerifyCartonNumber([FromQuery] string cartonNumber)
    {
        if (string.IsNullOrWhiteSpace(cartonNumber))
            return BadRequest(new { ok = false, error = "Thiếu Carton Number.", errorCode = "cartonLabel.cartonNumberMissing" });

        string trimmed = cartonNumber.Trim();
        bool alreadyUsed = await _snLabel.IsCartonNumberAlreadyUsedAsync(trimmed);
        if (alreadyUsed)
            return Conflict(new { ok = false, error = $"Carton Number '{trimmed}' đã được sử dụng trước đó.", errorCode = "cartonLabel.cartonNumberAlreadyUsed", errorParams = new { cartonNumber = trimmed } });

        return Ok(new { ok = true });
    }

    // ── API: Carton SN Label print ───────────────────────────────────────────

    [RequireFeature(SakuraFeatures.CartonSn)]
    [HttpPost("/api/sakura/cartonsn/print")]
    public async Task<IActionResult> CartonSnPrint([FromBody] CartonLabelPrintRequest req)
    {
        if (req == null)
            return BadRequest(new { ok = false, error = "Thiếu dữ liệu.", errorCode = "common.missingData" });

        try
        {
            string zpl = await _snLabel.BuildCartonLabelZplAsync(req.CartonNumber, req.Color, req.Condition, req.SerialNumbers, req.WorkOrder, req.PalletId);

            // Thị trường HongKong (ProductCode KHÔNG chứa "C54") -> in kèm thêm 1 tem "Carton Delivery"
            // ngay sau tem Carton Label chính (xem SakuraService.BuildCartonDeliveryZplAsync). Chỉ gọi
            // Odoo (EAN + Delivery Address) khi thật sự cần — thị trường KF (IncludeCartonDelivery
            // = false) đi thẳng, không tốn thêm round-trip nào, giữ tốc độ quét/in liên tục.
            //
            // Best-effort — người vận hành đã được cảnh báo + tự bấm "Confirm & Continue" trên modal
            // Pallet Info thiếu trường rồi (xem validatePalletInfoFields()/openPalletInfoConfirm() ở
            // CartonSN.cshtml), nên KHÔNG chặn gì ở đây nữa — kể cả thiếu PO/Inbound/Warehouse/EAN/
            // Delivery Address thì tem Carton Delivery VẪN PHẢI IN, chỉ riêng (các) ô thiếu để trống
            // ngay trên tem đó (KHÔNG bỏ qua cả tem như trước).
            string? cartonDeliveryZpl = null;
            if (req.IncludeCartonDelivery)
            {
                string ean = "";
                string deliveryAddress = "";
                if (!string.IsNullOrWhiteSpace(req.WorkOrder))
                {
                    try
                    {
                        var wo = await _viidoo.SearchAsync(req.WorkOrder.Trim());
                        ean = (wo?.ProductId is int productId ? await _viidoo.GetProductEanAsync(productId) : null) ?? "";
                        deliveryAddress = wo?.DeliveryAddress ?? "";
                    }
                    catch (Exception)
                    {
                        // Odoo lỗi (mạng, cookie chưa cấu hình...) -> vẫn in tem, chỉ riêng EAN/
                        // Delivery Address để trống (2 ô này phụ thuộc Odoo, các ô còn lại không).
                    }
                }

                int quantity = req.SerialNumbers?.Count(s => !string.IsNullOrWhiteSpace(s)) ?? 0;
                cartonDeliveryZpl = await _snLabel.BuildCartonDeliveryZplAsync(
                    req.Color, quantity, ean, req.PoNumber ?? "", req.InboundReference ?? "", req.WarehouseReference ?? "", deliveryAddress);
            }

            return Ok(new { ok = true, zpl, cartonDeliveryZpl });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(BuildError(ex));
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(BuildError(ex));
        }
        catch (Exception ex)
        {
            // Nhánh Carton Delivery gọi Odoo — có thể ném SakuraCodedException (vd
            // "odoo.cookieNotConfigured") không kế thừa 2 kiểu lỗi bắt ở trên.
            return BadRequest(BuildError(ex));
        }
    }

    // ── API: Carton SN Label — báo đã in thành công (SAU KHI trình duyệt gửi ZPL tới bridge
    // cục bộ) — lưu các serial không rỗng vào SM_Sakura_CartonLabel_Data. KHÔNG gọi từ Preview ZPL,
    // chỉ gọi từ luồng in thật, để Preview không làm hao hụt số lượng Work Order. ────────────

    [RequireFeature(SakuraFeatures.CartonSn)]
    [HttpPost("/api/sakura/cartonsn/report-print-result")]
    public async Task<IActionResult> CartonReportPrintResult([FromBody] CartonReportPrintResultRequest req)
    {
        if (req == null || string.IsNullOrWhiteSpace(req.CartonNumber))
            return BadRequest(new { ok = false, error = "Thiếu dữ liệu.", errorCode = "common.missingData" });

        try
        {
            string? palletAttachWarning = await _snLabel.RecordCartonScanAsync(
                req.WorkOrder?.Trim() ?? "",
                req.CartonNumber.Trim(),
                req.Color ?? "",
                req.Condition ?? "",
                req.SerialNumbers ?? new List<string>(),
                req.PalletId,
                req.PoNumber,
                req.InboundReference,
                req.WarehouseReference,
                req.IncludeCartonDelivery);

            PalletBoxesResponse? pallet = null;
            if (!string.IsNullOrWhiteSpace(req.PalletId))
            {
                string palletId = req.PalletId.Trim();
                pallet = ToPalletBoxesResponse(palletId, await _snLabel.GetPalletBoxesAsync(palletId));
            }

            return Ok(new { ok = true, palletAttachWarning, pallet });
        }
        catch (Exception ex)
        {
            return StatusCode(500, BuildError(ex));
        }
    }

    // ── PMC — hiển thị lại (READ-ONLY) PO Number/Inbound Reference/Warehouse Reference/Delivery
    // theo Work Order, đọc thẳng từ Odoo (xem PmcService.cs/ViidooService.SearchAsync). Trang này
    // KHÔNG sửa/lưu gì cả — muốn sửa 4 field đó phải lên thẳng Odoo, chỗ này chỉ để PMC/LineLeader
    // dò nhanh nhiều WO cùng lúc mà không cần mở Odoo.

    [RequireFeature(SakuraFeatures.PmcPalletInfo)]
    [TypeFilter(typeof(LogPageVisitFilter))]
    [HttpGet("/sakura/pmc")]
    public IActionResult PmcIndex()
    {
        return View("~/Views/Sakura/Pmc.cshtml");
    }

    [RequireFeature(SakuraFeatures.PmcPalletInfo)]
    [HttpGet("/api/sakura/pmc/list")]
    public async Task<IActionResult> PmcList([FromQuery] DateTime? dateFrom, [FromQuery] DateTime? dateTo)
    {
        try
        {
            var rows = await _pmc.GetGridAsync(dateFrom, dateTo);
            return Ok(new { ok = true, data = rows });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // Autocomplete Customer (res.partner trên Odoo) cho ô "Customer" ở tab Create Shipment — FE gọi
    // lại mỗi lần gõ (debounce), search rỗng trả về N record đầu (bấm vào ô là hiện sẵn danh sách).
    [RequireFeature(SakuraFeatures.PmcPalletInfo)]
    [HttpGet("/api/sakura/pmc/customers")]
    public async Task<IActionResult> PmcCustomers([FromQuery] string? search)
    {
        try
        {
            var rows = await _pmc.SearchCustomersAsync(search);
            return Ok(new { ok = true, data = rows });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // Autocomplete Product (product.template trên Odoo) cho cột "Product/Description" ở Order Lines,
    // tab Create Shipment — FE gọi lại mỗi lần gõ (debounce), search rỗng trả về N record đầu.
    [RequireFeature(SakuraFeatures.PmcPalletInfo)]
    [HttpGet("/api/sakura/pmc/products")]
    public async Task<IActionResult> PmcProducts([FromQuery] string? search)
    {
        try
        {
            var rows = await _pmc.SearchProductsAsync(search);
            return Ok(new { ok = true, data = rows });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // Bấm Confirm ở form Create Shipment — lưu 1 đơn mới (SM_Sakura_Shipment + các dòng Order
    // Lines), sinh OrderNumber tự động "S00001" ngay trong service (xem PmcService.CreateShipmentAsync).
    // OrderDate LUÔN do server tự set = thời điểm lưu, không nhận từ client dù FE có gửi lên.
    [RequireFeature(SakuraFeatures.PmcPalletInfo)]
    [HttpPost("/api/sakura/pmc/shipments")]
    public async Task<IActionResult> PmcCreateShipment([FromBody] PmcCreateShipmentRequest req)
    {
        try
        {
            var created = await _pmc.CreateShipmentAsync(req, User.Identity?.Name);
            return Ok(new { ok = true, data = created });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // Sửa phiếu (bấm "✏️ Edit" ở Detail view, kiểu Odoo) — CHỈ cho khi còn draft/confirmed (xem
    // PmcService.UpdateShipmentAsync).
    [RequireFeature(SakuraFeatures.PmcPalletInfo)]
    [HttpPut("/api/sakura/pmc/shipments/{id:int}")]
    public async Task<IActionResult> PmcUpdateShipment(int id, [FromBody] PmcCreateShipmentRequest req)
    {
        try
        {
            var detail = await _pmc.UpdateShipmentAsync(id, req, User.Identity?.Name);
            if (detail == null)
                return BadRequest(new { ok = false, error = $"Không tìm thấy Shipment #{id}.", errorCode = "shipment.notFound" });

            return Ok(new { ok = true, data = detail });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // Danh sách Shipment cho view kiểu Odoo list ở tab Create Shipment — lọc + phân trang.
    [RequireFeature(SakuraFeatures.PmcPalletInfo)]
    [HttpGet("/api/sakura/pmc/shipments")]
    public async Task<IActionResult> PmcListShipments(
        [FromQuery] string? search, [FromQuery] string? status,
        [FromQuery] DateTime? dateFrom, [FromQuery] DateTime? dateTo,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        try
        {
            var result = await _pmc.GetShipmentsAsync(search, status, dateFrom, dateTo, page, pageSize);
            return Ok(new { ok = true, data = result });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // Chi tiết 1 Shipment (bấm vào 1 dòng trong list) — đầy đủ field đã lưu lúc Confirm.
    [RequireFeature(SakuraFeatures.PmcPalletInfo)]
    [HttpGet("/api/sakura/pmc/shipments/{id:int}")]
    public async Task<IActionResult> PmcShipmentDetail(int id)
    {
        try
        {
            var detail = await _pmc.GetShipmentDetailAsync(id);
            if (detail == null)
                return BadRequest(new { ok = false, error = $"Không tìm thấy Shipment #{id}.", errorCode = "shipment.notFound" });

            return Ok(new { ok = true, data = detail });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // Nút "✕ Cancel" ở Detail view — chỉ đổi Status = "cancelled" (xem PmcService.CancelShipmentAsync).
    [RequireFeature(SakuraFeatures.PmcPalletInfo)]
    [HttpPost("/api/sakura/pmc/shipments/{id:int}/cancel")]
    public async Task<IActionResult> PmcCancelShipment(int id)
    {
        try
        {
            var detail = await _pmc.CancelShipmentAsync(id, User.Identity?.Name);
            if (detail == null)
                return BadRequest(new { ok = false, error = $"Không tìm thấy Shipment #{id}.", errorCode = "shipment.notFound" });

            return Ok(new { ok = true, data = detail });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // Nút "🗑 Delete" (bulk, sau khi tích chọn nhiều dòng ở List view) — xoá thẳng, có modal xác
    // nhận ở FE trước khi gọi (xem PmcService.DeleteShipmentsAsync).
    [RequireFeature(SakuraFeatures.PmcPalletInfo)]
    [HttpPost("/api/sakura/pmc/shipments/delete")]
    public async Task<IActionResult> PmcDeleteShipments([FromBody] PmcDeleteShipmentsRequest req)
    {
        try
        {
            var result = await _pmc.DeleteShipmentsAsync(req?.Ids ?? new List<int>(), User.Identity?.Name);
            return Ok(new { ok = true, data = new { deleted = result.Deleted, blocked = result.Blocked } });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.PmcPalletInfo)]
    [HttpGet("/api/sakura/pmc/lookup-workorder")]
    public async Task<IActionResult> PmcLookupWorkOrder([FromQuery] string workOrder)
    {
        if (string.IsNullOrWhiteSpace(workOrder))
            return BadRequest(new { ok = false, error = "Thiếu Work Order.", errorCode = "workOrder.missing" });

        try
        {
            var row = await _pmc.LookupWorkOrderAsync(workOrder.Trim());
            if (row == null)
                return BadRequest(new { ok = false, error = $"Không tìm thấy Work Order '{workOrder.Trim()}' trên Odoo.", errorCode = "workOrder.notFoundOdoo", errorParams = new { wo = workOrder.Trim() } });

            return Ok(new { ok = true, data = row });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // ── API: Resolve Pallet ID cho 1 Work Order — 1 WO chỉ có ĐÚNG 1 Pallet ID, tự sinh nếu WO
    // hoàn toàn mới, dùng lại nếu WO đã có (xem SakuraService.ResolvePalletIdForWorkOrderAsync).
    // Gọi ngay sau khi Work Order lookup thành công — người vận hành KHÔNG còn tự nhập Pallet ID nữa.

    [RequireFeature(SakuraFeatures.CartonSn)]
    [HttpGet("/api/sakura/cartonsn/pallet/resolve")]
    public async Task<IActionResult> ResolvePalletId([FromQuery] string workOrder)
    {
        if (string.IsNullOrWhiteSpace(workOrder))
            return BadRequest(new { ok = false, error = "Thiếu Work Order.", errorCode = "workOrder.missing" });

        string palletId = await _snLabel.ResolvePalletIdForWorkOrderAsync(workOrder.Trim());
        return Ok(new { ok = true, data = new { palletId } });
    }

    // ── API: Delivery Address cho 1 Work Order — tự tra qua Odoo (field "x_deliveryaddress" trên
    // Work Order, xem ViidooService.SearchAsync), dùng để gate "Print Pallet" NGAY lúc lookup WO
    // thay vì đợi tới lúc bấm in mới phát hiện thiếu — xem CartonSN.cshtml lookupWorkOrder()/
    // validatePalletInfoFields(). deliveryAddress rỗng (không lỗi) nghĩa là Odoo chưa có dữ liệu
    // cho WO này — front-end tự khoá bước tiếp theo lại, không phải lỗi server.

    [RequireFeature(SakuraFeatures.CartonSn)]
    [HttpGet("/api/sakura/cartonsn/pallet/delivery-address")]
    public async Task<IActionResult> PalletDeliveryAddress([FromQuery] string workOrder)
    {
        if (string.IsNullOrWhiteSpace(workOrder))
            return BadRequest(new { ok = false, error = "Thiếu Work Order.", errorCode = "workOrder.missing" });

        try
        {
            var wo = await _viidoo.SearchAsync(workOrder.Trim());
            return Ok(new { ok = true, data = new { deliveryAddress = wo?.DeliveryAddress ?? "" } });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // ── API: audit "ai bấm Confirm & Continue trên modal Pallet Info thiếu trường, lúc nào, thiếu
    // đúng những trường nào" (palletInfoConfirmOverlay ở CartonSN.cshtml) — hành động này cho phép
    // in tem Carton/Carton Delivery/Pallet dù thiếu dữ liệu nên cần log riêng để tra soát sau này.
    // Best-effort: lỗi ghi log KHÔNG được chặn luồng thao tác chính (Carton Number/Print Pallet đã
    // mở khoá ở client trước khi gọi API này rồi) — chỉ trả lỗi để client biết, không throw ngược.
    [RequireFeature(SakuraFeatures.CartonSn)]
    [HttpPost("/api/sakura/cartonsn/pallet-info-confirm-log")]
    public async Task<IActionResult> LogPalletInfoConfirm([FromBody] PalletInfoConfirmLogRequest req)
    {
        if (req == null || string.IsNullOrWhiteSpace(req.WorkOrder))
            return BadRequest(new { ok = false, error = "Thiếu Work Order.", errorCode = "workOrder.missing" });

        try
        {
            await _snLabel.LogPalletInfoConfirmAsync(req.WorkOrder, req.MissingFields ?? new List<string>(), User.Identity?.Name);
            return Ok(new { ok = true });
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // ── API: Print Pallet — gom carton đã in vào 1 Pallet ID, đếm realtime, sinh Pallet Number ─

    private static PalletBoxesResponse ToPalletBoxesResponse(string palletId, (int BoxCount, int UnitCount, List<CartonSnScanLog> Boxes) result) =>
        new PalletBoxesResponse
        {
            PalletId = palletId,
            BoxCount = result.BoxCount,
            UnitCount = result.UnitCount,
            Boxes = result.Boxes.Select(x => new PalletBoxDto
            {
                Id = x.Id,
                CartonNumber = x.CartonNumber,
                Color = x.Color,
                CountSerial = x.CountSerial,
                PalletId = x.PalletId,
                Serial = x.Serial
            }).ToList()
        };

    [RequireFeature(SakuraFeatures.CartonSn)]
    [HttpGet("/api/sakura/cartonsn/pallet/boxes")]
    public async Task<IActionResult> PalletBoxes([FromQuery] string palletId)
    {
        var result = await _snLabel.GetPalletBoxesAsync(palletId ?? "");
        return Ok(new { ok = true, data = ToPalletBoxesResponse(palletId ?? "", result) });
    }

    [RequireFeature(SakuraFeatures.CartonSn)]
    [HttpPost("/api/sakura/cartonsn/pallet/scan-box")]
    public async Task<IActionResult> PalletScanBox([FromBody] PalletScanBoxRequest req)
    {
        if (req == null)
            return BadRequest(new { ok = false, error = "Thiếu dữ liệu.", errorCode = "common.missingData" });

        try
        {
            var result = await _snLabel.ScanCartonIntoPalletAsync(req.PalletId?.Trim() ?? "", req.CartonNumber?.Trim() ?? "", req.Color ?? "");
            return Ok(new { ok = true, data = ToPalletBoxesResponse(req.PalletId?.Trim() ?? "", result) });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(BuildError(ex));
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.CartonSnReprint)]
    [HttpPost("/api/sakura/cartonsn/pallet/unscan-box")]
    public async Task<IActionResult> PalletUnscanBox([FromBody] PalletUnscanBoxRequest req)
    {
        if (req == null)
            return BadRequest(new { ok = false, error = "Thiếu dữ liệu.", errorCode = "common.missingData" });

        try
        {
            var result = await _snLabel.UnscanCartonFromPalletAsync(req.PalletId?.Trim() ?? "", req.CartonNumber?.Trim() ?? "");
            return Ok(new { ok = true, data = ToPalletBoxesResponse(req.PalletId?.Trim() ?? "", result) });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(BuildError(ex));
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.CartonSn)]
    [HttpPost("/api/sakura/cartonsn/pallet/print")]
    public async Task<IActionResult> PalletPrint([FromBody] PalletPrintRequest req)
    {
        if (req == null)
            return BadRequest(new { ok = false, error = "Thiếu dữ liệu.", errorCode = "common.missingData" });

        try
        {
            var result = await _snLabel.BuildPalletLabelZplAsync(
                req.PalletId?.Trim() ?? "", req.PoNumber?.Trim() ?? "", req.InboundReference?.Trim() ?? "",
                req.WarehouseReference?.Trim() ?? "");

            // In kèm tem PDF417 (serial của đúng lô vừa in, cùng Pallet Number vừa sinh) mỗi khi
            // tem Pallet được in — xem SakuraService.BuildPdf417LabelZplsAsync. Có thể trả về
            // nhiều tem nếu lô vượt quá 240 serial (4 mã PDF417 x 60 SN/tem).
            var pdf417Zpls = await _snLabel.BuildPdf417LabelZplsAsync(req.PalletId?.Trim() ?? "", result.PalletNumber);

            return Ok(new
            {
                ok = true,
                zpl = result.Zpl,
                palletNumber = result.PalletNumber,
                quantityCartons = result.QuantityCartons,
                quantityUnits = result.QuantityUnits,
                color = result.Color,
                pdf417Zpls
            });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(BuildError(ex));
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(BuildError(ex));
        }
        catch (Exception ex)
        {
            // BuildPalletLabelZplAsync có thể ném SakuraCodedException không kế thừa 2 kiểu lỗi bắt
            // ở trên, phải bắt riêng ở đây để trả đúng JSON {ok:false,...} thay vì lỗi 500 trần trụi.
            return BadRequest(BuildError(ex));
        }
    }

    // ── API: Carton SN Label — history (1 dòng = 1 carton đã in) ───────────────

    [RequireFeature(SakuraFeatures.CartonSn)]
    [HttpGet("/api/sakura/cartonsn/history")]
    public async Task<IActionResult> CartonSnHistoryApi(
        [FromQuery] DateTime? dateFrom, [FromQuery] DateTime? dateTo, [FromQuery] string? workOrder, [FromQuery] string? cartonNumber,
        [FromQuery] string? serial, [FromQuery] string? color, [FromQuery] string? palletId, [FromQuery] string? palletNumber,
        [FromQuery] bool? isReprint, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var result = await _snLabel.GetCartonHistoryAsync(dateFrom, dateTo, workOrder, cartonNumber, serial, color, palletId, palletNumber, page, pageSize, isReprint);
        return Ok(new { ok = true, data = result });
    }

    // ── API: Reprint (trang /sakura/cartonsn/reprint) ───────────────────────────

    [RequireFeature(SakuraFeatures.CartonSnReprint)]
    [HttpGet("/api/sakura/cartonsn/reprint/pallets")]
    public async Task<IActionResult> CartonSnPalletReprintListApi(
        [FromQuery] DateTime? dateFrom, [FromQuery] DateTime? dateTo, [FromQuery] string? workOrder,
        [FromQuery] string? palletId, [FromQuery] string? palletNumber, [FromQuery] bool? isPalletReprint,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var result = await _snLabel.GetPalletReprintListAsync(dateFrom, dateTo, workOrder, palletId, palletNumber, page, pageSize, isPalletReprint);
        return Ok(new { ok = true, data = result });
    }

    [RequireFeature(SakuraFeatures.CartonSnReprint)]
    [HttpPost("/api/sakura/cartonsn/reprint/carton")]
    public async Task<IActionResult> ReprintCartonLabel([FromBody] CartonReprintRequest req)
    {
        if (req == null || req.Id <= 0)
            return BadRequest(new { ok = false, error = "Thiếu Id carton cần in lại.", errorCode = "common.missingData" });

        try
        {
            string? overrideSkuPvId = null;
            string? overrideEan = null;

            string? reworkWo = await _snLabel.GetCartonReworkWorkOrderAsync(req.Id);
            if (!string.IsNullOrWhiteSpace(reworkWo))
            {
                // Carton này đã Repack — tra lại ĐÚNG SKU/PVID/EAN hiện tại từ Rework WO đã gắn
                // (không dùng bảng tĩnh theo màu, sẽ in sai) — xem SakuraService.ReprintCartonLabelAsync.
                var wo = await _viidoo.SearchAsync(reworkWo);
                if (wo == null || wo.ProductId is not int productId)
                    return BadRequest(new { ok = false, error = $"Không tìm thấy Rework Work Order '{reworkWo}' trên Odoo để in lại đúng tem carton này.", errorCode = "workOrder.notFoundOdoo", errorParams = new { wo = reworkWo } });

                overrideSkuPvId = wo.ProductCode ?? "";
                overrideEan = await _viidoo.GetProductEanAsync(productId);
            }

            var result = await _snLabel.ReprintCartonLabelAsync(req.Id, overrideSkuPvId, overrideEan);
            return Ok(new { ok = true, data = result });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(BuildError(ex));
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(BuildError(ex));
        }
        catch (Exception ex)
        {
            // _viidoo.SearchAsync(reworkWo) ở trên có thể ném SakuraCodedException (vd
            // "odoo.cookieNotConfigured", WO đã huỷ...) — không kế thừa 2 kiểu lỗi bắt ở trên, phải
            // bắt riêng ở đây để trả đúng JSON {ok:false,...} thay vì lỗi 500 trần trụi không rõ lý do.
            return BadRequest(BuildError(ex));
        }
    }

    [RequireFeature(SakuraFeatures.CartonSnReprint)]
    [HttpPost("/api/sakura/cartonsn/reprint/pallet")]
    public async Task<IActionResult> ReprintPalletLabel([FromBody] PalletReprintRequest req)
    {
        if (req == null || string.IsNullOrWhiteSpace(req.PalletNumber))
            return BadRequest(new { ok = false, error = "Thiếu Pallet Number cần in lại.", errorCode = "common.missingData" });

        try
        {
            var result = await _snLabel.ReprintPalletLabelAsync(req.PalletNumber);
            return Ok(new { ok = true, data = result });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(BuildError(ex));
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(BuildError(ex));
        }
        catch (Exception ex)
        {
            return BadRequest(BuildError(ex));
        }
    }

    // ── API: ZPL template CRUD (edit template content without touching code) ──

    [RequireFeature(SakuraFeatures.General)]
    [HttpGet("/api/sakura/zpl-template/{key}")]
    public async Task<IActionResult> GetZplTemplate(string key)
    {
        string content = await _snLabel.GetZplTemplateAsync(key);
        return Ok(new { ok = true, data = new { templateKey = key, zplContent = content } });
    }

    [RequireFeature(SakuraFeatures.General)]
    [HttpPut("/api/sakura/zpl-template/{key}")]
    public async Task<IActionResult> UpdateZplTemplate(string key, [FromBody] SakuraZplTemplateUpdateRequest req)
    {
        if (req == null || string.IsNullOrWhiteSpace(req.ZplContent))
            return BadRequest(new { ok = false, error = "Thiếu nội dung ZPL." });

        var row = await _snLabel.UpsertZplTemplateAsync(key, req.ZplContent, req.UpdatedBy);
        return Ok(new { ok = true, data = new { row.TemplateKey, row.UpdatedAt, row.UpdatedBy } });
    }

    // ══════════════════════════════════════════════════════════════════════════
    // QR Code SN — View + APIs
    // ══════════════════════════════════════════════════════════════════════════

    [TypeFilter(typeof(LogPageVisitFilter))]
    [HttpGet("/sakura/qrsn")]
    public IActionResult QrSn() => View("~/Views/Sakura/QrSn.cshtml");

    [HttpGet("/api/sakura/qrsn/workorder-lookup")]
    public async Task<IActionResult> QrSnWorkOrderLookup([FromQuery] string workOrder)
    {
        if (string.IsNullOrWhiteSpace(workOrder))
            return BadRequest(new { ok = false, error = "Thiếu Work Order.", errorCode = "workOrder.missing" });
        try
        {
            var (color, variant, totalQty,
                backPrintedQty, backRemainingQty,
                middlePrintedQty, middleRemainingQty,
                lockedDate, productId, productCode) =
                await _qrSn.WorkOrderLookupAsync(workOrder.Trim());
            return Ok(new
            {
                ok = true,
                data = new
                {
                    workOrder = workOrder.Trim(),
                    color,
                    variant,
                    totalQuantity = totalQty,
                    backPrintedQuantity = backPrintedQty,
                    backRemainingQuantity = backRemainingQty,
                    middlePrintedQuantity = middlePrintedQty,
                    middleRemainingQuantity = middleRemainingQty,
                    middleAvailableQuantity = Math.Max(0,
                        await _qrSn.GetWorkOrderPrintedCountAsync(workOrder.Trim(), "sn", excludeLegacy: true)
                        - await _qrSn.GetWorkOrderPrintedCountAsync(workOrder.Trim(), "snmiddle", excludeLegacy: true)),
                    lockedProductionDate = lockedDate,
                    productId,
                    productCode
                }
            });
        }
        catch (Exception ex) { return BadRequest(BuildError(ex)); }
    }

    // Ngày sản xuất bị khóa = ngày của record cuối cùng cho variant+line đó trong DB.
    // Nếu chưa có record nào thì trả về ngày hôm nay (Vietnam time).
    [HttpGet("/api/sakura/qrsn/locked-date")]
    public IActionResult QrSnLockedDate([FromQuery] string variant, [FromQuery] string line)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(
            OperatingSystem.IsWindows() ? "Singapore Standard Time" : "Asia/Singapore");
        string today = TimeZoneInfo.ConvertTime(DateTime.UtcNow, tz).Date.ToString("yyyy-MM-dd");
        return Ok(new { ok = true, data = new { date = today, isLocked = false } });
    }

    [HttpGet("/api/sakura/qrsn/next-serial")]
    public async Task<IActionResult> QrSnNextSerial([FromQuery] DateTime date, [FromQuery] string variant, [FromQuery] string line, [FromQuery] string labelMode = "full")
    {
        try
        {
            string nextSerial = await _qrSn.GetNextSerialPreviewAsync(date, variant, line, labelMode);
            return Ok(new { ok = true, data = new { nextSerial } });
        }
        catch (Exception ex) { return BadRequest(BuildError(ex)); }
    }

    [HttpPost("/api/sakura/qrsn/print")]
    public async Task<IActionResult> QrSnPrint([FromBody] QrSnPrintRequest req)
    {
        if (req == null) return BadRequest(new { ok = false, error = "Thiếu request body." });
        req.PrintedBy ??= User.Identity?.Name ?? "anonymous";
        try
        {
            // Map LabelMode → rowType: "full"→"sn", "middle"→"snmiddle", "both"→"both"
            string rowType = req.LabelMode == "middle" ? "snmiddle"
                           : req.LabelMode == "both"   ? "both"
                           : "sn";

            var rows = await _qrSn.GenerateNextSerialsAsync(
                req.Date, req.Variant, req.Line, req.Quantity,
                req.PrintedBy, req.WorkOrder, req.Source, req.WorkOrderTotalQuantity, rowType);

            // ZPL mode: "full" cho sn, "middle" cho snmiddle, "both" cho both
            string zplMode = req.LabelMode == "middle" ? "middle"
                           : req.LabelMode == "both"   ? "both"
                           : "full";
            // rows chứa "sn" (full serial) hoặc "snmiddle" (middle serial) tùy rowType
            var serialsForZpl = rows.Select(r => r.FullSerial).Distinct();
            var zplArray = await _qrSn.GetZplBatchForModeAsync(serialsForZpl, zplMode);

            return Ok(new
            {
                ok = true,
                data = new
                {
                    batchId = rows[0].BatchId,
                    serials = rows.Select(r => new { r.SerialNumber, r.RunningNumber, r.FullSerial }),
                    zplArray
                }
            });
        }
        catch (Exception ex) { return BadRequest(BuildError(ex)); }
    }

    [HttpPost("/api/sakura/qrsn/confirm-batch")]
    public async Task<IActionResult> QrSnConfirmBatch([FromBody] QrSnConfirmBatchRequest req)
    {
        if (req == null || req.Serials == null || req.Serials.Count == 0)
            return BadRequest(new { ok = false, error = "Thiếu danh sách serial." });
        try
        {
            await _qrSn.ConfirmBatchAsync(req.Serials, req.Type);
            return Ok(new { ok = true, confirmed = req.Serials.Count });
        }
        catch (Exception ex) { return BadRequest(BuildError(ex)); }
    }

    [HttpPost("/api/sakura/qrsn/reprint")]
    public async Task<IActionResult> QrSnReprint([FromBody] QrSnReprintRequest req)
    {
        if (req == null || string.IsNullOrWhiteSpace(req.SerialNumber))
            return BadRequest(new { ok = false, error = "Thiếu Serial Number.", errorCode = "qrSn.serialMissing" });
        req.ReprintedBy ??= User.Identity?.Name ?? "anonymous";
        try
        {
            string sn = req.SerialNumber.Trim().ToUpperInvariant();
            var existing = await _qrSn.FindBySerialAsync(sn);
            if (existing == null)
                return BadRequest(new { ok = false, error = $"Serial '{sn}' không có trong lịch sử QR SN.", errorCode = "qrSn.serialNotFound", errorParams = new { sn } });

            // FullSerial luôn là full 15-char serial — đúng cả khi user quét Middle SN (Type="snmiddle").
            string zpl = await _qrSn.GetZplForModeAsync(existing.FullSerial, req.LabelMode);
            await _qrSn.MarkReprintedAsync(sn, req.ReprintedBy);

            return Ok(new { ok = true, data = new { zpl, serialNumber = existing.FullSerial, middleSn = QrSnService.ToMiddleSn(existing.FullSerial), color = existing.Color, variant = existing.Variant, productionDate = existing.ProductionDate } });
        }
        catch (Exception ex) { return BadRequest(BuildError(ex)); }
    }

    [HttpGet("/sakura/qrsn/history")]
    [RequireFeature(SakuraFeatures.QrSn)]
    public IActionResult QrSnHistoryView() => View("~/Views/Sakura/QrSnHistory.cshtml");

    [HttpGet("/api/sakura/qrsn/history")]
    public async Task<IActionResult> QrSnHistory(
        [FromQuery] DateTime? dateFrom, [FromQuery] DateTime? dateTo,
        [FromQuery] string? workOrder, [FromQuery] string? serialNumber,
        [FromQuery] string? color, [FromQuery] string? source, [FromQuery] string? type,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 30)
    {
        try
        {
            var result = await _qrSn.GetHistoryAsync(dateFrom, dateTo, workOrder, serialNumber, color, source, type, page, pageSize);
            return Ok(new { ok = true, data = result });
        }
        catch (Exception ex) { return BadRequest(BuildError(ex)); }
    }
}
