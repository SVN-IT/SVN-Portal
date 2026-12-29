using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PrintApp.Data;
using PrintApp.Models;

namespace PrintApp.Services;

// Trang PMC (/sakura/pmc) — hiển thị lại (READ-ONLY) PO Number/Inbound Reference/Warehouse
// Reference/Delivery Address theo Work Order, đọc THẲNG từ Odoo (4 field riêng trên mrp.production
// — xem ViidooService.SearchAsync/ListRecentWorkOrdersFromOdooAsync). Trang này KHÔNG sửa/lưu gì
// (đã bỏ tính năng Edit) — chỉ để PMC/LineLeader dò nhanh nhiều WO cùng lúc mà không cần mở Odoo,
// hoàn toàn không liên quan tới nguồn dữ liệu THẬT dùng lúc đóng gói (packing đọc thẳng từ Odoo qua
// SakuraController/SakuraService, không qua service này).
public class PmcService
{
    private readonly ViidooService _viidoo;
    private readonly AppDbContext _db;

    public PmcService(ViidooService viidoo, AppDbContext db)
    {
        _viidoo = viidoo;
        _db = db;
    }

    // Danh sách WO cho lưới ở trang PMC — auto-list từ Odoo (RM15A/C54, lọc theo dateFrom/dateTo
    // nếu có, xem ViidooService.ListRecentWorkOrdersFromOdooAsync), đã kèm sẵn 4 field Pallet Info
    // trong cùng 1 lượt gọi (không cần round-trip riêng cho từng dòng).
    public async Task<List<PmcPalletInfoRow>> GetGridAsync(DateTime? dateFrom = null, DateTime? dateTo = null)
    {
        var autoList = await _viidoo.ListRecentWorkOrdersFromOdooAsync(dateFrom, dateTo);
        return autoList.Select(ToRow).ToList();
    }

    // Ô tra WO thủ công ở trang PMC — tra 1 WO bất kỳ qua Odoo, dùng khi WO không nằm trong danh
    // sách gợi ý tự động (chưa đồng bộ, sai định dạng mã sản phẩm...). Cho phép gõ MỘT PHẦN mã WO
    // (VD "04467" khớp "NM/MO/04467" — Odoo tìm theo "ilike", xem ViidooService.SearchAsync) —
    // wo.WorkOrder trả về mã ĐẦY ĐỦ thật trên Odoo, không phải nguyên văn đã gõ.
    public async Task<PmcPalletInfoRow?> LookupWorkOrderAsync(string workOrder)
    {
        var wo = await _viidoo.SearchAsync(workOrder, allowCancelled: true);
        return wo == null ? null : ToRow(wo);
    }

    // Autocomplete Customer ở tab Create Shipment — proxy thẳng sang ViidooService.SearchCustomersAsync
    // (res.partner trên Odoo), FE gọi lại mỗi lần gõ (debounce) để lọc dần giống Odoo thật.
    public async Task<List<PmcCustomerRow>> SearchCustomersAsync(string? search)
    {
        var customers = await _viidoo.SearchCustomersAsync(search);
        return customers.Select(c => new PmcCustomerRow
        {
            Id = c.Id,
            DisplayName = c.DisplayName,
            AddressText = c.AddressText
        }).ToList();
    }

    // Autocomplete Product ở Order Lines (tab Create Shipment) — proxy thẳng sang
    // ViidooService.SearchProductsAsync (product.template trên Odoo).
    public async Task<List<PmcProductRow>> SearchProductsAsync(string? search)
    {
        var products = await _viidoo.SearchProductsAsync(search);
        return products.Select(p => new PmcProductRow
        {
            Id = p.Id,
            DisplayName = p.DisplayName,
            DefaultCode = p.DefaultCode ?? "",
            UomName = p.UomName ?? ""
        }).ToList();
    }

    // ── Create Shipment: lưu/list/xem chi tiết ──────────────────────────────────────────────────
    // Tạo mới 1 SM_Sakura_Shipment (bấm Confirm ở tab Create Shipment) — sinh OrderNumber tự động
    // dạng "S00001" NGAY TRONG transaction lưu (cùng pattern concurrency-safe với
    // SakuraService.GenerateAndAssignPalletNumberAsync — 2 request cùng lúc va chạm unique thì tự
    // retry). OrderDate LUÔN = thời điểm Confirm do SERVER tự set (SakuraService.ChinaNow() — hệ
    // thống Sakura triển khai cho thị trường Trung Quốc/HK, KHÔNG dùng giờ Việt Nam), KHÔNG nhận từ
    // client — tránh sai lệch đồng hồ máy trình duyệt hay bị giả mạo.
    private const int MaxOrderRunningNumber = 99999;

