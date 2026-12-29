using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PrintApp.Data;
using PrintApp.Models;

namespace PrintApp.Services;

// Tab "Nhập kho" / "Xuất kho" ở /sakura/whlabel — HOÀN TOÀN độc lập với PMC/SM_Sakura_Shipment*
// (PMC Create Shipment giữ nguyên, không dùng chung gì). Theo dõi vòng đời 1 Pallet: chưa nhập kho
// -> in_stock (đã nhập, còn trong kho) -> shipped (đã xuất kho lên xe).
//
// Cơ chế: QUÉT TRƯỚC (validate ngay từng lần qua ValidateXxxPalletAsync, KHÔNG ghi DB) -> bấm
// Confirm mới THẬT SỰ lưu 1 lần (ConfirmXxxAsync) trong 1 transaction, validate lại toàn bộ lần nữa
// (đề phòng có thay đổi ở nơi khác giữa lúc quét và lúc Confirm). CreatedAt/ScannedAt LUÔN do SERVER
// tự set = SakuraService.ChinaNow() (hệ thống triển khai cho Trung Quốc/HK) đúng thời điểm Confirm,
// không nhận từ client.
public class PmcWarehouseService
{
    private readonly AppDbContext _db;
    private readonly SerialConfigService _serialConfig;
    private readonly SigmaProductDataService _sigmaProductData;
    private readonly OtdRawDataAppendService _otdRawDataAppend;
    private readonly IConfiguration _config;
    private readonly ViidooService _viidoo;

    private const int MaxCodeRunningNumber = 99999;

    public PmcWarehouseService(AppDbContext db, SerialConfigService serialConfig, SigmaProductDataService sigmaProductData, OtdRawDataAppendService otdRawDataAppend, IConfiguration config, ViidooService viidoo)
    {
        _db = db;
        _serialConfig = serialConfig;
        _config = config;
        _sigmaProductData = sigmaProductData;
        _otdRawDataAppend = otdRawDataAppend;
        _viidoo = viidoo;
    }

    // ── Nhập kho ─────────────────────────────────────────────────────────────────────────────

    // Validate 1 Pallet trước khi thêm vào danh sách đang quét trên giao diện — KHÔNG ghi DB. 5 điều
    // kiện: (1) không rỗng, (2) chưa có trong danh sách đang quét cùng phiên, (3) Pallet có thật (đã
    // in tem), (4) chưa từng Nhập kho ở bất kỳ đâu, (5) màu Pallet khớp đúng Product đã chọn.
    public async Task<PmcWarehousePalletInfo> ValidateInboundPalletAsync(int? productId, string? productName, string palletNumber, List<string>? sessionPallets)
    {
        string? productCode = PmcService.ExtractProductCode(productName);
        if (string.IsNullOrWhiteSpace(productCode))
            throw new SakuraValidationException("warehouse.productNotSelected", "Sản phẩm chưa được chọn từ danh sách gợi ý Odoo — vui lòng chọn lại từ dropdown.");

        var (workOrder, color, qty, cartons) = await CheckInboundPalletAsync(palletNumber, productCode, sessionPallets ?? new List<string>());
        return new PmcWarehousePalletInfo { PalletNumber = palletNumber.Trim(), WorkOrder = workOrder, Color = color, Quantity = qty, Cartons = cartons };
    }

    // ── Thêm Pallet vào 1 phiếu Nhập kho ĐÃ LƯU (bấm "✏️ Add Pallet" ở Detail) — CHỈ cho phép khi
    // phiếu CHƯA Xuất kho hết (Status cấp phiếu != "shipped"); phiếu đã "shipped" toàn bộ coi như đã
    // đóng, phải tạo phiếu Nhập kho mới thay vì mở lại phiếu cũ. Cùng cơ chế quét-trước (validate,
    // KHÔNG ghi DB) / lưu-sau (Save) như New, chỉ khác là lưu vào ĐÚNG phiếu đang xem thay vì tạo mới.
    public async Task<PmcWarehousePalletInfo> ValidateAddInboundPalletAsync(int inboundId, string palletNumber, List<string>? sessionPallets)
    {
        var inbound = await _db.SakuraWarehouseInbounds.AsNoTracking().Include(x => x.Pallets).FirstOrDefaultAsync(x => x.Id == inboundId);
        if (inbound == null)
            throw new SakuraValidationException("warehouse.inboundNotFound", $"Không tìm thấy phiếu Nhập kho #{inboundId}.");

        string status = ComputeInboundStatus(inbound.Pallets.Count, inbound.Pallets.Count(p => p.Status == "in_stock"));
        if (status == "shipped")
            throw new SakuraConflictException("warehouse.inboundClosedCannotAddPallet", $"Phiếu '{inbound.InboundCode}' đã Xuất kho toàn bộ — không thể thêm Pallet mới, hãy tạo phiếu Nhập kho khác.", new { inboundCode = inbound.InboundCode });

        if (string.IsNullOrWhiteSpace(inbound.ProductCode))
            throw new SakuraValidationException("warehouse.productNotSelected", "Phiếu Nhập kho này thiếu mã sản phẩm, không thể đối chiếu.");

        var (workOrder, color, qty, cartons) = await CheckInboundPalletAsync(palletNumber, inbound.ProductCode, sessionPallets ?? new List<string>());
        return new PmcWarehousePalletInfo { PalletNumber = palletNumber.Trim(), WorkOrder = workOrder, Color = color, Quantity = qty, Cartons = cartons };
    }

