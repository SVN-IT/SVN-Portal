using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PrintApp.Data;
using PrintApp.Models;

namespace PrintApp.Services;

// ── Orchestrator cho "Universal Lookup" (/sakura/lookup) — nhận 1 mã quét, thử từng
// ISakuraLookupHandler theo độ ưu tiên (CanHandle=true trước, theo đúng thứ tự đăng ký DI), nhưng
// vẫn thử tiếp các handler còn lại nếu handler ưu tiên không tìm thấy dữ liệu thật trong DB — tránh
// bỏ sót khi format mã thực tế không khớp đúng như dự đoán (VD Carton Number không có format cố
// định, chỉ là mã ngoài hệ thống, dùng làm handler "catch-all" cuối cùng).
public class SakuraLookupService
{
    private readonly IReadOnlyList<ISakuraLookupHandler> _handlers;

    public SakuraLookupService(IEnumerable<ISakuraLookupHandler> handlers)
    {
        _handlers = handlers.ToList();
    }

    public async Task<SakuraLookupResponse?> ResolveAsync(string? rawCode)
    {
        string code = (rawCode ?? "").Trim();
        if (code.Length == 0) return null;

        foreach (var handler in _handlers.OrderByDescending(h => h.CanHandle(code) ? 1 : 0))
        {
            var result = await handler.ResolveAsync(code);
            if (result != null) return result;
        }
        return null;
    }
}

// ── Xuất kho (SM_Sakura_Warehouse_Outbound/_Pallet) — tra theo Pallet Number, dùng chung ở
// PalletLookupHandler/CartonLookupHandler/SerialLookupHandler/PoNumberLookupHandler/
// WorkOrderLookupHandler để hiện "pallet này đã xuất kho lúc nào chưa, chuyến nào". 1 Pallet
// Number chỉ có tối đa 1 dòng Outbound Pallet (Xuất kho chặn xuất lại pallet đã "shipped", xem
// PmcWarehouseService.CheckOutboundPalletAsync) nên Dictionary 1-1 là đủ, không cần List.
internal static class SakuraOutboundLookupHelper
{
    public record OutboundInfo(string OutboundCode, DateTime ShippedAt, string? ShippedBy);

    public static async Task<Dictionary<string, OutboundInfo>> GetOutboundInfoAsync(AppDbContext db, IEnumerable<string?> palletNumbers)
    {
        var pallets = palletNumbers.Where(p => !string.IsNullOrEmpty(p)).Select(p => p!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (pallets.Count == 0) return new Dictionary<string, OutboundInfo>(StringComparer.OrdinalIgnoreCase);

        var rows = await db.SakuraWarehouseOutboundPallets.AsNoTracking()
            .Where(p => pallets.Contains(p.PalletNumber))
            .Join(db.SakuraWarehouseOutbounds.AsNoTracking(), p => p.OutboundId, o => o.Id,
                (p, o) => new { p.PalletNumber, o.OutboundCode, o.CreatedAt, o.CreatedBy })
            .ToListAsync();

        return rows.ToDictionary(r => r.PalletNumber, r => new OutboundInfo(r.OutboundCode, r.CreatedAt, r.CreatedBy), StringComparer.OrdinalIgnoreCase);
    }

    public static string OutboundStatusText(Dictionary<string, OutboundInfo> outboundByPallet, string? palletNumber)
    {
        if (string.IsNullOrEmpty(palletNumber)) return "N/A — not assigned to a pallet yet";
        return outboundByPallet.ContainsKey(palletNumber) ? "Shipped" : "Not shipped yet";
    }
}

// ── Nhập kho (SM_Sakura_Warehouse_Inbound/_Pallet) — tra theo Pallet Number, cùng vai trò với
// SakuraOutboundLookupHelper ở trên nhưng cho chiều Nhập kho. Dùng ScannedAt/ScannedBy CỦA TỪNG
// PALLET (không phải CreatedAt của cả phiếu) vì "✏️ Add Pallet" cho thêm Pallet vào phiếu Nhập
// kho cũ ở ngày khác — ScannedAt mới là thời điểm ĐÚNG pallet này thật sự nhập kho.
internal static class SakuraInboundLookupHelper
{
    public record InboundInfo(string InboundCode, DateTime ScannedAt, string? ScannedBy);

    public static async Task<Dictionary<string, InboundInfo>> GetInboundInfoAsync(AppDbContext db, IEnumerable<string?> palletNumbers)
    {
        var pallets = palletNumbers.Where(p => !string.IsNullOrEmpty(p)).Select(p => p!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (pallets.Count == 0) return new Dictionary<string, InboundInfo>(StringComparer.OrdinalIgnoreCase);

        var rows = await db.SakuraWarehouseInboundPallets.AsNoTracking()
            .Where(p => pallets.Contains(p.PalletNumber))
            .Join(db.SakuraWarehouseInbounds.AsNoTracking(), p => p.InboundId, i => i.Id,
                (p, i) => new { p.PalletNumber, i.InboundCode, p.ScannedAt, p.ScannedBy })
            .ToListAsync();

        return rows.ToDictionary(r => r.PalletNumber, r => new InboundInfo(r.InboundCode, r.ScannedAt, r.ScannedBy), StringComparer.OrdinalIgnoreCase);
    }
}

// ── Pallet ID / Pallet Number ────────────────────────────────────────────────────────────────
public class PalletLookupHandler : ISakuraLookupHandler
{
    private readonly AppDbContext _db;
    public PalletLookupHandler(AppDbContext db) => _db = db;

    public string TypeKey => "Pallet";

    // Pallet Number tự sinh luôn có prefix "P-" (xem SakuraService.BuildPalletLabelZplAsync).
    // Pallet ID do operator tự đặt (VD "PALLET-001") không có format cố định, nên chỉ dùng prefix
    // "P-" làm gợi ý ưu tiên — SakuraLookupService vẫn fallback thử handler này sau nếu cần.
    public bool CanHandle(string code) => code.StartsWith("P-", StringComparison.OrdinalIgnoreCase);