    public async Task<PmcShipmentDetail> CreateShipmentAsync(PmcCreateShipmentRequest req, string? createdBy)
    {
        if (string.IsNullOrWhiteSpace(req.CustomerName))
            throw new SakuraValidationException("shipment.customerMissing", "Thiếu Customer.");

        var validLines = BuildValidatedLines(req.Lines, shipmentId: null);

        DateTime now = SakuraService.ChinaNow();

        const int maxRetries = 5;
        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                string orderNumber = await NextOrderNumberAsync();

                var shipment = new SakuraShipment
                {
                    OrderNumber = orderNumber,
                    CustomerId = req.CustomerId,
                    CustomerName = req.CustomerName.Trim(),
                    InvoiceAddress = string.IsNullOrWhiteSpace(req.InvoiceAddress) ? null : req.InvoiceAddress.Trim(),
                    DeliveryAddress = string.IsNullOrWhiteSpace(req.DeliveryAddress) ? null : req.DeliveryAddress.Trim(),
                    CustomerAddress = string.IsNullOrWhiteSpace(req.CustomerAddress) ? null : req.CustomerAddress.Trim(),
                    PoErp = string.IsNullOrWhiteSpace(req.PoErp) ? null : req.PoErp.Trim(),
                    OrderDate = now,
                    ExpirationDate = req.ExpirationDate,
                    PaymentTerms = string.IsNullOrWhiteSpace(req.PaymentTerms) ? null : req.PaymentTerms,
                    DeadlineErp = req.DeadlineErp,
                    Notes = string.IsNullOrWhiteSpace(req.Notes) ? null : req.Notes,
                    Status = "confirmed",
                    CreatedAt = now,
                    CreatedBy = createdBy,
                    Lines = validLines
                };

                _db.SakuraShipments.Add(shipment);
                await _db.SaveChangesAsync();
                await tx.CommitAsync();

                return ToDetail(shipment);
            }
            catch (DbUpdateException ex) when (IsUniqueViolation(ex))
            {
                await tx.RollbackAsync();
                _db.ChangeTracker.Clear(); // bỏ entity vừa Add thất bại khỏi tracker, tránh dính vào lần retry sau
                continue;
            }
            catch
            {
                await tx.RollbackAsync();
                throw;
            }
        }

        throw new SakuraConflictException("shipment.numberCapacityExceeded", "Không thể sinh Order Number do tranh chấp đồng thời quá nhiều lần, vui lòng thử lại.");
    }

    // Sửa phiếu (Detail view, kiểu Odoo — click field để sửa, có nút Save) — CHỈ cho khi phiếu còn
    // "draft"/"confirmed". Từ "loading" trở lên (WH đã bắt đầu quét pallet, xem
    // PmcWhService.ScanPalletAsync) thì KHÓA CỨNG toàn bộ Edit (cả header lẫn Order Lines), tránh
    // PMC đổi Product/Quantity làm lệch DeliveredQty WH đang đối chiếu — cùng nguyên tắc với
    // DeleteShipmentsAsync. Order Lines được THAY TOÀN BỘ bằng danh sách mới trong request — an
    // toàn vì ở 2 trạng thái này DeliveredQty của mọi dòng chắc chắn = 0 (chưa có lượt quét nào),
    // không có gì để mất khi xoá dòng cũ đi thay dòng mới.
    public async Task<PmcShipmentDetail?> UpdateShipmentAsync(int id, PmcCreateShipmentRequest req, string? updatedBy)
    {
        var shipment = await _db.SakuraShipments.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
        if (shipment == null) return null;

        if (shipment.Status != "draft" && shipment.Status != "confirmed")
            throw new SakuraConflictException("shipment.editLocked", $"Shipment '{shipment.OrderNumber}' đã ở trạng thái '{shipment.Status}' (WH có thể đã bắt đầu xử lý), không thể sửa nữa.", new { orderNumber = shipment.OrderNumber, status = shipment.Status });

        if (string.IsNullOrWhiteSpace(req.CustomerName))
            throw new SakuraValidationException("shipment.customerMissing", "Thiếu Customer.");

        var validLines = BuildValidatedLines(req.Lines, shipmentId: shipment.Id);

        shipment.CustomerId = req.CustomerId;
        shipment.CustomerName = req.CustomerName.Trim();
        shipment.InvoiceAddress = string.IsNullOrWhiteSpace(req.InvoiceAddress) ? null : req.InvoiceAddress.Trim();
        shipment.DeliveryAddress = string.IsNullOrWhiteSpace(req.DeliveryAddress) ? null : req.DeliveryAddress.Trim();
        shipment.CustomerAddress = string.IsNullOrWhiteSpace(req.CustomerAddress) ? null : req.CustomerAddress.Trim();
        shipment.PoErp = string.IsNullOrWhiteSpace(req.PoErp) ? null : req.PoErp.Trim();
        shipment.ExpirationDate = req.ExpirationDate;
        shipment.PaymentTerms = string.IsNullOrWhiteSpace(req.PaymentTerms) ? null : req.PaymentTerms;
        shipment.DeadlineErp = req.DeadlineErp;
        shipment.Notes = string.IsNullOrWhiteSpace(req.Notes) ? null : req.Notes;
        shipment.UpdatedAt = SakuraService.ChinaNow();
        shipment.UpdatedBy = updatedBy;

        _db.SakuraShipmentLines.RemoveRange(shipment.Lines);
        shipment.Lines = validLines;

        await _db.SaveChangesAsync();
        return ToDetail(shipment);
    }

    // Dùng chung cho Create/Update — validate + build danh sách Order Lines. Chặn 2 lỗi: (1) không
    // có dòng hợp lệ nào, (2) có dòng ProductName+Quantity hợp lệ nhưng KHÔNG có ProductId — tức PMC
    // gõ tay tên sản phẩm thay vì chọn từ dropdown gợi ý Odoo. Dòng kiểu (2) sẽ có ProductCode = null
    // (xem ExtractProductCode) nên WH quét pallet SẼ KHÔNG BAO GIỜ khớp được dòng đó — chặn ngay từ
    // lúc lưu thay vì để WH bị kẹt không hiểu vì sao mà không có gì báo trước.
    private static List<SakuraShipmentLine> BuildValidatedLines(List<PmcShipmentLineRequest>? lines, int? shipmentId)
    {
        var rawLines = (lines ?? new List<PmcShipmentLineRequest>())
            .Where(l => !string.IsNullOrWhiteSpace(l.ProductName) && l.Quantity > 0)
            .ToList();

        if (rawLines.Count == 0)
            throw new SakuraValidationException("shipment.lineMissing", "Cần ít nhất 1 Order Line có Product và Quantity.");

        var unselected = rawLines.FirstOrDefault(l => l.ProductId == null || l.ProductId <= 0);
        if (unselected != null)
            throw new SakuraValidationException(
                "shipment.lineProductNotSelected",
                $"Sản phẩm '{unselected.ProductName}' chưa được chọn từ danh sách gợi ý Odoo — vui lòng chọn lại từ dropdown, không gõ tay tên sản phẩm.",
                new { productName = unselected.ProductName });

        return rawLines.Select((l, idx) => new SakuraShipmentLine
        {
            ShipmentId = shipmentId ?? 0,
            LineIndex = idx,
            ProductId = l.ProductId,
            ProductName = l.ProductName.Trim(),
            ProductCode = ExtractProductCode(l.ProductName),
            Description = string.IsNullOrWhiteSpace(l.Description) ? null : l.Description.Trim(),
            Quantity = l.Quantity,
            Unit = string.IsNullOrWhiteSpace(l.Unit) ? null : l.Unit.Trim()
        }).ToList();
    }

    private async Task<string> NextOrderNumberAsync()
    {
        const string prefix = "S";
        var existing = await _db.SakuraShipments
            .Where(x => x.OrderNumber.StartsWith(prefix))
            .Select(x => x.OrderNumber)
            .ToListAsync();

        int max = 0;
        foreach (string on in existing)
        {
            if (int.TryParse(on.Substring(prefix.Length), out int n) && n > max)
                max = n;
        }

        int next = max + 1;
        if (next > MaxOrderRunningNumber)
            throw new SakuraConflictException("shipment.numberCapacityExceeded", $"Không thể sinh Order Number: đã vượt quá {MaxOrderRunningNumber}.");

        return prefix + next.ToString("D5");
    }

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2601 || sqlEx.Number == 2627);

    // Tách default_code ra khỏi display_name Odoo dạng "[default_code] name" (xem
    // ViidooService.SearchProductsAsync) — dùng để WH đối chiếu Pallet <-> Order Line theo mã sản
    // phẩm sau này (PmcWhService.ScanPalletAsync). Trả về null nếu ProductName không đúng định
    // dạng "[code] ..." (VD PMC gõ tay tên sản phẩm tự do, không chọn từ autocomplete).
    internal static string? ExtractProductCode(string? productName)
    {
        if (string.IsNullOrWhiteSpace(productName)) return null;
        string s = productName.Trim();
        if (s.Length < 3 || s[0] != '[') return null;
        int close = s.IndexOf(']');
        if (close <= 1) return null;
        return s.Substring(1, close - 1).Trim();
    }

    // Danh sách Shipment cho tab Create Shipment (view kiểu Odoo list) — lọc theo search, status,
    // khoảng OrderDate, có phân trang. Search quét TẤT CẢ field có ý nghĩa để tra cứu: Order Number,
    // Customer, PO from ERP, Notes, và Product/Description trong Order Lines (VD tìm "shipment nào
    // chứa product X") — KHÔNG search Invoice/Delivery Address hay Payment Terms vì ít khi dùng để
    // tra cứu và dễ gây nhiễu kết quả.
    public async Task<PmcShipmentListResult> GetShipmentsAsync(string? search, string? status, DateTime? dateFrom, DateTime? dateTo, int page, int pageSize)
    {
        page = page < 1 ? 1 : page;
        pageSize = pageSize is < 1 or > 200 ? 20 : pageSize;

        var query = _db.SakuraShipments.AsNoTracking().Where(x => !x.IsDeleted).AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            string s = search.Trim();
            query = query.Where(x =>
                x.OrderNumber.Contains(s) ||
                x.CustomerName.Contains(s) ||
                (x.PoErp != null && x.PoErp.Contains(s)) ||
                (x.Notes != null && x.Notes.Contains(s)) ||
                x.Lines.Any(l => l.ProductName.Contains(s) || (l.Description != null && l.Description.Contains(s))));
        }
        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(x => x.Status == status);
        if (dateFrom.HasValue)
            query = query.Where(x => x.OrderDate >= dateFrom.Value.Date);
        if (dateTo.HasValue)
            query = query.Where(x => x.OrderDate < dateTo.Value.Date.AddDays(1));

        int total = await query.CountAsync();

        var rows = await query
            .OrderByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new PmcShipmentListRow
            {
                Id = x.Id,
                OrderNumber = x.OrderNumber,
                OrderDate = x.OrderDate,
                CustomerName = x.CustomerName,
                Status = x.Status
            })
            .ToListAsync();

        return new PmcShipmentListResult { Rows = rows, Total = total, Page = page, PageSize = pageSize };
    }

    // Chi tiết 1 Shipment (bấm vào 1 dòng trong list) — đầy đủ mọi field đã lưu lúc Confirm, kể cả
    // Order Date (field bị ẩn khỏi form nhập, nhưng vẫn hiển thị lại ở đây).
    public async Task<PmcShipmentDetail?> GetShipmentDetailAsync(int id)
    {
        var shipment = await _db.SakuraShipments.AsNoTracking()
            .Include(x => x.Lines)
            .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
        return shipment == null ? null : ToDetail(shipment);
    }

    // Nút "✕ Cancel" ở Detail view — chỉ đổi Status = "cancelled" (chưa có rule chuyển trạng thái
    // thật cho draft/confirmed/loading/shipped, xem ghi chú ở Pmc.cshtml). Chặn hủy nếu đã Cancelled
    // (tránh log trùng) hoặc đã Shipped (đã giao hàng thật thì không thể huỷ ngược lại nữa).
    public async Task<PmcShipmentDetail?> CancelShipmentAsync(int id, string? cancelledBy)
    {
        var shipment = await _db.SakuraShipments.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
        if (shipment == null) return null;

        if (shipment.Status == "cancelled")
            throw new SakuraConflictException("shipment.alreadyCancelled", $"Shipment '{shipment.OrderNumber}' đã bị hủy từ trước.", new { orderNumber = shipment.OrderNumber });
        if (shipment.Status == "shipped")
            throw new SakuraConflictException("shipment.cannotCancelShipped", $"Shipment '{shipment.OrderNumber}' đã Shipped, không thể hủy.", new { orderNumber = shipment.OrderNumber });

        shipment.Status = "cancelled";
        shipment.CancelledAt = SakuraService.ChinaNow();
        shipment.CancelledBy = cancelledBy;
        await _db.SaveChangesAsync();
        return ToDetail(shipment);
    }

    // Nút "🗑 Delete" (bulk, sau khi tích chọn ở List view) — SOFT-DELETE (đúng quy ước sẵn có của hệ
    // thống, xem CartonSnScanLog.IsDeleted), KHÔNG xoá thật — chỉ đánh dấu IsDeleted + ghi ai/khi nào
    // xoá, để còn tra cứu/khôi phục thủ công qua DB khi cần. CHỈ xoá được phiếu còn "draft"/"confirmed"
    // — mọi trạng thái khác (loading/shipped/cancelled) LUÔN đồng nghĩa WH đã từng quét pallet vào
    // phiếu này (SM_Sakura_Shipment_Line_Scan), xoá sẽ mất dấu vết đó nên bị chặn (xem PmcWhService.
    // ScanPalletAsync — chỉ status "confirmed" mới tự chuyển "loading" lúc quét). Trả về số đã xoá
    // + số bị chặn để FE báo rõ cho PMC.
    public async Task<PmcDeleteShipmentsResult> DeleteShipmentsAsync(List<int> ids, string? deletedBy)
    {
        if (ids == null || ids.Count == 0) return new PmcDeleteShipmentsResult();

        var statuses = await _db.SakuraShipments
            .Where(x => ids.Contains(x.Id) && !x.IsDeleted)
            .Select(x => new { x.Id, x.Status })
            .ToListAsync();

        var deletableIds = statuses.Where(x => x.Status == "draft" || x.Status == "confirmed").Select(x => x.Id).ToList();
        int blocked = statuses.Count - deletableIds.Count;

        DateTime now = SakuraService.ChinaNow();
        int deleted = deletableIds.Count == 0
            ? 0
            : await _db.SakuraShipments
                .Where(x => deletableIds.Contains(x.Id))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.IsDeleted, true)
                    .SetProperty(x => x.DeletedAt, now)
                    .SetProperty(x => x.DeletedBy, deletedBy));

        return new PmcDeleteShipmentsResult { Deleted = deleted, Blocked = blocked };
    }

    private static PmcShipmentDetail ToDetail(SakuraShipment s) => new PmcShipmentDetail
    {
        Id = s.Id,
        OrderNumber = s.OrderNumber,
        CustomerId = s.CustomerId,
        CustomerName = s.CustomerName,
        InvoiceAddress = s.InvoiceAddress,
        DeliveryAddress = s.DeliveryAddress,
        CustomerAddress = s.CustomerAddress,
        PoErp = s.PoErp,
        OrderDate = s.OrderDate,
        ExpirationDate = s.ExpirationDate,
        PaymentTerms = s.PaymentTerms,
        DeadlineErp = s.DeadlineErp,
        Notes = s.Notes,
        Status = s.Status,
        CreatedAt = s.CreatedAt,
        CreatedBy = s.CreatedBy,
        ShippedAt = s.ShippedAt,
        ShippedBy = s.ShippedBy,
        Lines = s.Lines.OrderBy(l => l.LineIndex).Select(l => new PmcShipmentLineRow
        {
            ProductId = l.ProductId,
            ProductName = l.ProductName,
            Description = l.Description,
            Quantity = l.Quantity,
            Unit = l.Unit
        }).ToList()
    };

    private static PmcPalletInfoRow ToRow(ViidooWorkOrderSummary wo) => new PmcPalletInfoRow
    {
        WorkOrder = wo.WorkOrder,
        ProductCode = wo.ProductCode,
        ProductName = wo.ProductName,
        Quantity = wo.Quantity,
        PoNumber = wo.PoNumber ?? "",
        InboundReference = wo.InboundReference ?? "",
        WarehouseReference = wo.WarehouseReference ?? "",
        DeliveryAddress = wo.DeliveryAddress ?? ""
    };

    private static PmcPalletInfoRow ToRow(ViidooSearchResult wo) => new PmcPalletInfoRow
    {
        WorkOrder = wo.WorkOrder,
        ProductCode = wo.ProductCode,
        ProductName = null,
        Quantity = wo.Quantity,
        PoNumber = wo.PoNumber ?? "",
        InboundReference = wo.InboundReference ?? "",
        WarehouseReference = wo.WarehouseReference ?? "",
        DeliveryAddress = wo.DeliveryAddress ?? ""
    };
}