    // Lưu THẬT các Pallet vừa quét thêm vào phiếu Nhập kho đã tồn tại — validate lại TOÀN BỘ lần nữa
    // trong 1 transaction (đề phòng phiếu đổi trạng thái giữa lúc quét và lúc Save, VD Pallet khác
    // vừa bị Xuất kho hết làm phiếu chuyển "shipped").
    public async Task<PmcWarehouseInboundDetail> AddPalletsToInboundAsync(int inboundId, List<string>? palletNumbers, string? scannedBy)
    {
        var pallets = NormalizePalletList(palletNumbers);
        if (pallets.Count == 0)
            throw new SakuraValidationException("warehouse.noPalletsScanned", "Chưa quét Pallet nào.");

        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            var inbound = await _db.SakuraWarehouseInbounds.Include(x => x.Pallets).FirstOrDefaultAsync(x => x.Id == inboundId);
            if (inbound == null)
                throw new SakuraValidationException("warehouse.inboundNotFound", $"Không tìm thấy phiếu Nhập kho #{inboundId}.");

            string status = ComputeInboundStatus(inbound.Pallets.Count, inbound.Pallets.Count(p => p.Status == "in_stock"));
            if (status == "shipped")
                throw new SakuraConflictException("warehouse.inboundClosedCannotAddPallet", $"Phiếu '{inbound.InboundCode}' đã Xuất kho toàn bộ — không thể thêm Pallet mới.", new { inboundCode = inbound.InboundCode });

            if (string.IsNullOrWhiteSpace(inbound.ProductCode))
                throw new SakuraValidationException("warehouse.productNotSelected", "Phiếu Nhập kho này thiếu mã sản phẩm, không thể đối chiếu.");

            DateTime now = SakuraService.ChinaNow();
            var scannedSoFar = new List<string>();
            foreach (string pallet in pallets)
            {
                var (workOrder, color, qty, _) = await CheckInboundPalletAsync(pallet, inbound.ProductCode, scannedSoFar);
                inbound.Pallets.Add(new SakuraWarehouseInboundPallet
                {
                    PalletNumber = pallet,
                    WorkOrder = workOrder,
                    Color = color,
                    Quantity = qty,
                    ScannedAt = now,
                    ScannedBy = scannedBy,
                    Status = "in_stock"
                });
                scannedSoFar.Add(pallet);
            }

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            var cartonsByPallet = await LoadCartonsByPalletAsync(inbound.Pallets.Select(p => p.PalletNumber));
            return ToInboundDetail(inbound, cartonsByPallet);
        }
        catch (DbUpdateException ex) when (IsPalletNumberUniqueViolation(ex))
        {
            await tx.RollbackAsync();
            throw new SakuraConflictException("warehouse.palletInboundRaceBlocked", "Một trong các Pallet vừa quét đã được người khác Nhập kho đúng lúc này — vui lòng tải lại và thử lại.");
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // Lưu THẬT 1 phiếu Nhập kho — validate lại TOÀN BỘ danh sách trong 1 transaction rồi mới ghi,
    // sinh InboundCode "IN00001" tự tăng (cùng pattern concurrency-safe với
    // PmcService.NextOrderNumberAsync — 2 request cùng lúc va chạm unique thì tự retry).
    public async Task<PmcWarehouseInboundDetail> ConfirmInboundAsync(int? productId, string? productName, List<string>? palletNumbers, string? createdBy)
    {
        string? productCode = PmcService.ExtractProductCode(productName);
        if (string.IsNullOrWhiteSpace(productCode))
            throw new SakuraValidationException("warehouse.productNotSelected", "Sản phẩm chưa được chọn từ danh sách gợi ý Odoo — vui lòng chọn lại từ dropdown.");

        var pallets = NormalizePalletList(palletNumbers);
        if (pallets.Count == 0)
            throw new SakuraValidationException("warehouse.noPalletsScanned", "Chưa quét Pallet nào.");

        const int maxRetries = 5;
        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                DateTime now = SakuraService.ChinaNow();
                string inboundCode = await NextCodeAsync(_db.SakuraWarehouseInbounds.Select(x => x.InboundCode), "IN");

                var inbound = new SakuraWarehouseInbound
                {
                    InboundCode = inboundCode,
                    ProductId = productId,
                    ProductName = productName!.Trim(),
                    ProductCode = productCode,
                    CreatedAt = now,
                    CreatedBy = createdBy
                };

                var scannedSoFar = new List<string>();
                var cartonsByPallet = new Dictionary<string, List<PmcWarehouseCartonInfo>>(StringComparer.OrdinalIgnoreCase);
                foreach (string pallet in pallets)
                {
                    var (workOrder, color, qty, cartons) = await CheckInboundPalletAsync(pallet, productCode, scannedSoFar);
                    inbound.Pallets.Add(new SakuraWarehouseInboundPallet
                    {
                        PalletNumber = pallet,
                        WorkOrder = workOrder,
                        Color = color,
                        Quantity = qty,
                        ScannedAt = now,
                        ScannedBy = createdBy,
                        Status = "in_stock"
                    });
                    cartonsByPallet[pallet] = cartons;
                    scannedSoFar.Add(pallet);
                }

                _db.SakuraWarehouseInbounds.Add(inbound);
                await _db.SaveChangesAsync();
                await tx.CommitAsync();

                return ToInboundDetail(inbound, cartonsByPallet);
            }
            catch (DbUpdateException ex) when (IsUniqueViolation(ex))
            {
                await tx.RollbackAsync();
                // Trùng PalletNumber (2 người quét đúng cùng 1 Pallet vật lý cùng lúc) KHÔNG retry
                // được — retry lại vẫn trùng y hệt. Chỉ trùng InboundCode tự sinh mới đáng retry.
                if (IsPalletNumberUniqueViolation(ex))
                    throw new SakuraConflictException("warehouse.palletInboundRaceBlocked", "Một trong các Pallet vừa quét đã được người khác Nhập kho đúng lúc này — vui lòng tải lại danh sách đang quét và thử lại.");
                _db.ChangeTracker.Clear();
                continue;
            }
            catch
            {
                await tx.RollbackAsync();
                throw;
            }
        }