    public async Task<SakuraLookupResponse?> ResolveAsync(string code)
    {
        var rows = await _db.Database
            .SqlQuery<SakuraCartonTraceRow>($"EXEC dbo.sp_Sakura_Trace_Pallet @PalletCode = {code}")
            .ToListAsync();

        if (rows.Count == 0) return null;

        var first = rows[0];
        string? palletNumber = rows.Select(r => r.PalletNumber).FirstOrDefault(v => !string.IsNullOrEmpty(v));
        var activeRows = rows.Where(r => !r.IsDeleted).ToList();
        int boxCount = activeRows.Count;
        int unitCount = activeRows.Sum(r => r.CountSerial);
        bool everReprinted = rows.Any(r => r.IsPalletReprint);
        DateTime? lastReprintAt = rows.Where(r => r.LastPalletReprintAt.HasValue)
            .Select(r => r.LastPalletReprintAt).OrderByDescending(x => x).FirstOrDefault();

        var inboundByPallet = await SakuraInboundLookupHelper.GetInboundInfoAsync(_db, new[] { palletNumber });
        inboundByPallet.TryGetValue(palletNumber ?? "", out var inbound);
        var outboundByPallet = await SakuraOutboundLookupHelper.GetOutboundInfoAsync(_db, new[] { palletNumber });
        outboundByPallet.TryGetValue(palletNumber ?? "", out var outbound);

        return new SakuraLookupResponse
        {
            TypeKey = TypeKey,
            TypeLabel = "Pallet",
            ScannedCode = code,
            Fields = new()
            {
                new("Pallet Number", palletNumber),
                new("Work Order", first.WorkOrder),
                new("Box Count (active)", boxCount.ToString()),
                new("Unit Count (active)", unitCount.ToString()),
                new("PO Number", first.PoNumber),
                new("Inbound Reference", first.InboundReference),
                new("Warehouse Reference", first.WarehouseReference),
                new("Delivery Address", first.DeliveryAddress),
                new("Pallet Reprinted?", everReprinted ? $"Yes ({rows.Max(r => r.PalletReprintCount)}x)" : "No"),
                new("Last Pallet Reprint At", lastReprintAt?.ToString("yyyy-MM-dd HH:mm")),
                new("Inbound Code", inbound?.InboundCode),
                new("Inbound Date", inbound?.ScannedAt.ToString("yyyy-MM-dd HH:mm")),
                new("Inbound By", inbound?.ScannedBy),
                new("Outbound Status", SakuraOutboundLookupHelper.OutboundStatusText(outboundByPallet, palletNumber)),
                new("Outbound Code", outbound?.OutboundCode),
                new("Outbound Date", outbound?.ShippedAt.ToString("yyyy-MM-dd HH:mm")),
                new("Outbound By", outbound?.ShippedBy),
            },
            Sections = new()
            {
                new SakuraLookupSection
                {
                    Title = $"Cartons in this pallet ({rows.Count})",
                    Columns = new() { "Carton Number", "Work Order", "Color", "Condition", "Serial Count", "Scan Date", "Deleted?", "Reprinted?" },
                    Rows = rows.Select(r => new List<string?>
                    {
                        r.CartonNumber, r.WorkOrder, r.Color, r.Condition, r.CountSerial.ToString(),
                        r.ScanDate.ToString("yyyy-MM-dd HH:mm"), r.IsDeleted ? "Yes" : "No", r.IsReprint ? "Yes" : "No"
                    }).ToList()
                }
            }
        };
    }
}

// ── PO Number ─────────────────────────────────────────────────────────────────────────────────
public class PoNumberLookupHandler : ISakuraLookupHandler
{
    private readonly AppDbContext _db;
    public PoNumberLookupHandler(AppDbContext db) => _db = db;

    public string TypeKey => "PONumber";

    // PO Number là free text operator tự gõ lúc in tem Pallet (không có format cố định trong
    // PrintApp) — nhưng theo thực tế đang dùng toàn số (VD "72779673"), dùng làm gợi ý ưu tiên.
    public bool CanHandle(string code) => code.Length > 0 && code.All(char.IsDigit);

    public async Task<SakuraLookupResponse?> ResolveAsync(string code)
    {
        var rows = await _db.Database
            .SqlQuery<SakuraCartonTraceRow>($"EXEC dbo.sp_Sakura_Trace_PoNumber @PoNumber = {code}")
            .ToListAsync();

        if (rows.Count == 0) return null;

        var activeRows = rows.Where(r => !r.IsDeleted).ToList();

        // Inbound/Warehouse Reference + Delivery Address là snapshot RIÊNG theo từng lần in tem
        // Pallet (BuildPalletLabelZplAsync) — 1 PO có nhiều Pallet thì mỗi Pallet có thể mang giá
        // trị khác nhau, nên PHẢI giữ theo từng dòng Pallet, không được gộp chung 1 giá trị đại
        // diện cho cả PO (dễ hiểu nhầm là dữ liệu chung của PO).
        var pallets = rows.GroupBy(r => r.PalletNumber ?? r.PalletId ?? "(no Pallet assigned)")
            .Select(g => new
            {
                PalletNumber = g.Key,
                WorkOrder = g.Select(x => x.WorkOrder).FirstOrDefault(),
                BoxCount = g.Count(r => !r.IsDeleted),
                UnitCount = g.Where(r => !r.IsDeleted).Sum(r => r.CountSerial),
                LastScan = g.Max(r => r.ScanDate),
                InboundReference = g.Select(x => x.InboundReference).FirstOrDefault(v => !string.IsNullOrEmpty(v)),
                WarehouseReference = g.Select(x => x.WarehouseReference).FirstOrDefault(v => !string.IsNullOrEmpty(v)),
                DeliveryAddress = g.Select(x => x.DeliveryAddress).FirstOrDefault(v => !string.IsNullOrEmpty(v))
            })
            .OrderBy(p => p.PalletNumber)
            .ToList();

        var workOrders = rows.Select(r => r.WorkOrder).Where(w => !string.IsNullOrEmpty(w)).Distinct().ToList();

        var outboundByPallet = await SakuraOutboundLookupHelper.GetOutboundInfoAsync(_db, pallets.Select(p => (string?)p.PalletNumber));

        return new SakuraLookupResponse
        {
            TypeKey = TypeKey,
            TypeLabel = "PO Number",
            ScannedCode = code,
            Fields = new()
            {
                new("PO Number", code),
                new("Pallet Count", pallets.Count.ToString()),
                new("Carton Count (active)", activeRows.Count.ToString()),
                new("Unit Count (active)", activeRows.Sum(r => r.CountSerial).ToString()),
                new("Work Order(s)", string.Join(", ", workOrders)),
            },
            Sections = new()
            {
                new SakuraLookupSection
                {
                    Title = $"Pallets under this PO ({pallets.Count})",
                    Columns = new() { "Pallet Number", "Work Order", "Box Count", "Unit Count", "Last Scan", "Inbound Reference", "Warehouse Reference", "Delivery Address", "Outbound Status", "Outbound Date" },
                    Rows = pallets.Select(p =>
                    {
                        outboundByPallet.TryGetValue(p.PalletNumber, out var ob);
                        return new List<string?>
                        {
                            p.PalletNumber, p.WorkOrder, p.BoxCount.ToString(), p.UnitCount.ToString(), p.LastScan.ToString("yyyy-MM-dd HH:mm"),
                            p.InboundReference, p.WarehouseReference, p.DeliveryAddress,
                            SakuraOutboundLookupHelper.OutboundStatusText(outboundByPallet, p.PalletNumber), ob?.ShippedAt.ToString("yyyy-MM-dd HH:mm")
                        };
                    }).ToList()
                },
                new SakuraLookupSection
                {
                    Title = $"All cartons under this PO ({rows.Count})",
                    Columns = new() { "Carton Number", "Pallet Number", "Work Order", "Color", "Condition", "Serial Count", "Scan Date", "Deleted?" },
                    Rows = rows.Select(r => new List<string?>
                    {
                        r.CartonNumber, r.PalletNumber, r.WorkOrder, r.Color, r.Condition, r.CountSerial.ToString(),
                        r.ScanDate.ToString("yyyy-MM-dd HH:mm"), r.IsDeleted ? "Yes" : "No"
                    }).ToList()
                }
            }
        };
    }
}

// ── Work Order ────────────────────────────────────────────────────────────────────────────────
public class WorkOrderLookupHandler : ISakuraLookupHandler
{
    private readonly AppDbContext _db;
    private readonly ViidooService _viidoo;
    public WorkOrderLookupHandler(AppDbContext db, ViidooService viidoo)
    {
        _db = db;
        _viidoo = viidoo;
    }