public class PmcPalletInfoRow
{
    public string WorkOrder { get; set; } = "";
    public string ProductCode { get; set; } = "";
    public string? ProductName { get; set; }
    public decimal? Quantity { get; set; }
    public string PoNumber { get; set; } = "";
    public string InboundReference { get; set; } = "";
    public string WarehouseReference { get; set; } = "";
    public string DeliveryAddress { get; set; } = "";
}

// 1 dòng gợi ý Customer cho ô Customer ở tab Create Shipment — xem PmcService.SearchCustomersAsync.
public class PmcCustomerRow
{
    public int Id { get; set; }
    public string DisplayName { get; set; } = "";
    public string AddressText { get; set; } = "";
}

// 1 dòng gợi ý Product cho cột "Product/Description" ở Order Lines — xem PmcService.SearchProductsAsync.
public class PmcProductRow
{
    public int Id { get; set; }
    public string DisplayName { get; set; } = "";
    public string DefaultCode { get; set; } = "";
    public string UomName { get; set; } = "";
}

// ── Create Shipment: request/response DTO ──────────────────────────────────────────────────────

// Body của POST /api/sakura/pmc/shipments (bấm Confirm) — xem PmcService.CreateShipmentAsync.
// KHÔNG có OrderDate: field này luôn do server tự set = thời điểm lưu.
public class PmcCreateShipmentRequest
{
    public int? CustomerId { get; set; }
    public string CustomerName { get; set; } = "";
    public string? InvoiceAddress { get; set; }
    public string? DeliveryAddress { get; set; }
    // Địa chỉ THẬT của Customer (gợi ý "text phụ" dưới ô Customer lúc nhập — xem
    // $soCustomerAddrHint ở Pmc.cshtml), khác với InvoiceAddress/DeliveryAddress ở trên (lưu TÊN
    // Customer theo yêu cầu vận hành).
    public string? CustomerAddress { get; set; }
    public string? PoErp { get; set; }
    public DateTime? ExpirationDate { get; set; }
    public string? PaymentTerms { get; set; }
    public DateTime? DeadlineErp { get; set; }
    public string? Notes { get; set; }
    public List<PmcShipmentLineRequest> Lines { get; set; } = new();
}