        throw new SakuraConflictException("warehouse.codeCapacityExceeded", "Không thể sinh mã Nhập kho do tranh chấp đồng thời quá nhiều lần, vui lòng thử lại.");
    }

    // Gỡ 1 Pallet khỏi phiếu Nhập kho ĐÃ LƯU — chặn nếu pallet đó đã bị Xuất kho rồi (Status =
    // "shipped"), vì gỡ lúc đó sẽ để lại 1 dòng Xuất kho trỏ tới hư không, vô lý về nghiệp vụ (đã
    // lên xe rồi thì không thể coi như chưa từng nhập kho). Phiếu hết sạch pallet thì tự xoá luôn
    // (phiếu Nhập kho rỗng không có ý nghĩa gì để giữ lại).
    public async Task<PmcWarehouseInboundDetail?> UndoInboundPalletAsync(int inboundPalletId, string? undoneBy)
    {
        var pallet = await _db.SakuraWarehouseInboundPallets.FirstOrDefaultAsync(x => x.Id == inboundPalletId);
        if (pallet == null) return null;

        if (pallet.Status == "shipped")
            throw new SakuraConflictException("warehouse.cannotUndoAlreadyOutbound", $"Pallet '{pallet.PalletNumber}' đã được Xuất kho — không thể gỡ khỏi phiếu Nhập kho.", new { pallet = pallet.PalletNumber });

        int inboundId = pallet.InboundId;
        string? inboundCode = await _db.SakuraWarehouseInbounds.AsNoTracking().Where(x => x.Id == inboundId).Select(x => x.InboundCode).FirstOrDefaultAsync();
        LogAudit("UndoInboundPallet", inboundCode, pallet.PalletNumber, undoneBy);

        _db.SakuraWarehouseInboundPallets.Remove(pallet);
        await _db.SaveChangesAsync();

        bool anyLeft = await _db.SakuraWarehouseInboundPallets.AnyAsync(x => x.InboundId == inboundId);
        if (!anyLeft)
        {
            var inbound = await _db.SakuraWarehouseInbounds.FindAsync(inboundId);
            if (inbound != null)
            {
                _db.SakuraWarehouseInbounds.Remove(inbound);
                await _db.SaveChangesAsync();
            }
            return null;
        }

        return await GetInboundDetailAsync(inboundId);
    }

    // Xoá bulk phiếu Nhập kho — BỎ QUA (không xoá) riêng phiếu nào có ít nhất 1 Pallet đã bị Xuất kho
    // (Status = "shipped"), vì xoá sẽ để lại dòng Xuất kho trỏ FK (InboundPalletId) vào hư không; các
    // phiếu còn lại vẫn xoá bình thường. Trả về (Deleted, Blocked) — cùng pattern với
    // PmcService.DeleteShipmentsAsync để FE hiện thông báo nhất quán.
    public async Task<PmcWarehouseBulkDeleteResult> BulkDeleteInboundAsync(List<int>? ids, string? deletedBy)
    {
        if (ids == null || ids.Count == 0) return new PmcWarehouseBulkDeleteResult();

        // Bọc Serializable — chặn race hiếm: giữa lúc check "chưa Pallet nào Shipped" và lúc xoá thật,
        // nếu có người khác Confirm Outbound đúng 1 Pallet trong phiếu đang xoá, thao tác đó sẽ bị
        // chặn/chờ (lock) thay vì để lọt qua rồi vỡ ràng buộc khoá ngoại (FK Outbound_Pallet ->
        // Inbound_Pallet không có ON DELETE CASCADE, xem SM_Sakura_Warehouse_CreateTable.sql).
        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            var inbounds = await _db.SakuraWarehouseInbounds.Include(x => x.Pallets).Where(x => ids.Contains(x.Id)).ToListAsync();
            var deletable = inbounds.Where(x => !x.Pallets.Any(p => p.Status == "shipped")).ToList();
            int blocked = inbounds.Count - deletable.Count;

            if (deletable.Count > 0)
            {
                foreach (var x in deletable)
                    LogAudit("DeleteInbound", x.InboundCode, null, deletedBy);

                _db.SakuraWarehouseInbounds.RemoveRange(deletable); // cascade xoá luôn Pallets con (FK ON DELETE CASCADE)
                await _db.SaveChangesAsync();
            }

            await tx.CommitAsync();
            return new PmcWarehouseBulkDeleteResult { Deleted = deletable.Count, Blocked = blocked };
        }
        catch (DbUpdateException)
        {
            // Trường hợp hiếm: dính đúng lúc 1 Pallet trong phiếu đang xoá vừa bị Xuất kho (vỡ FK) —
            // báo lỗi thân thiện thay vì để lộ SQL exception thô ra ngoài.
            await tx.RollbackAsync();
            throw new SakuraConflictException("warehouse.bulkDeleteInboundRaceBlocked", "Một số phiếu vừa có Pallet bị Xuất kho đúng lúc đang xoá — vui lòng tải lại danh sách và thử lại.");
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // Xoá bulk phiếu Xuất kho — LUÔN cho xoá (không có điều kiện chặn, khác Nhập kho): mỗi Pallet
    // trong phiếu bị xoá quay lại Status "in_stock", giống hệt Undo từng Pallet nhưng làm hàng loạt.
    public async Task<PmcWarehouseBulkDeleteResult> BulkDeleteOutboundAsync(List<int>? ids, string? deletedBy)
    {
        if (ids == null || ids.Count == 0) return new PmcWarehouseBulkDeleteResult();

        var outbounds = await _db.SakuraWarehouseOutbounds.Include(x => x.Pallets).Where(x => ids.Contains(x.Id)).ToListAsync();
        if (outbounds.Count == 0) return new PmcWarehouseBulkDeleteResult();

        var inboundPalletIds = outbounds.SelectMany(x => x.Pallets.Select(p => p.InboundPalletId)).Distinct().ToList();
        if (inboundPalletIds.Count > 0)
        {
            var inboundPallets = await _db.SakuraWarehouseInboundPallets.Where(p => inboundPalletIds.Contains(p.Id)).ToListAsync();
            foreach (var p in inboundPallets) p.Status = "in_stock";
        }

        foreach (var x in outbounds)
            LogAudit("DeleteOutbound", x.OutboundCode, null, deletedBy);

        _db.SakuraWarehouseOutbounds.RemoveRange(outbounds); // cascade xoá luôn Pallets con
        await _db.SaveChangesAsync();

        return new PmcWarehouseBulkDeleteResult { Deleted = outbounds.Count, Blocked = 0 };
    }

    public async Task<PmcWarehouseInboundListResult> GetInboundListAsync(string? search, string? status, DateTime? dateFrom, DateTime? dateTo, int page, int pageSize)
    {
        page = page < 1 ? 1 : page;
        pageSize = pageSize is < 1 or > 200 ? 20 : pageSize;

        var query = _db.SakuraWarehouseInbounds.AsNoTracking().Include(x => x.Pallets).AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            string s = search.Trim();
            query = query.Where(x => x.InboundCode.Contains(s) || x.ProductName.Contains(s) || x.Pallets.Any(p => p.PalletNumber.Contains(s)));
        }
        // Status cấp phiếu là suy ra sống (xem ComputeInboundStatus), nên lọc trực tiếp bằng Any/All
        // trên Pallets con thay vì so sánh 1 cột có sẵn — EF Core dịch được sang EXISTS subquery.
        if (status == "in_stock")
            query = query.Where(x => !x.Pallets.Any(p => p.Status == "shipped"));
        else if (status == "shipped")
            query = query.Where(x => x.Pallets.Any() && x.Pallets.All(p => p.Status == "shipped"));
        else if (status == "partial")
            query = query.Where(x => x.Pallets.Any(p => p.Status == "shipped") && x.Pallets.Any(p => p.Status == "in_stock"));
        if (dateFrom.HasValue)
            query = query.Where(x => x.CreatedAt >= dateFrom.Value.Date);
        if (dateTo.HasValue)
            query = query.Where(x => x.CreatedAt < dateTo.Value.Date.AddDays(1));

        int total = await query.CountAsync();
        var rows = await query
            .OrderByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return new PmcWarehouseInboundListResult
        {
            Rows = rows.Select(x =>
            {
                int palletCount = x.Pallets.Count;
                int inStockCount = x.Pallets.Count(p => p.Status == "in_stock");
                return new PmcWarehouseInboundListRow
                {
                    Id = x.Id,
                    InboundCode = x.InboundCode,
                    ProductName = x.ProductName,
                    PalletCount = palletCount,
                    InStockCount = inStockCount,
                    TotalQuantity = x.Pallets.Sum(p => p.Quantity),
                    Status = ComputeInboundStatus(palletCount, inStockCount),
                    CreatedAt = x.CreatedAt,
                    CreatedBy = x.CreatedBy
                };
            }).ToList(),
            Total = total,
            Page = page,
            PageSize = pageSize
        };
    }

    // Tồn kho hiện tại GỘP theo Product (chỉ tính Pallet còn "in_stock", gộp từ MỌI phiếu Nhập kho —
    // kể cả khác phiếu nhưng cùng Product) — trả lời "hiện đang còn bao nhiêu X trong kho" mà không
    // phải tự cộng tay từng phiếu. Hiển thị ở đầu List Nhập kho.
    public async Task<List<PmcWarehouseStockSummaryRow>> GetStockSummaryAsync()
    {
        return await _db.SakuraWarehouseInboundPallets.AsNoTracking()
            .Where(p => p.Status == "in_stock")
            .Join(_db.SakuraWarehouseInbounds.AsNoTracking(), p => p.InboundId, i => i.Id, (p, i) => new { i.ProductName, i.ProductCode, p.Quantity })
            .GroupBy(x => new { x.ProductName, x.ProductCode })
            .Select(g => new PmcWarehouseStockSummaryRow
            {
                ProductName = g.Key.ProductName,
                ProductCode = g.Key.ProductCode,
                PalletCount = g.Count(),
                TotalQuantity = g.Sum(x => x.Quantity)
            })
            .OrderByDescending(x => x.TotalQuantity)
            .ToListAsync();
    }

    // ── Dashboard tổng quan Nhập/Xuất kho — filter theo khoảng ngày + Product (tuỳ chọn). Nhập/Xuất
    // trong khoảng ngày tính theo ScannedAt CỦA TỪNG PALLET (không phải CreatedAt của cả phiếu — vì
    // "✏️ Add Pallet" cho thêm Pallet vào phiếu cũ ở ngày khác, phiếu 1 CreatedAt nhưng nhiều Pallet
    // nhiều ngày quét khác nhau). Tồn kho hiện tại LUÔN là snapshot "bây giờ", KHÔNG áp date filter
    // (không có ý nghĩa "tồn kho tính đến 1 ngày trong quá khứ" khi hệ thống không lưu lịch sử số dư).
    public async Task<PmcWarehouseDashboardSummary> GetDashboardAsync(DateTime? dateFrom, DateTime? dateTo, string? productName)
    {
        var inboundQuery = _db.SakuraWarehouseInboundPallets.AsNoTracking()
            .Join(_db.SakuraWarehouseInbounds.AsNoTracking(), p => p.InboundId, i => i.Id,
                (p, i) => new { InboundId = i.Id, p.ScannedAt, p.Quantity, i.ProductName })
            .AsQueryable();
        if (dateFrom.HasValue) inboundQuery = inboundQuery.Where(x => x.ScannedAt >= dateFrom.Value.Date);
        if (dateTo.HasValue) inboundQuery = inboundQuery.Where(x => x.ScannedAt < dateTo.Value.Date.AddDays(1));
        if (!string.IsNullOrWhiteSpace(productName)) inboundQuery = inboundQuery.Where(x => x.ProductName == productName);
        var inboundRows = await inboundQuery.ToListAsync();

        var outboundQuery = _db.SakuraWarehouseOutboundPallets.AsNoTracking()
            .Join(_db.SakuraWarehouseInboundPallets.AsNoTracking(), op => op.InboundPalletId, ip => ip.Id,
                (op, ip) => new { op.OutboundId, op.ScannedAt, op.Quantity, ip.InboundId })
            .Join(_db.SakuraWarehouseInbounds.AsNoTracking(), x => x.InboundId, i => i.Id,
                (x, i) => new { x.OutboundId, x.ScannedAt, x.Quantity, i.ProductName })
            .AsQueryable();
        if (dateFrom.HasValue) outboundQuery = outboundQuery.Where(x => x.ScannedAt >= dateFrom.Value.Date);
        if (dateTo.HasValue) outboundQuery = outboundQuery.Where(x => x.ScannedAt < dateTo.Value.Date.AddDays(1));
        if (!string.IsNullOrWhiteSpace(productName)) outboundQuery = outboundQuery.Where(x => x.ProductName == productName);
        var outboundRows = await outboundQuery.ToListAsync();

        var stockQuery = _db.SakuraWarehouseInboundPallets.AsNoTracking()
            .Where(p => p.Status == "in_stock")
            .Join(_db.SakuraWarehouseInbounds.AsNoTracking(), p => p.InboundId, i => i.Id, (p, i) => new { p.Quantity, i.ProductName })
            .AsQueryable();
        if (!string.IsNullOrWhiteSpace(productName)) stockQuery = stockQuery.Where(x => x.ProductName == productName);
        var stockRows = await stockQuery.ToListAsync();

        var allProductNames = inboundRows.Select(x => x.ProductName)
            .Concat(outboundRows.Select(x => x.ProductName))
            .Concat(stockRows.Select(x => x.ProductName))
            .Distinct()
            .ToList();

        var byProduct = allProductNames.Select(pn =>
        {
            var ib = inboundRows.Where(x => x.ProductName == pn).ToList();
            var ob = outboundRows.Where(x => x.ProductName == pn).ToList();
            var st = stockRows.Where(x => x.ProductName == pn).ToList();
            return new PmcWarehouseDashboardProductRow
            {
                ProductName = pn,
                InboundPalletCount = ib.Count,
                InboundQuantity = ib.Sum(x => x.Quantity),
                OutboundPalletCount = ob.Count,
                OutboundQuantity = ob.Sum(x => x.Quantity),
                CurrentStockPalletCount = st.Count,
                CurrentStockQuantity = st.Sum(x => x.Quantity)
            };
        }).OrderByDescending(x => x.InboundQuantity).ToList();

        var trendMap = new Dictionary<DateTime, (decimal In, decimal Out)>();
        foreach (var r in inboundRows)
        {
            var d = r.ScannedAt.Date;
            trendMap.TryGetValue(d, out var v);
            trendMap[d] = (v.In + r.Quantity, v.Out);
        }
        foreach (var r in outboundRows)
        {
            var d = r.ScannedAt.Date;
            trendMap.TryGetValue(d, out var v);
            trendMap[d] = (v.In, v.Out + r.Quantity);
        }
        var trend = trendMap.OrderBy(x => x.Key)
            .Select(x => new PmcWarehouseDashboardTrendPoint { Date = x.Key, InboundQuantity = x.Value.In, OutboundQuantity = x.Value.Out })
            .ToList();

        // Danh sách TOÀN BỘ Product từng Nhập kho (không áp filter) — để đổ vào dropdown Product Filter.
        var allProducts = await _db.SakuraWarehouseInbounds.AsNoTracking()
            .Select(x => x.ProductName).Distinct().OrderBy(x => x).ToListAsync();

        return new PmcWarehouseDashboardSummary
        {
            InboundRecordCount = inboundRows.Select(x => x.InboundId).Distinct().Count(),
            InboundPalletCount = inboundRows.Count,
            InboundQuantity = inboundRows.Sum(x => x.Quantity),
            OutboundRecordCount = outboundRows.Select(x => x.OutboundId).Distinct().Count(),
            OutboundPalletCount = outboundRows.Count,
            OutboundQuantity = outboundRows.Sum(x => x.Quantity),
            CurrentStockPalletCount = stockRows.Count,
            CurrentStockQuantity = stockRows.Sum(x => x.Quantity),
            ByProduct = byProduct,
            Trend = trend,
            AllProducts = allProducts
        };
    }

    public async Task<PmcWarehouseInboundDetail?> GetInboundDetailAsync(int id)
    {
        var inbound = await _db.SakuraWarehouseInbounds.AsNoTracking().Include(x => x.Pallets).FirstOrDefaultAsync(x => x.Id == id);
        if (inbound == null) return null;
        var cartonsByPallet = await LoadCartonsByPalletAsync(inbound.Pallets.Select(p => p.PalletNumber));
        return ToInboundDetail(inbound, cartonsByPallet);
    }

    // 5 điều kiện Nhập kho — dùng CHUNG cho cả ValidateInboundPalletAsync (kiểm tra sống lúc quét)
    // và ConfirmInboundAsync (validate lại lần nữa lúc lưu thật).
    private async Task<(string? WorkOrder, string? Color, decimal Quantity, List<PmcWarehouseCartonInfo> Cartons)> CheckInboundPalletAsync(string? palletNumber, string productCode, List<string> sessionPallets)
    {
        if (string.IsNullOrWhiteSpace(palletNumber))
            throw new SakuraValidationException("warehouse.palletNumberMissing", "Thiếu Pallet Number.");
        string pallet = palletNumber.Trim();

        if (sessionPallets.Contains(pallet, StringComparer.OrdinalIgnoreCase))
            throw new SakuraValidationException("warehouse.palletDuplicateInSession", $"Pallet '{pallet}' đã có trong danh sách đang quét.", new { pallet });

        bool alreadyInbound = await _db.SakuraWarehouseInboundPallets.AnyAsync(x => x.PalletNumber == pallet);
        if (alreadyInbound)
            throw new SakuraConflictException("warehouse.palletAlreadyInbound", $"Pallet '{pallet}' đã được Nhập kho từ trước.", new { pallet });

        var cartons = await _db.CartonSnScanLogs.AsNoTracking().Where(c => c.PalletNumber == pallet && !c.IsDeleted).ToListAsync();
        if (cartons.Count == 0)
            throw new SakuraValidationException("warehouse.palletNotFound", $"Không tìm thấy Pallet Number '{pallet}' đã in.", new { pallet });

        string? workOrder = cartons.Select(c => c.WorkOrder).FirstOrDefault(w => !string.IsNullOrWhiteSpace(w));
        string? color = cartons.Select(c => c.Color).FirstOrDefault(c => !string.IsNullOrWhiteSpace(c));
        decimal qty = cartons.Sum(c => (decimal)c.CountSerial);

        // Lấy product code từ Viidoo theo WO — đây mới là Odoo ProductCode (VD "C54-00566-01")
        // khớp đúng với mã người dùng chọn từ product picker. KHÔNG dùng ResolveProductCodeByColorAsync
        // (trả SkuPvId nội bộ như "RM15A-1000NW", sai hệ thống code).
        string? palletProductCode = null;
        if (!string.IsNullOrWhiteSpace(workOrder))
        {
            var odoo = await _viidoo.SearchAsync(workOrder);
            palletProductCode = odoo?.ProductCode;
        }
        if (string.IsNullOrWhiteSpace(palletProductCode))
            throw new SakuraValidationException("warehouse.palletProductUnknown", $"Không xác định được mã sản phẩm của Pallet '{pallet}' (WO '{workOrder}') từ Viidoo.", new { pallet, workOrder });

        if (!string.Equals(palletProductCode, productCode, StringComparison.OrdinalIgnoreCase))
            throw new SakuraConflictException("warehouse.palletProductMismatch", $"Pallet '{pallet}' is product '{palletProductCode}', which does not match the product '{productCode}' you selected.", new { pallet, palletProductCode, expectedProductCode = productCode });

        return (workOrder, color, qty, ToCartonInfoList(cartons));
    }

    // ── Xuất kho ─────────────────────────────────────────────────────────────────────────────

    // Validate 1 Pallet trước khi thêm vào danh sách đang quét — KHÔNG ghi DB. 4 điều kiện: (1)
    // không rỗng + chưa trùng trong phiên, (2) đã từng Nhập kho, (3) chưa từng Xuất kho, (4) dữ liệu
    // hiện tại (tra lại Carton/Pallet) khớp đúng snapshot đã lưu lúc Nhập kho.
    public async Task<PmcWarehousePalletInfo> ValidateOutboundPalletAsync(string palletNumber, List<string>? sessionPallets)
    {
        var (inboundPallet, cartons, productName, productCode) = await CheckOutboundPalletAsync(palletNumber, sessionPallets ?? new List<string>());
        return new PmcWarehousePalletInfo { PalletNumber = palletNumber.Trim(), WorkOrder = inboundPallet.WorkOrder, Color = inboundPallet.Color, Quantity = inboundPallet.Quantity, Cartons = cartons, ProductName = productName, ProductCode = productCode };
    }

    // Lưu THẬT 1 phiếu Xuất kho — validate lại TOÀN BỘ lần nữa trong 1 transaction, sinh
    // OutboundCode "OUT00001" tự tăng, đổi Status từng Pallet Nhập kho tương ứng sang "shipped".
    public async Task<PmcWarehouseOutboundDetail> ConfirmOutboundAsync(List<string>? palletNumbers, string? createdBy)
    {
        var pallets = NormalizePalletList(palletNumbers);
        if (pallets.Count == 0)
            throw new SakuraValidationException("warehouse.noPalletsScanned", "Chưa quét Pallet nào.");

        const int maxRetries = 5;
        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                DateTime now = SakuraService.ChinaNow();
                string outboundCode = await NextCodeAsync(_db.SakuraWarehouseOutbounds.Select(x => x.OutboundCode), "OUT");

                var outbound = new SakuraWarehouseOutbound
                {
                    OutboundCode = outboundCode,
                    CreatedAt = now,
                    CreatedBy = createdBy
                };

                var scannedSoFar = new List<string>();
                var cartonsByPallet = new Dictionary<string, List<PmcWarehouseCartonInfo>>(StringComparer.OrdinalIgnoreCase);
                var productByPallet = new Dictionary<string, (string? ProductName, string? ProductCode)>(StringComparer.OrdinalIgnoreCase);
                foreach (string pallet in pallets)
                {
                    var (inboundPallet, cartons, productName, productCode) = await CheckOutboundPalletAsync(pallet, scannedSoFar);
                    outbound.Pallets.Add(new SakuraWarehouseOutboundPallet
                    {
                        InboundPalletId = inboundPallet.Id,
                        PalletNumber = pallet,
                        WorkOrder = inboundPallet.WorkOrder,
                        Color = inboundPallet.Color,
                        Quantity = inboundPallet.Quantity,
                        ScannedAt = now,
                        ScannedBy = createdBy
                    });
                    inboundPallet.Status = "shipped";
                    cartonsByPallet[pallet] = cartons;
                    productByPallet[pallet] = (productName, productCode);
                    scannedSoFar.Add(pallet);
                }

                _db.SakuraWarehouseOutbounds.Add(outbound);
                await _db.SaveChangesAsync();
                await tx.CommitAsync();

                // Append vào OTD_RawData NGAY lúc Confirm Xuất kho thật — đây là lúc SHIPPING_DATE
                // mới thực sự có giá trị (xem SigmaProductDataService/OtdRawDataAppendService).
                // Gác bởi config Sakura:ExtApi:EnableOtdRawDataAppend (mặc định false) — bảng này
                // đang CHUNG với dữ liệu đồng bộ thật từ hệ thống cũ của khách hàng, tắt sẵn để dữ
                // liệu test lúc phát triển/QA không lỡ tay lẫn vào, chỉ bật khi thật sự sẵn sàng.
                // Best-effort: lỗi ở bước này KHÔNG được làm hỏng cả việc Xuất kho đã lưu thành công
                // (phiếu Xuất kho là dữ liệu vận hành thật, quan trọng hơn việc đồng bộ báo cáo cho
                // khách hàng) — chỉ log, không ném lại cho client.
                if (_config.GetValue("Sakura:ExtApi:EnableOtdRawDataAppend", false))
                {
                    try
                    {
                        var items = await _sigmaProductData.BuildItemsForPalletsAsync(pallets, now);
                        await _otdRawDataAppend.AppendAsync(items);
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine($"[OTD_RawData] Append thất bại sau Confirm Xuất kho '{outboundCode}': {ex}");
                    }
                }

                return ToOutboundDetail(outbound, cartonsByPallet, productByPallet);
            }
            catch (DbUpdateException ex) when (IsUniqueViolation(ex))
            {
                await tx.RollbackAsync();
                _db.ChangeTracker.Clear();
                continue;
            }
            catch
            {
                await tx.RollbackAsync();
                throw;
            }
        }

        throw new SakuraConflictException("warehouse.codeCapacityExceeded", "Không thể sinh mã Xuất kho do tranh chấp đồng thời quá nhiều lần, vui lòng thử lại.");
    }


    // KHÔNG có tham số status — phiếu Xuất kho luôn "shipped" (xem OutboundDetailStatus), lọc theo
    // đó vô nghĩa (mọi dòng đều khớp).
    public async Task<PmcWarehouseOutboundListResult> GetOutboundListAsync(string? search, DateTime? dateFrom, DateTime? dateTo, int page, int pageSize)
    {
        page = page < 1 ? 1 : page;
        pageSize = pageSize is < 1 or > 200 ? 20 : pageSize;

        var query = _db.SakuraWarehouseOutbounds.AsNoTracking().Include(x => x.Pallets).AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            string s = search.Trim();
            query = query.Where(x => x.OutboundCode.Contains(s) || x.Pallets.Any(p => p.PalletNumber.Contains(s)));
        }
        if (dateFrom.HasValue)
            query = query.Where(x => x.CreatedAt >= dateFrom.Value.Date);
        if (dateTo.HasValue)
            query = query.Where(x => x.CreatedAt < dateTo.Value.Date.AddDays(1));

        int total = await query.CountAsync();
        var rows = await query
            .OrderByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        // Tra Product 1 lượt cho TOÀN BỘ Pallet của cả trang (tránh N+1 query khi mỗi phiếu Xuất kho
        // đều cần tra ngược Product qua phiếu Nhập kho gốc).
        var allInboundPalletIds = rows.SelectMany(x => x.Pallets.Select(p => p.InboundPalletId)).Distinct().ToList();
        var productByInboundPalletId = allInboundPalletIds.Count == 0
            ? new Dictionary<int, string>()
            : await _db.SakuraWarehouseInboundPallets.AsNoTracking()
                .Where(ip => allInboundPalletIds.Contains(ip.Id))
                .Join(_db.SakuraWarehouseInbounds.AsNoTracking(), ip => ip.InboundId, i => i.Id, (ip, i) => new { ip.Id, i.ProductName })
                .ToDictionaryAsync(x => x.Id, x => x.ProductName);

        return new PmcWarehouseOutboundListResult
        {
            Rows = rows.Select(x =>
            {
                string productNames = string.Join(", ", x.Pallets
                    .Select(p => productByInboundPalletId.TryGetValue(p.InboundPalletId, out var pn) ? pn : null)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Distinct());
                return new PmcWarehouseOutboundListRow
                {
                    Id = x.Id,
                    OutboundCode = x.OutboundCode,
                    ProductName = productNames,
                    PalletCount = x.Pallets.Count,
                    TotalQuantity = x.Pallets.Sum(p => p.Quantity),
                    Status = OutboundDetailStatus,
                    CreatedAt = x.CreatedAt,
                    CreatedBy = x.CreatedBy
                };
            }).ToList(),
            Total = total,
            Page = page,
            PageSize = pageSize
        };
    }

    public async Task<PmcWarehouseOutboundDetail?> GetOutboundDetailAsync(int id)
    {
        var outbound = await _db.SakuraWarehouseOutbounds.AsNoTracking().Include(x => x.Pallets).FirstOrDefaultAsync(x => x.Id == id);
        if (outbound == null) return null;
        var cartonsByPallet = await LoadCartonsByPalletAsync(outbound.Pallets.Select(p => p.PalletNumber));
        var productByPallet = await LoadProductByOutboundPalletsAsync(outbound.Pallets);
        return ToOutboundDetail(outbound, cartonsByPallet, productByPallet);
    }

    // 4 điều kiện Xuất kho — dùng CHUNG cho ValidateOutboundPalletAsync và ConfirmOutboundAsync.
    private async Task<(SakuraWarehouseInboundPallet Pallet, List<PmcWarehouseCartonInfo> Cartons, string? ProductName, string? ProductCode)> CheckOutboundPalletAsync(string? palletNumber, List<string> sessionPallets)
    {
        if (string.IsNullOrWhiteSpace(palletNumber))
            throw new SakuraValidationException("warehouse.palletNumberMissing", "Thiếu Pallet Number.");
        string pallet = palletNumber.Trim();

        if (sessionPallets.Contains(pallet, StringComparer.OrdinalIgnoreCase))
            throw new SakuraValidationException("warehouse.palletDuplicateInSession", $"Pallet '{pallet}' đã có trong danh sách đang quét.", new { pallet });

        var inboundPallet = await _db.SakuraWarehouseInboundPallets.FirstOrDefaultAsync(x => x.PalletNumber == pallet);
        if (inboundPallet == null)
            throw new SakuraValidationException("warehouse.palletNotInbound", $"Pallet '{pallet}' chưa được Nhập kho — không thể Xuất kho.", new { pallet });

        if (inboundPallet.Status == "shipped")
            throw new SakuraConflictException("warehouse.palletAlreadyOutbound", $"Pallet '{pallet}' đã được Xuất kho từ trước.", new { pallet });

        var cartons = await _db.CartonSnScanLogs.AsNoTracking().Where(c => c.PalletNumber == pallet && !c.IsDeleted).ToListAsync();
        if (cartons.Count == 0)
            throw new SakuraValidationException("warehouse.palletNotFound", $"Không tìm thấy Pallet Number '{pallet}' đã in.", new { pallet });

        string? workOrder = cartons.Select(c => c.WorkOrder).FirstOrDefault(w => !string.IsNullOrWhiteSpace(w));
        string? color = cartons.Select(c => c.Color).FirstOrDefault(c => !string.IsNullOrWhiteSpace(c));
        decimal qty = cartons.Sum(c => (decimal)c.CountSerial);

        bool matches =
            string.Equals(workOrder ?? "", inboundPallet.WorkOrder ?? "", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(color ?? "", inboundPallet.Color ?? "", StringComparison.OrdinalIgnoreCase) &&
            qty == inboundPallet.Quantity;
        if (!matches)
            throw new SakuraConflictException("warehouse.palletDataMismatch", $"Dữ liệu Pallet '{pallet}' hiện tại không khớp với lúc Nhập kho — vui lòng kiểm tra lại trước khi xuất.", new { pallet });

        // Xuất kho KHÔNG chọn Product trước (khác Nhập kho) -> Product hiển thị chỉ để tham khảo,
        // tra ngược từ đúng phiếu Nhập kho gốc của Pallet này (1 Pallet chỉ thuộc đúng 1 phiếu Nhập).
        var inboundDoc = await _db.SakuraWarehouseInbounds.AsNoTracking()
            .Where(i => i.Id == inboundPallet.InboundId)
            .Select(i => new { i.ProductName, i.ProductCode })
            .FirstOrDefaultAsync();

        return (inboundPallet, ToCartonInfoList(cartons), inboundDoc?.ProductName, inboundDoc?.ProductCode);
    }

    // ── Helpers dùng chung ───────────────────────────────────────────────────────────────────

    // Ghi 1 dòng audit "ai đã Undo/xoá gì, lúc nào" — CHỈ add vào ChangeTracker, KHÔNG tự
    // SaveChangesAsync (để gộp atomic cùng 1 lần lưu với thao tác chính đang thực hiện, xem các nơi
    // gọi hàm này). Bản thân Undo/Delete là hard-delete (mất hẳn dữ liệu gốc), dòng audit này là nơi
    // DUY NHẤT còn giữ lại "việc này đã xảy ra, do ai, lúc nào" sau khi xoá.
    private void LogAudit(string action, string? recordCode, string? palletNumber, string? performedBy)
    {
        _db.SakuraWarehouseAuditLogs.Add(new SakuraWarehouseAuditLog
        {
            Action = action,
            RecordCode = recordCode,
            PalletNumber = palletNumber,
            PerformedAt = SakuraService.ChinaNow(),
            PerformedBy = performedBy
        });
    }

    private async Task<string?> ResolveProductCodeByColorAsync(string? color)
    {
        if (string.IsNullOrWhiteSpace(color)) return null;
        var colorMeta = await _serialConfig.GetColorMetaMapAsync();
        return colorMeta.TryGetValue(color, out var meta) ? meta.SkuPvId : null;
    }

    private static List<string> NormalizePalletList(List<string>? pallets) =>
        (pallets ?? new List<string>())
            .Select(p => (p ?? "").Trim())
            .Where(p => p.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static async Task<string> NextCodeAsync(IQueryable<string> existingCodesQuery, string prefix)
    {
        var existing = await existingCodesQuery.Where(c => c.StartsWith(prefix)).ToListAsync();
        int max = 0;
        foreach (string c in existing)
        {
            if (int.TryParse(c.Substring(prefix.Length), out int n) && n > max)
                max = n;
        }
        int next = max + 1;
        if (next > MaxCodeRunningNumber)
            throw new SakuraConflictException("warehouse.codeCapacityExceeded", $"Không thể sinh mã: đã vượt quá {MaxCodeRunningNumber}.");
        return prefix + next.ToString("D5");
    }

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2601 || sqlEx.Number == 2627);

    // Phân biệt lỗi trùng UNIQUE INDEX trên PalletNumber (2 người quét trùng đúng 1 Pallet vật lý
    // cùng lúc — KHÔNG nên retry, vì retry lại vẫn trùng y hệt) với lỗi trùng mã InboundCode/
    // OutboundCode tự sinh (retry được, xem NextCodeAsync). SQL Server luôn kèm tên index trong
    // message lỗi 2601/2627 nên check theo đó là đủ, không cần parse riêng.
    private static bool IsPalletNumberUniqueViolation(DbUpdateException ex) =>
        IsUniqueViolation(ex) && ex.InnerException is SqlException sqlEx &&
        sqlEx.Message.Contains("PalletNumber", StringComparison.OrdinalIgnoreCase);

    // Tra lại danh sách Carton/thùng (CartonSnScanLog) hiện có của 1 nhóm Pallet Number — dùng để
    // hiện "trong Pallet này có những thùng nào" ở cả bảng đang quét (New) lẫn Detail đã lưu. KHÔNG
    // lưu snapshot riêng cho cartons (khác WorkOrder/Color/Quantity đã snapshot trên Pallet) vì dữ
    // liệu carton gắn với PalletNumber là lịch sử quét cố định, không đổi sau khi đã in tem Pallet.
    private async Task<Dictionary<string, List<PmcWarehouseCartonInfo>>> LoadCartonsByPalletAsync(IEnumerable<string> palletNumbers)
    {
        var pallets = palletNumbers.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (pallets.Count == 0) return new Dictionary<string, List<PmcWarehouseCartonInfo>>(StringComparer.OrdinalIgnoreCase);

        var cartons = await _db.CartonSnScanLogs.AsNoTracking()
            .Where(c => c.PalletNumber != null && pallets.Contains(c.PalletNumber) && !c.IsDeleted)
            .OrderBy(c => c.CartonNumber)
            .ToListAsync();

        return cartons.GroupBy(c => c.PalletNumber!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => ToCartonInfoList(g.ToList()), StringComparer.OrdinalIgnoreCase);
    }

    // Xuất kho KHÔNG chọn Product trước -> Product hiển thị chỉ để tham khảo, tra ngược qua
    // InboundPalletId -> phiếu Nhập kho gốc của từng Pallet Xuất kho (join 1 lượt cho cả danh sách,
    // tránh N+1 query khi hiện Detail/List).
    private async Task<Dictionary<string, (string? ProductName, string? ProductCode)>> LoadProductByOutboundPalletsAsync(List<SakuraWarehouseOutboundPallet> outboundPallets)
    {
        var result = new Dictionary<string, (string?, string?)>(StringComparer.OrdinalIgnoreCase);
        if (outboundPallets.Count == 0) return result;

        var inboundPalletIds = outboundPallets.Select(p => p.InboundPalletId).Distinct().ToList();
        var productByInboundPalletId = await _db.SakuraWarehouseInboundPallets.AsNoTracking()
            .Where(ip => inboundPalletIds.Contains(ip.Id))
            .Join(_db.SakuraWarehouseInbounds.AsNoTracking(), ip => ip.InboundId, i => i.Id, (ip, i) => new { ip.Id, i.ProductName, i.ProductCode })
            .ToDictionaryAsync(x => x.Id, x => (x.ProductName, x.ProductCode));

        foreach (var p in outboundPallets)
        {
            result[p.PalletNumber] = productByInboundPalletId.TryGetValue(p.InboundPalletId, out var pi) ? (pi.ProductName, pi.ProductCode) : (null, null);
        }
        return result;
    }

    private static List<PmcWarehouseCartonInfo> ToCartonInfoList(List<CartonSnScanLog> cartons) =>
        cartons.Select(c => new PmcWarehouseCartonInfo { CartonNumber = c.CartonNumber, Serial = c.Serial, CountSerial = c.CountSerial }).ToList();

    // Status CẤP PHIẾU Nhập kho — KHÔNG lưu cột riêng, luôn suy ra sống từ Status của từng Pallet con
    // (nguồn thật duy nhất), tránh 2 nơi lưu trạng thái lệch nhau:
    // "in_stock" = chưa Pallet nào bị Xuất kho, "shipped" = TẤT CẢ đã Xuất kho hết,
    // "partial" = một phần đã Xuất kho, phần còn lại vẫn trong kho.
    private static string ComputeInboundStatus(int palletCount, int inStockCount)
    {
        if (palletCount == 0 || inStockCount == palletCount) return "in_stock";
        if (inStockCount == 0) return "shipped";
        return "partial";
    }

    private static PmcWarehouseInboundDetail ToInboundDetail(SakuraWarehouseInbound x, Dictionary<string, List<PmcWarehouseCartonInfo>>? cartonsByPallet = null)
    {
        int palletCount = x.Pallets.Count;
        int inStockCount = x.Pallets.Count(p => p.Status == "in_stock");
        return new PmcWarehouseInboundDetail
        {
            Id = x.Id,
            InboundCode = x.InboundCode,
            ProductId = x.ProductId,
            ProductName = x.ProductName,
            ProductCode = x.ProductCode,
            Status = ComputeInboundStatus(palletCount, inStockCount),
            CreatedAt = x.CreatedAt,
            CreatedBy = x.CreatedBy,
            Pallets = x.Pallets.OrderBy(p => p.Id).Select(p => new PmcWarehouseInboundPalletRow
            {
                Id = p.Id,
                PalletNumber = p.PalletNumber,
                WorkOrder = p.WorkOrder,
                Color = p.Color,
                Quantity = p.Quantity,
                ScannedAt = p.ScannedAt,
                ScannedBy = p.ScannedBy,
                Status = p.Status,
                Cartons = (cartonsByPallet != null && cartonsByPallet.TryGetValue(p.PalletNumber, out var c)) ? c : new List<PmcWarehouseCartonInfo>()
            }).ToList()
        };
    }

    // Status cấp phiếu Xuất kho — LUÔN là "shipped": khác Nhập kho, 1 phiếu Xuất kho đã tồn tại
    // nghĩa là mọi Pallet trong đó đúng định nghĩa đã rời kho (Undo 1 Pallet là XOÁ hẳn dòng đó khỏi
    // phiếu chứ không đổi trạng thái, nên phiếu còn tồn tại thì mọi dòng còn lại luôn "shipped" —
    // không có trạng thái trung gian như Nhập kho). Vẫn trả field Status ra để UI dùng chung 1 kiểu
    // badge/cột với tab Nhập kho cho nhất quán.
    private const string OutboundDetailStatus = "shipped";

    private static PmcWarehouseOutboundDetail ToOutboundDetail(
        SakuraWarehouseOutbound x,
        Dictionary<string, List<PmcWarehouseCartonInfo>>? cartonsByPallet = null,
        Dictionary<string, (string? ProductName, string? ProductCode)>? productByPallet = null) => new PmcWarehouseOutboundDetail
    {
        Id = x.Id,
        OutboundCode = x.OutboundCode,
        Status = OutboundDetailStatus,
        CreatedAt = x.CreatedAt,
        CreatedBy = x.CreatedBy,
        Pallets = x.Pallets.OrderBy(p => p.Id).Select(p =>
        {
            var productInfo = (productByPallet != null && productByPallet.TryGetValue(p.PalletNumber, out var pi)) ? pi : (ProductName: (string?)null, ProductCode: (string?)null);
            return new PmcWarehouseOutboundPalletRow
            {
                Id = p.Id,
                PalletNumber = p.PalletNumber,
                WorkOrder = p.WorkOrder,
                Color = p.Color,
                Quantity = p.Quantity,
                ScannedAt = p.ScannedAt,
                ScannedBy = p.ScannedBy,
                ProductName = productInfo.ProductName,
                ProductCode = productInfo.ProductCode,
                Cartons = (cartonsByPallet != null && cartonsByPallet.TryGetValue(p.PalletNumber, out var c)) ? c : new List<PmcWarehouseCartonInfo>()
            };
        }).ToList()
    };
}