    public string TypeKey => "WorkOrder";

    // Work Order không có format cố định trong PrintApp (Odoo tự đặt tên WO) — không đoán được
    // qua prefix, để SakuraLookupService fallback thử handler này sau các handler có format rõ.
    public bool CanHandle(string code) => false;

    public async Task<SakuraLookupResponse?> ResolveAsync(string code)
    {
        // ── Odoo/Viidoo — best-effort, lỗi cookie/mạng không được chặn phần dữ liệu local.
        string? odooProductCode = null, odooColor = null, odooEan = null;
        decimal? odooQuantity = null;
        try
        {
            var odoo = await _viidoo.SearchAsync(code);
            if (odoo != null)
            {
                odooProductCode = odoo.ProductCode;
                odooColor = odoo.Color;
                odooQuantity = odoo.Quantity;
                if (odoo.ProductId is int pid)
                    odooEan = await _viidoo.GetProductEanAsync(pid);
            }
        }
        catch
        {
            // Best-effort — xem lý do ở SerialLookupHandler.
        }

        int printedQuantity = await _db.SnLabelPrints.AsNoTracking().CountAsync(x => x.WorkOrder == code);

        var cartonRows = await _db.CartonSnScanLogs.AsNoTracking()
            .Where(x => x.WorkOrder == code)
            .ToListAsync();

        var backPanelStatusCounts = await _db.BackPanelLaserLogs.AsNoTracking()
            .Where(x => x.WorkOrder == code)
            .GroupBy(x => x.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Status, g => g.Count, StringComparer.OrdinalIgnoreCase);

        var middleStatusCounts = await _db.MiddleLogs.AsNoTracking()
            .Where(x => x.WorkOrder == code)
            .GroupBy(x => x.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Status, g => g.Count, StringComparer.OrdinalIgnoreCase);

        bool foundAnywhere = odooProductCode != null || printedQuantity > 0 || cartonRows.Count > 0
            || backPanelStatusCounts.Count > 0 || middleStatusCounts.Count > 0;
        if (!foundAnywhere) return null;

        static string CountFor(Dictionary<string, int> counts, string status) =>
            counts.TryGetValue(status, out var n) ? n.ToString() : "0";

        int? remainingQuantity = odooQuantity.HasValue ? (int?)Math.Max(0, (int)odooQuantity.Value - printedQuantity) : null;

        var activeCartons = cartonRows.Where(x => !x.IsDeleted).ToList();
        var pallets = cartonRows.GroupBy(r => r.PalletNumber ?? r.PalletId)
            .Where(g => g.Key != null)
            .Select(g => new
            {
                PalletNumber = g.Key,
                BoxCount = g.Count(r => !r.IsDeleted),
                UnitCount = g.Where(r => !r.IsDeleted).Sum(r => r.CountSerial),
                LastScan = g.Max(r => r.ScanDate)
            })
            .OrderBy(p => p.PalletNumber)
            .ToList();

        var outboundByPallet = await SakuraOutboundLookupHelper.GetOutboundInfoAsync(_db, pallets.Select(p => p.PalletNumber));

        return new SakuraLookupResponse
        {
            TypeKey = TypeKey,
            TypeLabel = "Work Order",
            ScannedCode = code,
            Fields = new()
            {
                new("Work Order", code),
                new("Product Code (Viidoo)", odooProductCode),
                new("Product Color (Viidoo)", odooColor),
                new("EAN (Viidoo)", odooEan),
                new("WO Quantity (Viidoo)", odooQuantity?.ToString()),
                new("Printed Quantity", printedQuantity.ToString()),
                new("Remaining Quantity", remainingQuantity?.ToString()),
                new("Carton Count (active)", activeCartons.Count.ToString()),
                new("Unit Count (active)", activeCartons.Sum(x => x.CountSerial).ToString()),
                new("Pallet Count", pallets.Count.ToString()),
            },
            Sections = new()
            {
                new SakuraLookupSection
                {
                    Title = "Station Pass / Fail Summary",
                    Columns = new() { "Station", "Pass", "Fail", "Pending" },
                    Rows = new()
                    {
                        new List<string?> { "Back Panel (Laser)", CountFor(backPanelStatusCounts, "PASS"), CountFor(backPanelStatusCounts, "FAIL"), CountFor(backPanelStatusCounts, "PENDING") },
                        new List<string?> { "Middle Panel (KQSX)", CountFor(middleStatusCounts, "PASS"), CountFor(middleStatusCounts, "FAIL"), CountFor(middleStatusCounts, "PENDING") },
                    }
                },
                new SakuraLookupSection
                {
                    Title = $"Pallets under this Work Order ({pallets.Count})",
                    Columns = new() { "Pallet Number", "Box Count", "Unit Count", "Last Scan", "Outbound Status", "Outbound Date" },
                    Rows = pallets.Select(p =>
                    {
                        outboundByPallet.TryGetValue(p.PalletNumber ?? "", out var ob);
                        return new List<string?>
                        {
                            p.PalletNumber, p.BoxCount.ToString(), p.UnitCount.ToString(), p.LastScan.ToString("yyyy-MM-dd HH:mm"),
                            SakuraOutboundLookupHelper.OutboundStatusText(outboundByPallet, p.PalletNumber), ob?.ShippedAt.ToString("yyyy-MM-dd HH:mm")
                        };
                    }).ToList()
                }
            }
        };
    }
}

// ── Warehouse Transfer / Picking (stock.picking, VD "WH/INT/00107") ─────────────────────────────
// Dùng chung ViidooService.GetPickingMoveLinesAsync với /sakura/whlabel — trả về các dòng
// stock.move.line (Lot, Product, Qty, From, To) thuộc picking.
public class PickingLookupHandler : ISakuraLookupHandler
{
    private readonly ViidooService _viidoo;
    public PickingLookupHandler(ViidooService viidoo) => _viidoo = viidoo;

    public string TypeKey => "Picking";

    // Picking Name (Odoo stock.picking) luôn có dạng "<Kho>/<Loại>/<Số>", VD "WH/INT/00107" —
    // không loại mã nào khác trong Sakura chứa dấu "/", dùng làm gợi ý ưu tiên an toàn.
    public bool CanHandle(string code) => code.Contains('/');