// Body của POST /api/sakura/pmc/shipments/delete (bulk delete, sau khi tích chọn ở List view).
public class PmcDeleteShipmentsRequest
{
    public List<int> Ids { get; set; } = new();
}

// Kết quả bulk delete — xem PmcService.DeleteShipmentsAsync.
public class PmcDeleteShipmentsResult
{
    public int Deleted { get; set; }
    public int Blocked { get; set; }
}

public class PmcShipmentLineRequest
{
    public int? ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public string? Description { get; set; }
    public decimal Quantity { get; set; }
    public string? Unit { get; set; }
}

// 1 dòng trong view list kiểu Odoo ở tab Create Shipment — xem PmcService.GetShipmentsAsync.
public class PmcShipmentListRow
{
    public int Id { get; set; }
    public string OrderNumber { get; set; } = "";
    public DateTime OrderDate { get; set; }
    public string CustomerName { get; set; } = "";
    public string Status { get; set; } = "";
}

public class PmcShipmentListResult
{
    public List<PmcShipmentListRow> Rows { get; set; } = new();
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}

// Chi tiết đầy đủ 1 Shipment (bấm vào 1 dòng trong list) — xem PmcService.GetShipmentDetailAsync.
public class PmcShipmentDetail
{
    public int Id { get; set; }
    public string OrderNumber { get; set; } = "";
    public int? CustomerId { get; set; }
    public string CustomerName { get; set; } = "";
    public string? InvoiceAddress { get; set; }
    public string? DeliveryAddress { get; set; }
    public string? CustomerAddress { get; set; }
    public string? PoErp { get; set; }
    public DateTime OrderDate { get; set; }
    public DateTime? ExpirationDate { get; set; }
    public string? PaymentTerms { get; set; }
    public DateTime? DeadlineErp { get; set; }
    public string? Notes { get; set; }
    public string Status { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    // Audit "✓ Mark Complete" thật (PmcWhService.MarkShippedAsync) — chỉ có giá trị khi Status = "shipped".
    public DateTime? ShippedAt { get; set; }
    public string? ShippedBy { get; set; }
    public List<PmcShipmentLineRow> Lines { get; set; } = new();
}

public class PmcShipmentLineRow
{
    public int? ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public string? Description { get; set; }
    public decimal Quantity { get; set; }
    public string? Unit { get; set; }
}