// 1 dòng Carton/thùng (CartonSnScanLog) bên trong 1 Pallet — hiện chi tiết "pallet này có những
// thùng nào" ở cả bảng đang quét lẫn Detail đã lưu (xem PmcWarehouseService.LoadCartonsByPalletAsync).
public class PmcWarehouseCartonInfo
{
    public string CartonNumber { get; set; } = "";
    public string Serial { get; set; } = "";
    public int CountSerial { get; set; }
}

// 1 Pallet đã validate xong (chưa lưu DB) — hiện lên bảng đang quét trên giao diện.
public class PmcWarehousePalletInfo
{
    public string PalletNumber { get; set; } = "";
    public string? WorkOrder { get; set; }
    public string? Color { get; set; }
    public decimal Quantity { get; set; }
    // Chỉ có giá trị khi quét Xuất kho (tra ngược từ phiếu Nhập kho gốc) — quét Nhập kho luôn null
    // vì đã hiện sẵn ở Product của cả phiếu, không cần lặp lại từng Pallet.
    public string? ProductName { get; set; }
    public string? ProductCode { get; set; }
    public List<PmcWarehouseCartonInfo> Cartons { get; set; } = new();
}

// 1 dòng tổng hợp tồn kho theo Product — xem PmcWarehouseService.GetStockSummaryAsync.
public class PmcWarehouseStockSummaryRow
{
    public string ProductName { get; set; } = "";
    public string? ProductCode { get; set; }
    public int PalletCount { get; set; }
    public decimal TotalQuantity { get; set; }
}