    public async Task<SakuraLookupResponse?> ResolveAsync(string code)
    {
        List<ViidooPickingMoveLine> lines;
        try
        {
            lines = await _viidoo.GetPickingMoveLinesAsync(code);
        }
        catch
        {
            // Best-effort — lỗi cookie/mạng Odoo không được chặn, coi như không tìm thấy để
            // handler khác (VD Carton) vẫn có cơ hội thử nếu mã trùng lặp tình cờ.
            return null;
        }

        if (lines.Count == 0) return null;

        return new SakuraLookupResponse
        {
            TypeKey = TypeKey,
            TypeLabel = "Warehouse Transfer",
            ScannedCode = code,
            Fields = new()
            {
                new("Picking Name", code),
                new("Contact", lines.Select(l => l.Contact).FirstOrDefault(v => !string.IsNullOrEmpty(v))),
                new("Move Line Count", lines.Count.ToString()),
                new("Total Qty", lines.Sum(l => l.QtyDone).ToString("0.##")),
            },
            Sections = new()
            {
                new SakuraLookupSection
                {
                    Title = $"Move Lines ({lines.Count})",
                    Columns = new() { "Lot Number", "Product", "Qty", "From", "To", "Contact" },
                    Rows = lines.Select(l => new List<string?>
                    {
                        l.LotName, l.ProductName, l.QtyDone.ToString("0.##"), l.LocationName, l.LocationDestName, l.Contact
                    }).ToList()
                }
            }
        };
    }
}

// ── Lot Number (tra ngược từ stock.move.line, VD "20260803-001") ────────────────────────────────
// Chiều ngược lại của PickingLookupHandler — quét Lot Number thay vì Picking Name, trả về đúng
// bộ dữ liệu tương tự (Product/Qty/From/To) kèm luôn Picking Name (có thể nhiều Picking nếu lot
// đã qua nhiều lần chuyển kho, VD nhập rồi xuất).
public class LotMoveLineLookupHandler : ISakuraLookupHandler
{
    private readonly ViidooService _viidoo;
    public LotMoveLineLookupHandler(ViidooService viidoo) => _viidoo = viidoo;

    public string TypeKey => "LotNumber";

    // Lot Number (Odoo stock.production.lot) có 2 dạng:
    //   1. "<8 số ngày>-<số thứ tự>", VD "20260803-001"
    //   2. Tiền tố chữ + ngày thuần số, VD "INST20260915" (toàn chữ đầu, toàn số cuối ≥6 chữ số)
    // Dạng 2 không trùng Serial (RM15A... có số xen lẫn trong tiền tố) hay Inbound/Outbound (IN/OUT + đúng 5 số).
    public bool CanHandle(string code) =>
        Regex.IsMatch(code, @"^\d{6,}-\d{2,}$") ||
        Regex.IsMatch(code, @"^[A-Za-z]+\d{6,}$");

    public async Task<SakuraLookupResponse?> ResolveAsync(string code)
    {
        List<ViidooPickingMoveLine> lines;
        try
        {
            lines = await _viidoo.GetMoveLinesByLotNameAsync(code);
        }
        catch
        {
            // Best-effort — lỗi cookie/mạng Odoo không được chặn, coi như không tìm thấy để
            // handler khác vẫn có cơ hội thử nếu mã trùng lặp tình cờ.
            return null;
        }

        if (lines.Count == 0) return null;

        var pickings = lines.Select(l => l.PickingName).Where(p => !string.IsNullOrEmpty(p)).Distinct().ToList();
        var contacts = lines.Select(l => l.Contact).Where(c => !string.IsNullOrEmpty(c)).Distinct().ToList();

        return new SakuraLookupResponse
        {
            TypeKey = TypeKey,
            TypeLabel = "Lot Number",
            ScannedCode = code,
            Fields = new()
            {
                new("Lot Number", code),
                new("Picking(s)", string.Join(", ", pickings)),
                new("Contact(s)", string.Join(", ", contacts)),
                new("Move Line Count", lines.Count.ToString()),
                new("Total Qty", lines.Sum(l => l.QtyDone).ToString("0.##")),
            },
            Sections = new()
            {
                new SakuraLookupSection
                {
                    Title = $"Move Lines ({lines.Count})",
                    Columns = new() { "Picking Name", "Product", "Qty", "From", "To", "Contact" },
                    Rows = lines.Select(l => new List<string?>
                    {
                        l.PickingName, l.ProductName, l.QtyDone.ToString("0.##"), l.LocationName, l.LocationDestName, l.Contact
                    }).ToList()
                }
            }
        };
    }
}

// ── Inbound Code (Nhập kho /sakura/whlabel, VD "IN00001") ───────────────────────────────────────
public class InboundLookupHandler : ISakuraLookupHandler
{
    private readonly AppDbContext _db;
    public InboundLookupHandler(AppDbContext db) => _db = db;

    public string TypeKey => "Inbound";

    // InboundCode tự sinh luôn có dạng "IN" + 5 chữ số (xem PmcWarehouseService.NextCodeAsync).
    public bool CanHandle(string code) => Regex.IsMatch(code, @"^IN\d{5}$", RegexOptions.IgnoreCase);

    public async Task<SakuraLookupResponse?> ResolveAsync(string code)
    {
        string trimmed = code.Trim();
        var inbound = await _db.SakuraWarehouseInbounds.AsNoTracking()
            .Include(x => x.Pallets)
            .FirstOrDefaultAsync(x => x.InboundCode == trimmed);
        if (inbound == null) return null;

        var pallets = inbound.Pallets.OrderBy(p => p.Id).ToList();
        int inStockCount = pallets.Count(p => p.Status == "in_stock");
        // Status cấp phiếu suy ra sống, cùng công thức với PmcWarehouseService.ComputeInboundStatus.
        string overallStatus = pallets.Count == 0 || inStockCount == pallets.Count ? "in_stock"
            : inStockCount == 0 ? "shipped" : "partial";

        var outboundByPallet = await SakuraOutboundLookupHelper.GetOutboundInfoAsync(_db, pallets.Select(p => (string?)p.PalletNumber));

        var palletNumbers = pallets.Select(p => p.PalletNumber).ToList();
        var cartons = await _db.CartonSnScanLogs.AsNoTracking()
            .Where(c => c.PalletNumber != null && palletNumbers.Contains(c.PalletNumber) && !c.IsDeleted)
            .OrderBy(c => c.PalletNumber).ThenBy(c => c.CartonNumber)
            .ToListAsync();

        return new SakuraLookupResponse
        {
            TypeKey = TypeKey,
            TypeLabel = "Inbound",
            ScannedCode = code,
            Fields = new()
            {
                new("Inbound Code", inbound.InboundCode),
                new("Product", inbound.ProductName),
                new("Product Code", inbound.ProductCode),
                new("Status", overallStatus),
                new("Pallet Count", pallets.Count.ToString()),
                new("In Stock Count", inStockCount.ToString()),
                new("Total Quantity", pallets.Sum(p => p.Quantity).ToString("0.##")),
                new("Created At", inbound.CreatedAt.ToString("yyyy-MM-dd HH:mm")),
                new("Created By", inbound.CreatedBy),
            },
            Sections = new()
            {
                new SakuraLookupSection
                {
                    Title = $"Pallets in this Inbound ({pallets.Count})",
                    Columns = new() { "Pallet Number", "Work Order", "Color", "Quantity", "Scanned At", "Scanned By", "Status", "Outbound Code", "Outbound Date" },
                    Rows = pallets.Select(p =>
                    {
                        outboundByPallet.TryGetValue(p.PalletNumber, out var ob);
                        return new List<string?>
                        {
                            p.PalletNumber, p.WorkOrder, p.Color, p.Quantity.ToString("0.##"),
                            p.ScannedAt.ToString("yyyy-MM-dd HH:mm"), p.ScannedBy, p.Status,
                            ob?.OutboundCode, ob?.ShippedAt.ToString("yyyy-MM-dd HH:mm")
                        };
                    }).ToList()
                },
                new SakuraLookupSection
                {
                    Title = $"Cartons across these pallets ({cartons.Count})",
                    Columns = new() { "Carton Number", "Pallet Number", "Work Order", "Color", "Condition", "Serial Count", "Scan Date" },
                    Rows = cartons.Select(c => new List<string?>
                    {
                        c.CartonNumber, c.PalletNumber, c.WorkOrder, c.Color, c.Condition, c.CountSerial.ToString(),
                        c.ScanDate.ToString("yyyy-MM-dd HH:mm")
                    }).ToList()
                }
            }
        };
    }
}

// ── Outbound Code (Xuất kho /sakura/whlabel, VD "OUT00001") ─────────────────────────────────────
public class OutboundLookupHandler : ISakuraLookupHandler
{
    private readonly AppDbContext _db;
    public OutboundLookupHandler(AppDbContext db) => _db = db;