// Kết quả Dashboard tổng quan Nhập/Xuất kho — xem PmcWarehouseService.GetDashboardAsync.
public class PmcWarehouseDashboardSummary
{
    public int InboundRecordCount { get; set; }
    public int InboundPalletCount { get; set; }
    public decimal InboundQuantity { get; set; }
    public int OutboundRecordCount { get; set; }
    public int OutboundPalletCount { get; set; }
    public decimal OutboundQuantity { get; set; }
    public int CurrentStockPalletCount { get; set; }
    public decimal CurrentStockQuantity { get; set; }
    public List<PmcWarehouseDashboardProductRow> ByProduct { get; set; } = new();
    public List<PmcWarehouseDashboardTrendPoint> Trend { get; set; } = new();
    // Toàn bộ Product từng Nhập kho (KHÔNG áp filter) — đổ vào dropdown Product Filter.
    public List<string> AllProducts { get; set; } = new();
}

public class PmcWarehouseDashboardProductRow
{
    public string ProductName { get; set; } = "";
    public int InboundPalletCount { get; set; }
    public decimal InboundQuantity { get; set; }
    public int OutboundPalletCount { get; set; }
    public decimal OutboundQuantity { get; set; }
    public int CurrentStockPalletCount { get; set; }
    public decimal CurrentStockQuantity { get; set; }
}