    public string TypeKey => "Outbound";

    // OutboundCode tự sinh luôn có dạng "OUT" + 5 chữ số (xem PmcWarehouseService.NextCodeAsync).
    public bool CanHandle(string code) => Regex.IsMatch(code, @"^OUT\d{5}$", RegexOptions.IgnoreCase);

    public async Task<SakuraLookupResponse?> ResolveAsync(string code)
    {
        string trimmed = code.Trim();
        var outbound = await _db.SakuraWarehouseOutbounds.AsNoTracking()
            .Include(x => x.Pallets)
            .FirstOrDefaultAsync(x => x.OutboundCode == trimmed);
        if (outbound == null) return null;

        var pallets = outbound.Pallets.OrderBy(p => p.Id).ToList();

        // Product hiển thị chỉ để tham khảo, tra ngược từ phiếu Nhập kho gốc của từng Pallet — giống
        // PmcWarehouseService.LoadProductByOutboundPalletsAsync (Xuất kho không lưu Product riêng).
        var inboundPalletIds = pallets.Select(p => p.InboundPalletId).Distinct().ToList();
        var productByInboundPalletId = inboundPalletIds.Count == 0
            ? new Dictionary<int, string>()
            : await _db.SakuraWarehouseInboundPallets.AsNoTracking()
                .Where(ip => inboundPalletIds.Contains(ip.Id))
                .Join(_db.SakuraWarehouseInbounds.AsNoTracking(), ip => ip.InboundId, i => i.Id, (ip, i) => new { ip.Id, i.ProductName })
                .ToDictionaryAsync(x => x.Id, x => x.ProductName);

        var palletNumbers = pallets.Select(p => p.PalletNumber).ToList();
        var cartons = await _db.CartonSnScanLogs.AsNoTracking()
            .Where(c => c.PalletNumber != null && palletNumbers.Contains(c.PalletNumber) && !c.IsDeleted)
            .OrderBy(c => c.PalletNumber).ThenBy(c => c.CartonNumber)
            .ToListAsync();

        return new SakuraLookupResponse
        {
            TypeKey = TypeKey,
            TypeLabel = "Outbound",
            ScannedCode = code,
            Fields = new()
            {
                new("Outbound Code", outbound.OutboundCode),
                new("Pallet Count", pallets.Count.ToString()),
                new("Total Quantity", pallets.Sum(p => p.Quantity).ToString("0.##")),
                new("Shipped At", outbound.CreatedAt.ToString("yyyy-MM-dd HH:mm")),
                new("Shipped By", outbound.CreatedBy),
            },
            Sections = new()
            {
                new SakuraLookupSection
                {
                    Title = $"Pallets in this Outbound ({pallets.Count})",
                    Columns = new() { "Pallet Number", "Work Order", "Color", "Quantity", "Product", "Scanned At", "Scanned By" },
                    Rows = pallets.Select(p => new List<string?>
                    {
                        p.PalletNumber, p.WorkOrder, p.Color, p.Quantity.ToString("0.##"),
                        productByInboundPalletId.TryGetValue(p.InboundPalletId, out var pn) ? pn : null,
                        p.ScannedAt.ToString("yyyy-MM-dd HH:mm"), p.ScannedBy
                    }).ToList()
                },
                new SakuraLookupSection
                {
                    Title = $"Cartons across these pallets ({cartons.Count})",
                    Columns = new() { "Carton Number", "Pallet Number", "Work Order", "Color", "Condition", "Serial Count", "Scan Date" },
                    Rows = cartons.Select(c => new List<string?>
                    {
                        c.CartonNumber, c.PalletNumber, c.WorkOrder, c.Color, c.Condition, c.CountSerial.ToString(),
                        c.ScanDate.ToString("yyyy-MM-dd HH:mm")
                    }).ToList()
                }
            }
        };
    }
}

// ── Carton Number ────────────────────────────────────────────────────────────────────────────
public class CartonLookupHandler : ISakuraLookupHandler
{
    private readonly AppDbContext _db;
    public CartonLookupHandler(AppDbContext db) => _db = db;

    public string TypeKey => "Carton";

    // Carton Number là mã ngoài hệ thống (scan từ tem carton có sẵn), không có format cố định
    // trong PrintApp — dùng làm handler catch-all cuối cùng khi Pallet/Serial không khớp.
    public bool CanHandle(string code) => true;

    public async Task<SakuraLookupResponse?> ResolveAsync(string code)
    {
        var rows = await _db.Database
            .SqlQuery<SakuraCartonTraceRow>($"EXEC dbo.sp_Sakura_Trace_Carton @CartonNumber = {code}")
            .ToListAsync();

        var row = rows.FirstOrDefault();
        if (row == null) return null;

        var serials = row.Serial.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

        var unpackLogs = await _db.CartonUnpackLogs.AsNoTracking()
            .Where(x => x.CartonNumber == row.CartonNumber)
            .OrderByDescending(x => x.UnpackedAt)
            .ToListAsync();

        // Carton chỉ "xuất kho" gián tiếp qua Pallet chứa nó (Xuất kho quét theo Pallet Number,
        // không theo từng Carton) — tra Outbound theo đúng Pallet Number của carton này.
        var outboundByPallet = await SakuraOutboundLookupHelper.GetOutboundInfoAsync(_db, new[] { row.PalletNumber });
        outboundByPallet.TryGetValue(row.PalletNumber ?? "", out var outbound);

        return new SakuraLookupResponse
        {
            TypeKey = TypeKey,
            TypeLabel = "Carton",
            ScannedCode = code,
            Fields = new()
            {
                new("Carton Number", row.CartonNumber),
                new("Work Order", row.WorkOrder),
                new("Color", row.Color),
                new("Condition", row.Condition),
                new("Serial Count", row.CountSerial.ToString()),
                new("Scan Date", row.ScanDate.ToString("yyyy-MM-dd HH:mm")),
                new("Pallet Number", row.PalletNumber),
                new("Deleted?", row.IsDeleted ? "Yes" : "No"),
                new("Reprinted?", row.IsReprint ? $"Yes ({row.ReprintCount}x, last {row.LastReprintAt:yyyy-MM-dd HH:mm})" : "No"),
                new("Rework Work Order", row.ReworkWorkOrder),
                new("Repack Count", row.RepackCount.ToString()),
                new("Last Repacked At", row.LastRepackedAt?.ToString("yyyy-MM-dd HH:mm")),
                new("Outbound Status", SakuraOutboundLookupHelper.OutboundStatusText(outboundByPallet, row.PalletNumber)),
                new("Outbound Code", outbound?.OutboundCode),
                new("Outbound Date", outbound?.ShippedAt.ToString("yyyy-MM-dd HH:mm")),
                new("Outbound By", outbound?.ShippedBy),
            },
            Sections = new()
            {
                new SakuraLookupSection
                {
                    Title = $"Serials in this carton ({serials.Count})",
                    Columns = new() { "Serial Number" },
                    Rows = serials.Select(s => new List<string?> { s }).ToList()
                },
                new SakuraLookupSection
                {
                    Title = "Unpack / Rework history",
                    Columns = new() { "Serial Number", "Status", "Rework WO", "Rework Type", "Unpacked At", "Reworked At", "Repacked At" },
                    Rows = unpackLogs.Select(u => new List<string?>
                    {
                        u.SerialNumber, u.Status, u.ReworkWorkOrder, u.ReworkType,
                        u.UnpackedAt.ToString("yyyy-MM-dd HH:mm"),
                        u.ReworkedAt?.ToString("yyyy-MM-dd HH:mm"),
                        u.RepackedAt?.ToString("yyyy-MM-dd HH:mm")
                    }).ToList()
                }
            }
        };
    }
}

// ── Serial Number ────────────────────────────────────────────────────────────────────────────
public class SerialLookupHandler : ISakuraLookupHandler
{
    private readonly AppDbContext _db;
    private readonly ViidooService _viidoo;
    public SerialLookupHandler(AppDbContext db, ViidooService viidoo)
    {
        _db = db;
        _viidoo = viidoo;
    }

    public string TypeKey => "Serial";

    // Serial luôn bắt đầu bằng SakuraService.Model ("RM15A") — xem SakuraService.BuildSerial.
    public bool CanHandle(string code) => code.StartsWith(SakuraService.Model, StringComparison.OrdinalIgnoreCase);

    public async Task<SakuraLookupResponse?> ResolveAsync(string code)
    {
        // sp_Sakura_Trace_Serial CHỈ tìm ra gì đó khi serial đã có bản ghi ở SM_SNLabelPrint (bước
        // in tem SN Label) — serial đã qua Back Panel Laser/Middle Panel nhưng vì lý do gì đó
        // (VD lỗi ghi log) CHƯA có ở SM_SNLabelPrint thì SP trả về 0 dòng. Thay vì coi đó là
        // "không tìm thấy" luôn (như trước — "No data found" dù dữ liệu rõ ràng có ở trạm khác),
        // giờ query độc lập TỪNG bảng khác nhau TRƯỚC, rồi mới quyết định "tìm thấy hay không" dựa
        // trên CẢ row của SP LẪN các bảng này — không sửa gì ở SP (giữ nguyên bản gốc, đơn giản,
        // đã test kỹ) để tránh rủi ro lỗi mapping cột khi viết lại câu SQL thô.
        var rows = await _db.Database
            .SqlQuery<SakuraSerialTraceRow>($"EXEC dbo.sp_Sakura_Trace_Serial @SerialNumber = {code}")
            .ToListAsync();

        var row = rows.FirstOrDefault();

        var scanLogs = await _db.SnLabelScanLogs.AsNoTracking()
            .Where(x => x.SerialNumber == code)
            .OrderBy(x => x.Timeline)
            .ToListAsync();

        var unpackLogs = await _db.CartonUnpackLogs.AsNoTracking()
            .Where(x => x.SerialNumber == code)
            .OrderBy(x => x.UnpackedAt)
            .ToListAsync();

        var backPanelLogs = await _db.BackPanelLaserLogs.AsNoTracking()
            .Where(x => x.SerialNumber == code)
            .OrderBy(x => x.Timeline)
            .ToListAsync();

        var middleLogs = await _db.MiddleLogs.AsNoTracking()
            .Where(x => x.SerialNumber == code)
            .OrderBy(x => x.Timeline)
            .ToListAsync();

        var dimensionResults = await _db.MiddleDimensionCheckResults.AsNoTracking()
            .Where(x => x.UNIT_SN == code)
            .OrderBy(x => x.DATE_TIME)
            .ToListAsync();

        // Ngoài match trực tiếp serial_code, còn phải match cả serial "con" nằm bên trong JSON
        // component_list — VD serial Middle Panel (A0262230121) không có dòng nào ở serial_code
        // (Viindoo chỉ ghi theo serial Back Panel), nhưng vẫn đã được tiêu thụ ở dòng FG của serial
        // Back Panel -> tra theo Middle Panel vẫn phải thấy được dòng "nhập kết quả" đó.
        var productionInputLogs = await _db.ProductionInputLogs.AsNoTracking()
            .Where(x => x.SerialCode == code
                || (x.ComponentList != null && x.ComponentList.Contains($"\"lotNumber\":\"{code}\"")))
            .OrderBy(x => x.DateFinished)
            .ToListAsync();

        // 1 bảng SM_FQCBP_H dùng chung cho CẢ 3 trạm FQC (FQC02, FQC04, FQCBP) — trạm nào nằm
        // trong cột Station, không phải 3 bảng riêng.
        var fqcLogs = await _db.FqcCheckLogs.AsNoTracking()
            .Where(x => x.SerialNumber == code)
            .OrderBy(x => x.Timeline)
            .ToListAsync();

        // Không tìm thấy ở BẤT KỲ nguồn nào (kể cả SP) -> mới thật sự là "No data found". Tìm
        // thấy ở ít nhất 1 nguồn (VD chỉ có ở Back Panel Laser, chưa từng qua SN Label Print) ->
        // vẫn trả kết quả, chỉ là các cột lấy từ SP (Model/Variant/PrintedAt...) sẽ để trống —
        // dùng "row rỗng" chỉ có SerialNumber làm chỗ dựa để build Fields/journey bên dưới.
        bool foundAnywhere = row != null || scanLogs.Count > 0 || unpackLogs.Count > 0
            || backPanelLogs.Count > 0 || middleLogs.Count > 0 || dimensionResults.Count > 0
            || productionInputLogs.Count > 0 || fqcLogs.Count > 0;
        if (!foundAnywhere) return null;

        row ??= new SakuraSerialTraceRow { SerialNumber = code };

        string cartonDeletedField = row.CartonNumber == null
            ? "N/A — not packed into a carton yet"
            : (row.CartonIsDeleted == true ? "Yes" : "No");

        // ── Enrich với thông tin sản phẩm từ Odoo/Viidoo — Serial không tồn tại trong Odoo,
        // chỉ Work Order mới có, nên phải tra ngược qua PrintWorkOrder. Best-effort: lỗi Odoo
        // (cookie hết hạn, network...) không được làm hỏng cả kết quả lookup, chỉ để trống phần này.
        // (Product Color/EAN (Odoo) không hiển thị ở kết quả Serial nữa -> không cần tra thêm.)
        string? odooProductCode = null;
        decimal? odooQuantity = null;
        if (!string.IsNullOrWhiteSpace(row.PrintWorkOrder))
        {
            try
            {
                var odoo = await _viidoo.SearchAsync(row.PrintWorkOrder);
                if (odoo != null)
                {
                    odooProductCode = odoo.ProductCode;
                    odooQuantity = odoo.Quantity;
                }
            }
            catch
            {
                // Best-effort — Odoo có thể chưa cấu hình cookie hoặc đang lỗi mạng, không chặn
                // phần còn lại của kết quả lookup vì lỗi này.
            }
        }

        // Fetch product name cho từng MasterWoCode xuất hiện trong MES entries (best-effort).
        var mesWos = productionInputLogs
            .Where(p => !string.IsNullOrWhiteSpace(p.MasterWoCode))
            .Select(p => p.MasterWoCode!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var productNameByMesWo = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var wo in mesWos)
        {
            try
            {
                var name = await _viidoo.GetProductNameByWorkOrderAsync(wo);
                if (!string.IsNullOrWhiteSpace(name))
                    productNameByMesWo[wo] = name;
            }
            catch { }
        }

        // Serial chỉ "nhập/xuất kho" gián tiếp qua Pallet chứa Carton của nó (Nhập/Xuất kho quét
        // theo Pallet Number, không theo từng Serial) — tra Inbound/Outbound theo đúng Pallet
        // Number của serial này (nếu đã đóng gói vào carton/pallet nào đó).
        // Đã từng được reprint tem Giftbox SN qua tab "Check & Reprint Giftbox" của Customer Unpack
        // Check (/sakura/unpackcheck) chưa — khác hẳn "Reprinted?" ở trên (đếm MỌI lần reprint qua
        // /sakura/snlabel, kể cả reprint thường/rework). Chỉ tính dòng DidPrint=true + PrintResult=
        // PASS (in thật sự thành công, không tính lần check/verify hay lần in lỗi) — lấy dòng MỚI
        // NHẤT nếu có nhiều lần.
        var customerReprintLog = await _db.UnpackCheckLogs.AsNoTracking()
            .Where(x => x.Tab == "Reprint" && x.SerialNumber == code && x.DidPrint && x.PrintResult == "PASS")
            .OrderByDescending(x => x.Timeline)
            .FirstOrDefaultAsync();
        string customerReprintField = customerReprintLog != null
            ? $"Yes ({customerReprintLog.Timeline:yyyy-MM-dd HH:mm})"
            : "No";

        var inboundByPallet = await SakuraInboundLookupHelper.GetInboundInfoAsync(_db, new[] { row.PalletNumber });
        inboundByPallet.TryGetValue(row.PalletNumber ?? "", out var inbound);
        var outboundByPallet = await SakuraOutboundLookupHelper.GetOutboundInfoAsync(_db, new[] { row.PalletNumber });
        outboundByPallet.TryGetValue(row.PalletNumber ?? "", out var outbound);

        // ── Gộp mọi trạm serial này đã đi qua thành 1 timeline duy nhất, sắp theo thời gian —
        // đúng ý "đường đi" (đang ở bước nào, đã qua trạm nào) thay vì tách rời từng bảng.
        var journey = new List<(DateTime Time, string Station, string Status, string? Detail)>();

        foreach (var s in scanLogs)
            journey.Add((s.Timeline, "SN Label Print", s.Status,
                s.FailedStep.HasValue ? $"Failed step {s.FailedStep}" : s.Ean));

        foreach (var b in backPanelLogs)
            journey.Add((b.Timeline, "Back Panel (Laser)", b.Status, b.FailReason ?? (b.FailedStep.HasValue ? $"Failed step {b.FailedStep}" : null)));

        foreach (var m in middleLogs)
            journey.Add((m.Timeline, "Middle Panel (Enter KQSX)", m.Status, m.FailReason ?? (m.FailedStep.HasValue ? $"Failed step {m.FailedStep}" : null)));

        foreach (var d in dimensionResults)
            journey.Add((d.DATE_TIME, "Middle Panel (Magnet Dimension Test)", d.STATUS ?? "", null));

        // Station lấy thẳng từ cột Station (FQC02/FQC04/FQCBP) — không cố định như các trạm
        // khác nên không map qua StationActivityMap, dùng tiền tố "FQC Check|" để
        // SplitStationActivity tách ra Station=Station gốc, Activity="Check Product in {Station}".
        foreach (var f in fqcLogs)
        {
            string? detail = string.Equals(f.Status, "PASS", StringComparison.OrdinalIgnoreCase)
                ? f.ItemCode
                : string.Join(" — ", new[] { f.NgCode, f.NgReason ?? f.NgDescription }.Where(s => !string.IsNullOrWhiteSpace(s)));
            // Đổi tên hiển thị FQCBP -> FQCFG (chỉ hiển thị, dữ liệu gốc trong DB vẫn là FQCBP).
            string stationDisplay = string.Equals(f.Station, "FQCBP", StringComparison.OrdinalIgnoreCase) ? "FQCFG" : f.Station;
            journey.Add((f.Timeline, $"FQC Check|{stationDisplay}", f.Status, string.IsNullOrWhiteSpace(detail) ? null : detail));
        }

        // DateFinished ghi bởi API của đồng nghiệp (hệ UTC+7), còn hệ thống này chạy giờ Trung Quốc
        // (UTC+8) -> +1 giờ CHỈ lúc hiển thị để khớp múi giờ hệ thống, không sửa dữ liệu gốc trong DB.
        //
        // 1 serial có thể có NHIỀU dòng "nhập kết quả sản xuất (MES)" ở các trạm khác nhau, cần
        // phân biệt rõ chứ không gộp chung "MES Station" (dễ hiểu lầm):
        //   - component_list rỗng ("[]")      -> nhập ở Back Panel, hàng WIP        -> MES Station (WIP)
        //   - component_list có dữ liệu       -> nhập ở Middle Panel, ghép thành    -> MES Station (FG)
        //                                          sản phẩm hoàn chỉnh (gồm cả serial Back Panel + Middle Panel)
        //   - trùng phút với 1 dòng SN Label Print -> nhập ở trạm SN Gift Box (đóng gói) -> MES Station (Package)
        foreach (var p in productionInputLogs.Where(p => p.DateFinished.HasValue))
        {
            var time = p.DateFinished!.Value.AddHours(1);
            bool isPackage = scanLogs.Any(s => s.Timeline.Year == time.Year && s.Timeline.Month == time.Month
                && s.Timeline.Day == time.Day && s.Timeline.Hour == time.Hour && s.Timeline.Minute == time.Minute);
            bool hasComponents = !string.IsNullOrWhiteSpace(p.ComponentList) && p.ComponentList.Trim() != "[]";

            string stationKey = isPackage ? "Production Result Entered (MES-Package)"
                : hasComponents ? "Production Result Entered (MES-FG)"
                : "Production Result Entered (MES-WIP)";

            string detail = $"WO {p.MasterWoCode}, Qty {p.ProductQty}";
            if (p.MasterWoCode != null && productNameByMesWo.TryGetValue(p.MasterWoCode, out var mesProductName))
                detail += $", {mesProductName}";
            if (hasComponents)
            {
                var otherSerials = ExtractOtherComponentSerials(p.ComponentList, code);
                if (otherSerials.Count > 0) detail += $" — includes {string.Join(", ", otherSerials)}";
            }

            journey.Add((time, stationKey, "ENTERED", detail));
        }

        if (row.CartonNumber != null && row.CartonScanDate.HasValue)
            journey.Add((row.CartonScanDate.Value, "Packed into Carton", "DONE", $"Carton {row.CartonNumber}"));

        if (inbound != null)
            journey.Add((inbound.ScannedAt, "Inbound - Received", "RECEIVED", $"Inbound {inbound.InboundCode}, Pallet {row.PalletNumber}"));

        if (outbound != null)
            journey.Add((outbound.ShippedAt, "Outbound - Shipped", "SHIPPED", $"Outbound {outbound.OutboundCode}, Pallet {row.PalletNumber}"));

        foreach (var u in unpackLogs)
        {
            journey.Add((u.UnpackedAt, "Rework — Unpack", "UNPACKED", $"Carton {u.CartonNumber}"));
            if (u.ReworkedAt.HasValue)
                journey.Add((u.ReworkedAt.Value, "Rework — Reprint", "REWORKED", u.ReworkWorkOrder));
            if (u.RepackedAt.HasValue)
                journey.Add((u.RepackedAt.Value, "Rework — Repack", "REPACKED", $"Carton {u.CartonNumber}"));
        }

        // ── Sort theo Time (làm tròn xuống phút — đúng độ chính xác hiển thị ở cột Time), rồi ưu
        // tiên "Production Result Entered (MES)" xếp SAU mọi sự kiện khác trùng phút đó. Lý do:
        // ở trạm Back Panel/Middle Panel, Check (pass) rồi mới Enter kết quả — 2 hành động cùng 1
        // lượt thao tác nên hay trùng giờ phút, nếu sort thuần theo Time dễ đảo ngược thứ tự hiển
        // thị (Enter hiện trước Check) gây hiểu lầm là nhập trước rồi mới check.
        var journeyRows = journey
            .OrderBy(j => new DateTime(j.Time.Year, j.Time.Month, j.Time.Day, j.Time.Hour, j.Time.Minute, 0))
            .ThenBy(j => j.Station.StartsWith("Production Result Entered (MES") ? 1 : 0)
            .ThenBy(j => j.Time)
            .Select(j =>
            {
                var (station, activity) = SplitStationActivity(j.Station);
                return new List<string?> { j.Time.ToString("yyyy-MM-dd HH:mm"), station, activity, j.Status, j.Detail };
            })
            .ToList();

        return new SakuraLookupResponse
        {
            TypeKey = TypeKey,
            TypeLabel = "Serial",
            ScannedCode = code,
            Fields = new()
            {
                new("Serial Number", row.SerialNumber),
                new("Model / Variant", $"{row.Model} {row.Variant}".Trim()),
                new("Color", row.PrintColor),
                new("Production Date", row.ProductionDate?.ToString("yyyy-MM-dd")),
                new("Work Order", row.PrintWorkOrder),
                new("Printed At", row.PrintedAt?.ToString("yyyy-MM-dd HH:mm")),
                new("Status", row.Status),
                new("EAN", row.Ean),
                new("Reprinted?", (row.ReprintCount ?? 0) > 0 ? $"Yes ({row.ReprintCount}x, last {row.LastReprintedAt:yyyy-MM-dd HH:mm})" : "No"),
                new("Reprinted per customer check", customerReprintField),
                new("Rework Work Order", row.ReworkWorkOrder),
                new("Carton Number", row.CartonNumber),
                new("Carton Work Order", row.CartonWorkOrder),
                new("Pallet Number", row.PalletNumber),
                new("Carton Deleted?", cartonDeletedField),
                new("Product Code (Viidoo)", odooProductCode),
                new("WO Quantity (Viidoo)", odooQuantity?.ToString()),
                new("Inbound Code", inbound?.InboundCode),
                new("Inbound Date", inbound?.ScannedAt.ToString("yyyy-MM-dd HH:mm")),
                new("Inbound By", inbound?.ScannedBy),
                new("Outbound Status", SakuraOutboundLookupHelper.OutboundStatusText(outboundByPallet, row.PalletNumber)),
                new("Outbound Code", outbound?.OutboundCode),
                new("Outbound Date", outbound?.ShippedAt.ToString("yyyy-MM-dd HH:mm")),
                new("Outbound By", outbound?.ShippedBy),
            },
            Sections = new()
            {
                new SakuraLookupSection
                {
                    Title = $"Production Journey ({journeyRows.Count} events)",
                    Columns = new() { "Time", "Station", "Activity", "Status", "Detail" },
                    Rows = journeyRows
                }
            }
        };
    }