// 1 điểm trên biểu đồ xu hướng theo ngày (gộp Nhập + Xuất trong ngày đó, mọi Product hoặc đã lọc).
public class PmcWarehouseDashboardTrendPoint
{
    public DateTime Date { get; set; }
    public decimal InboundQuantity { get; set; }
    public decimal OutboundQuantity { get; set; }
}

public class PmcWarehouseInboundListRow
{
    public int Id { get; set; }
    public string InboundCode { get; set; } = "";
    public string ProductName { get; set; } = "";
    public int PalletCount { get; set; }
    public int InStockCount { get; set; }
    public decimal TotalQuantity { get; set; }
    // "in_stock" / "shipped" / "partial" — suy ra sống từ Status của các Pallet con, xem
    // PmcWarehouseService.ComputeInboundStatus.
    public string Status { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
}

public class PmcWarehouseInboundListResult
{
    public List<PmcWarehouseInboundListRow> Rows { get; set; } = new();
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}

public class PmcWarehouseInboundDetail
{
    public int Id { get; set; }
    public string InboundCode { get; set; } = "";
    public int? ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public string? ProductCode { get; set; }
    public string Status { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public List<PmcWarehouseInboundPalletRow> Pallets { get; set; } = new();
}

public class PmcWarehouseInboundPalletRow
{
    public int Id { get; set; }
    public string PalletNumber { get; set; } = "";
    public string? WorkOrder { get; set; }
    public string? Color { get; set; }
    public decimal Quantity { get; set; }
    public DateTime ScannedAt { get; set; }
    public string? ScannedBy { get; set; }
    public string Status { get; set; } = "";
    public List<PmcWarehouseCartonInfo> Cartons { get; set; } = new();
}

public class PmcWarehouseOutboundListRow
{
    public int Id { get; set; }
    public string OutboundCode { get; set; } = "";
    // Gộp tên các Product khác nhau có trong phiếu (thường chỉ 1, nhưng Xuất kho không giới hạn
    // cùng 1 Product như Nhập kho nên có thể lẫn nhiều Product) — nối bằng ", ".
    public string ProductName { get; set; } = "";
    public int PalletCount { get; set; }
    public decimal TotalQuantity { get; set; }
    // Luôn "shipped" — xem PmcWarehouseService.OutboundDetailStatus.
    public string Status { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
}

public class PmcWarehouseOutboundListResult
{
    public List<PmcWarehouseOutboundListRow> Rows { get; set; } = new();
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}

public class PmcWarehouseOutboundDetail
{
    public int Id { get; set; }
    public string OutboundCode { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public List<PmcWarehouseOutboundPalletRow> Pallets { get; set; } = new();
}

public class PmcWarehouseOutboundPalletRow
{
    public int Id { get; set; }
    public string PalletNumber { get; set; } = "";
    public string? WorkOrder { get; set; }
    public string? Color { get; set; }
    public decimal Quantity { get; set; }
    public DateTime ScannedAt { get; set; }
    public string? ScannedBy { get; set; }
    // Tra ngược từ phiếu Nhập kho gốc của Pallet này — xem PmcWarehouseService.LoadProductByOutboundPalletsAsync.
    public string? ProductName { get; set; }
    public string? ProductCode { get; set; }
    public List<PmcWarehouseCartonInfo> Cartons { get; set; } = new();
}

// Bodies cho controller.
public class PmcWarehouseValidateInboundRequest
{
    public int? ProductId { get; set; }
    public string? ProductName { get; set; }
    public string PalletNumber { get; set; } = "";
    public List<string>? SessionPallets { get; set; }
}

public class PmcWarehouseConfirmInboundRequest
{
    public int? ProductId { get; set; }
    public string? ProductName { get; set; }
    public List<string>? Pallets { get; set; }
}

// Body của .../inbound/{id}/add-pallet/validate — xem PmcWarehouseService.ValidateAddInboundPalletAsync.
public class PmcWarehouseValidateAddInboundPalletRequest
{
    public string PalletNumber { get; set; } = "";
    public List<string>? SessionPallets { get; set; }
}

// Body của .../inbound/{id}/add-pallets — xem PmcWarehouseService.AddPalletsToInboundAsync.
public class PmcWarehouseAddInboundPalletsRequest
{
    public List<string>? Pallets { get; set; }
}

public class PmcWarehouseValidateOutboundRequest
{
    public string PalletNumber { get; set; } = "";
    public List<string>? SessionPallets { get; set; }
}

public class PmcWarehouseConfirmOutboundRequest
{
    public List<string>? Pallets { get; set; }
}

// Kết quả bulk delete — xem PmcWarehouseService.BulkDeleteInboundAsync/BulkDeleteOutboundAsync.
public class PmcWarehouseBulkDeleteResult
{
    public int Deleted { get; set; }
    public int Blocked { get; set; }
}

public class PmcWarehouseBulkDeleteRequest
{
    public List<int>? Ids { get; set; }
}