    // ── Tên trạm thô ghi lúc journey.Add() ở trên gộp chung "trạm" và "việc làm tại trạm" vào 1
    // chuỗi (VD "Middle Panel (Enter KQSX)") — tách thành (Station, Activity) để hiển thị 2 cột
    // riêng trong Production Journey. Map cứng theo từng giá trị đã biết; giá trị lạ (chưa từng
    // gặp) thì Station = Activity = chuỗi gốc, không rớt mất dữ liệu.
    private static readonly Dictionary<string, (string Station, string Activity)> StationActivityMap = new()
    {
        ["Production Result Entered (MES-WIP)"] = ("MES Station (WIP)", "Production Result Entered"),
        ["Production Result Entered (MES-FG)"] = ("MES Station (FG)", "Production Result Entered"),
        ["Production Result Entered (MES-Package)"] = ("MES Station (Package)", "Production Result Entered"),
        ["Back Panel (Laser)"] = ("Back Panel", "Check & Print Laser"),
        ["Middle Panel (Magnet Dimension Test)"] = ("Magnet Dimension Station", "Magnet Dimension Test"),
        ["Middle Panel (Enter KQSX)"] = ("Middle Station", "Check Color & Serial Number"),
        ["SN Label Print"] = ("SN Gift Box Station", "SN Label Print"),
        ["Packed into Carton"] = ("Package Station", "Packed into Carton"),
        ["Packed into Pallet"] = ("Package Station", "Packed into Pallet"),
        ["Inbound - Received"] = ("Warehouse Inbound", "Received"),
        ["Outbound - Shipped"] = ("Warehouse Outbound", "Shipped"),
        ["Rework — Unpack"] = ("Rework Station", "Unpack"),
        ["Rework — Reprint"] = ("Rework Station", "Reprint"),
        ["Rework — Repack"] = ("Rework Station", "Repack"),
    };

    private const string FqcCheckPrefix = "FQC Check|";

    private static (string Station, string Activity) SplitStationActivity(string raw)
    {
        if (raw.StartsWith(FqcCheckPrefix, StringComparison.Ordinal))
        {
            string station = raw[FqcCheckPrefix.Length..];
            return (station, $"Check Product in {station}");
        }
        return StationActivityMap.TryGetValue(raw, out var mapped) ? mapped : (raw, raw);
    }

    // component_list là JSON array dạng [{"product_id":1611,"lotNumber":"A0262230121",...}, ...]
    // ghi lại các serial đã ghép vào dòng nhập FG này (VD Back Panel + Middle Panel) — lấy ra các
    // lotNumber KHÁC serial đang xem (excludeSerial) để show ở Detail, giúp biết dòng FG này gồm
    // (những) serial "con" nào. Parse lỗi/không phải JSON hợp lệ -> coi như không có gì, không chặn
    // kết quả lookup.
    private static List<string> ExtractOtherComponentSerials(string? componentListJson, string excludeSerial)
    {
        if (string.IsNullOrWhiteSpace(componentListJson)) return new();
        try
        {
            using var doc = JsonDocument.Parse(componentListJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return new();
            return doc.RootElement.EnumerateArray()
                .Select(e => e.TryGetProperty("lotNumber", out var ln) ? ln.GetString() : null)
                .Where(s => !string.IsNullOrWhiteSpace(s) && !string.Equals(s, excludeSerial, StringComparison.OrdinalIgnoreCase))
                .Select(s => s!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (JsonException)
        {
            return new();
        }
    }
}
