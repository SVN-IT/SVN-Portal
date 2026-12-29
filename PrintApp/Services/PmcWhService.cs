using System.Data;
using Microsoft.EntityFrameworkCore;
using PrintApp.Data;
using PrintApp.Models;

namespace PrintApp.Services;

// Tab "Shipment" ở /sakura/whlabel — vai trò WH: quét Pallet Number để đối chiếu + cộng dồn vào
// Order Line của phiếu PMC đã lập (SM_Sakura_Shipment/SM_Sakura_Shipment_Line, xem PmcService).
// HOÀN TOÀN không đụng gì tới cách PMC nhập liệu — Order Line không có ô WO/PO nào cả, nên đối
// chiếu Pallet <-> Order Line dựa theo PRODUCT CODE (đã tự tách từ ProductName lúc PMC Confirm,
// xem PmcService.ExtractProductCode), KHÔNG theo WO.
//
// Nguyên tắc kiểm soát (WMS): DeliveredQty CHỈ được ghi qua ScanPalletAsync (không nhận trực tiếp
// từ client), 1 Pallet Number chỉ load được ĐÚNG 1 lần trong toàn hệ thống, không cho quét vượt số
// lượng còn thiếu của dòng (chặn thừa), và Status LUÔN là hệ quả của dữ liệu quét thật (tự
// confirmed -> loading ở lần quét đầu, tự lùi lại confirmed nếu gỡ hết lượt quét, chỉ cho Shipped
// khi MỌI dòng đã giao đúng đủ). Nếu phiếu có 2+ dòng CÙNG Product Code (khác số lượng đặt), quét
// dùng "first-fit": thử các dòng còn thiếu hàng theo thứ tự nhập trước, chọn dòng ĐẦU TIÊN đủ chỗ
// chứa TRỌN pallet — không tách 1 pallet vào nhiều dòng.
public class PmcWhService
{
    private readonly AppDbContext _db;
    private readonly SerialConfigService _serialConfig;

    public PmcWhService(AppDbContext db, SerialConfigService serialConfig)
    {
        _db = db;
        _serialConfig = serialConfig;
    }

    // Danh sách Shipment cho WH (view kiểu hàng đợi xử lý) — mặc định CHỈ hiện confirmed/loading
    // (đơn đang cần xử lý); truyền status cụ thể để xem lại Shipped/Cancelled/Draft. Sắp theo
    // OrderDate TĂNG DẦN (đơn cũ xử lý trước — FIFO), khác PMC list (mới nhất trước).
    public async Task<PmcWhShipmentListResult> GetShipmentsAsync(string? status, string? search, int page, int pageSize)
    {
        page = page < 1 ? 1 : page;
        pageSize = pageSize is < 1 or > 200 ? 20 : pageSize;

        var query = _db.SakuraShipments.AsNoTracking().Include(x => x.Lines).Where(x => !x.IsDeleted).AsQueryable();

        query = !string.IsNullOrWhiteSpace(status)
            ? query.Where(x => x.Status == status)
            : query.Where(x => x.Status == "confirmed" || x.Status == "loading");

        if (!string.IsNullOrWhiteSpace(search))
        {
            string s = search.Trim();
            query = query.Where(x => x.OrderNumber.Contains(s) || x.CustomerName.Contains(s) || (x.PoErp != null && x.PoErp.Contains(s)));
        }

        int total = await query.CountAsync();

        var shipments = await query
            .OrderBy(x => x.OrderDate)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var rows = shipments.Select(x => new PmcWhShipmentListRow
        {
            Id = x.Id,
            OrderNumber = x.OrderNumber,
            PoErp = x.PoErp,
            CustomerName = x.CustomerName,
            DeliveryAddress = x.DeliveryAddress,
            Status = x.Status,
            OrderDate = x.OrderDate,
            TotalLines = x.Lines.Count,
            CompletedLines = x.Lines.Count(l => l.DeliveredQty >= l.Quantity)
        }).ToList();

        return new PmcWhShipmentListResult { Rows = rows, Total = total, Page = page, PageSize = pageSize };
    }

    // Chi tiết 1 Shipment cho màn Loading (bấm GO) — đủ Ordered/Delivered/Remaining từng dòng + lịch
    // sử quét (để hiện list "Đã quét gần đây" có nút gỡ).
    public async Task<PmcWhShipmentDetail?> GetShipmentDetailAsync(int id)
    {
        var shipment = await _db.SakuraShipments.AsNoTracking()
            .Include(x => x.Lines).ThenInclude(l => l.Scans)
            .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
        return shipment == null ? null : ToWhDetail(shipment);
    }

    // Quét 1 Pallet Number vào phiếu — bước lõi của WMS check: tra ngược Pallet -> WO/Color (bảng
    // SM_Sakura_CartonLabel_Data đã có sẵn từ lúc in Carton/Pallet Label) -> Color -> Product Code
    // (SM_Sakura_ProductVariant.SkuPvId, cùng nguồn dữ liệu in lên tem) -> khớp đúng 1 Order Line
    // còn thiếu hàng của phiếu. Mọi trường hợp không khớp/vượt số lượng đều CHẶN NGAY, không có chế
    // độ "cảnh báo rồi vẫn cho qua".
    public async Task<PmcWhShipmentDetail> ScanPalletAsync(int shipmentId, string palletNumber, string? scannedBy)
    {
        if (string.IsNullOrWhiteSpace(palletNumber))
            throw new SakuraValidationException("whShipment.palletNumberMissing", "Thiếu Pallet Number.");
        string pallet = palletNumber.Trim();

        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            var shipment = await _db.SakuraShipments.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == shipmentId && !x.IsDeleted);
            if (shipment == null)
                throw new SakuraValidationException("whShipment.notFound", $"Không tìm thấy Shipment #{shipmentId}.");

            if (shipment.Status == "shipped")
                throw new SakuraConflictException("whShipment.alreadyShipped", $"Shipment '{shipment.OrderNumber}' đã Shipped, không thể quét thêm.", new { orderNumber = shipment.OrderNumber });
            if (shipment.Status == "cancelled")
                throw new SakuraConflictException("whShipment.cancelled", $"Shipment '{shipment.OrderNumber}' đã bị hủy, không thể quét.", new { orderNumber = shipment.OrderNumber });

            // 1 Pallet chỉ load được ĐÚNG 1 lần trong toàn hệ thống (kể cả vào chính đơn này).
            bool alreadyScanned = await _db.SakuraShipmentLineScans.AnyAsync(sc => sc.PalletNumber == pallet);
            if (alreadyScanned)
                throw new SakuraConflictException("whShipment.palletAlreadyLoaded", $"Pallet '{pallet}' đã được load lên xe từ trước — không thể load 2 lần.", new { pallet });

            var cartons = await _db.CartonSnScanLogs.AsNoTracking()
                .Where(c => c.PalletNumber == pallet && !c.IsDeleted)
                .ToListAsync();
            if (cartons.Count == 0)
                throw new SakuraValidationException("whShipment.palletNotFound", $"Không tìm thấy Pallet Number '{pallet}' đã in.", new { pallet });

            string? workOrder = cartons.Select(c => c.WorkOrder).FirstOrDefault(w => !string.IsNullOrWhiteSpace(w));
            string? color = cartons.Select(c => c.Color).FirstOrDefault(c => !string.IsNullOrWhiteSpace(c));
            decimal palletQty = cartons.Sum(c => (decimal)c.CountSerial);

            string? productCode = null;
            if (!string.IsNullOrWhiteSpace(color))
            {
                var colorMeta = await _serialConfig.GetColorMetaMapAsync();
                if (colorMeta.TryGetValue(color, out var meta))
                    productCode = meta.SkuPvId;
            }
            if (string.IsNullOrWhiteSpace(productCode))
                throw new SakuraValidationException("whShipment.palletProductUnknown", $"Không xác định được mã sản phẩm của Pallet '{pallet}' (màu '{color}').", new { pallet, color });

            // Lấy TẤT CẢ dòng cùng Product Code còn thiếu hàng (không chỉ dòng đầu tiên) — phiếu có
            // thể có 2+ dòng cùng 1 sản phẩm nhưng khác số lượng đặt (VD dòng 1 đặt 5, dòng 2 đặt
            // 20). Ưu tiên dòng nhập trước (LineIndex nhỏ hơn — giống tinh thần FIFO), nhưng CHỈ
            // chọn dòng nào đủ chỗ chứa TRỌN pallet (first-fit) — KHÔNG tách 1 pallet (1 khối vật lý
            // duy nhất) vào nhiều dòng khác nhau, để 1 lượt quét luôn ứng với đúng 1 dòng scan log,
            // undo/truy vết mới rõ ràng.
            var candidateLines = shipment.Lines
                .Where(l => string.Equals(l.ProductCode, productCode, StringComparison.OrdinalIgnoreCase) && l.DeliveredQty < l.Quantity)
                .OrderBy(l => l.LineIndex)
                .ToList();

            if (candidateLines.Count == 0)
            {
                bool anyLineMatchesProduct = shipment.Lines.Any(l => string.Equals(l.ProductCode, productCode, StringComparison.OrdinalIgnoreCase));
                if (anyLineMatchesProduct)
                    throw new SakuraConflictException("whShipment.lineAlreadyFull", $"Sản phẩm '{productCode}' trong phiếu '{shipment.OrderNumber}' đã đủ số lượng — Pallet '{pallet}' bị dư.", new { pallet, productCode, orderNumber = shipment.OrderNumber });
                throw new SakuraValidationException("whShipment.productNotInShipment", $"Sản phẩm '{productCode}' (Pallet '{pallet}') không có trong phiếu '{shipment.OrderNumber}'.", new { pallet, productCode, orderNumber = shipment.OrderNumber });
            }

            var line = candidateLines.FirstOrDefault(l => palletQty <= l.Quantity - l.DeliveredQty);
            if (line == null)
            {
                decimal maxRemaining = candidateLines.Max(l => l.Quantity - l.DeliveredQty);
                throw new SakuraConflictException(
                    "whShipment.exceedsRemaining",
                    $"Pallet '{pallet}' có {palletQty} sản phẩm — không dòng nào của sản phẩm '{productCode}' trong phiếu '{shipment.OrderNumber}' còn đủ chỗ chứa (nhiều nhất còn thiếu {maxRemaining}).",
                    new { pallet, palletQty, remaining = maxRemaining, productCode, orderNumber = shipment.OrderNumber });
            }

            DateTime now = SakuraService.ChinaNow();
            _db.SakuraShipmentLineScans.Add(new SakuraShipmentLineScan
            {
                ShipmentLineId = line.Id,
                PalletNumber = pallet,
                WorkOrder = workOrder,
                QuantityScanned = palletQty,
                ScannedAt = now,
                ScannedBy = scannedBy
            });
            line.DeliveredQty += palletQty;

            if (shipment.Status == "confirmed")
                shipment.Status = "loading";

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            return (await GetShipmentDetailAsync(shipmentId))!;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // Gỡ (undo) ĐÚNG 1 lần quét nhầm — trừ lại DeliveredQty của đúng dòng đó, không đụng các lần
    // quét khác. Nếu sau khi gỡ, Shipment không còn lượt quét nào -> Status tự lùi confirmed
    // (status luôn phản ánh đúng dữ liệu thật, không cho lệch tay).
    public async Task<PmcWhShipmentDetail> UndoScanAsync(int scanId, string? undoneBy)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            var scan = await _db.SakuraShipmentLineScans.FirstOrDefaultAsync(sc => sc.Id == scanId);
            if (scan == null)
                throw new SakuraValidationException("whShipment.scanNotFound", $"Không tìm thấy lượt quét #{scanId}.");

            var line = await _db.SakuraShipmentLines.FirstOrDefaultAsync(l => l.Id == scan.ShipmentLineId);
            if (line == null)
                throw new SakuraValidationException("whShipment.scanNotFound", $"Không tìm thấy lượt quét #{scanId}.");

            var shipment = await _db.SakuraShipments.FirstOrDefaultAsync(x => x.Id == line.ShipmentId);
            if (shipment == null)
                throw new SakuraValidationException("whShipment.notFound", $"Không tìm thấy Shipment liên quan đến lượt quét #{scanId}.");

            if (shipment.Status == "shipped")
                throw new SakuraConflictException("whShipment.alreadyShipped", $"Shipment '{shipment.OrderNumber}' đã Shipped, không thể gỡ lượt quét.", new { orderNumber = shipment.OrderNumber });

            line.DeliveredQty -= scan.QuantityScanned;
            if (line.DeliveredQty < 0) line.DeliveredQty = 0;
            _db.SakuraShipmentLineScans.Remove(scan);
            await _db.SaveChangesAsync(); // xoá trước để đếm chính xác các lượt quét còn lại bên dưới

            var lineIds = await _db.SakuraShipmentLines.Where(l => l.ShipmentId == shipment.Id).Select(l => l.Id).ToListAsync();
            bool anyScanLeft = await _db.SakuraShipmentLineScans.AnyAsync(sc => lineIds.Contains(sc.ShipmentLineId));
            if (!anyScanLeft && shipment.Status == "loading")
            {
                shipment.Status = "confirmed";
                await _db.SaveChangesAsync();
            }

            await tx.CommitAsync();
            return (await GetShipmentDetailAsync(shipment.Id))!;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // "✓ Mark Shipped" — CHỈ cho khi MỌI dòng đã DeliveredQty == Quantity ĐÚNG KHỚP (không thiếu,
    // không thừa — thừa đã bị chặn ngay lúc quét ở ScanPalletAsync rồi nên ở đây chỉ còn khả năng
    // thiếu). Không có đường tắt nào set Shipped tay mà bỏ qua check này.
    public async Task<PmcWhShipmentDetail> MarkShippedAsync(int shipmentId, string? shippedBy)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            var shipment = await _db.SakuraShipments.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == shipmentId && !x.IsDeleted);
            if (shipment == null)
                throw new SakuraValidationException("whShipment.notFound", $"Không tìm thấy Shipment #{shipmentId}.");

            if (shipment.Status == "shipped")
                throw new SakuraConflictException("whShipment.alreadyShipped", $"Shipment '{shipment.OrderNumber}' đã Shipped từ trước.", new { orderNumber = shipment.OrderNumber });
            if (shipment.Status == "cancelled")
                throw new SakuraConflictException("whShipment.cancelled", $"Shipment '{shipment.OrderNumber}' đã bị hủy.", new { orderNumber = shipment.OrderNumber });

            var shortLines = shipment.Lines.Where(l => l.DeliveredQty != l.Quantity).ToList();
            if (shortLines.Count > 0)
                throw new SakuraConflictException(
                    "whShipment.notFullyDelivered",
                    $"Chưa thể Shipped '{shipment.OrderNumber}' — còn {shortLines.Count} dòng chưa giao đủ.",
                    new { orderNumber = shipment.OrderNumber, count = shortLines.Count });

            shipment.Status = "shipped";
            shipment.ShippedAt = SakuraService.ChinaNow();
            shipment.ShippedBy = shippedBy;

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            return (await GetShipmentDetailAsync(shipmentId))!;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    private static PmcWhShipmentDetail ToWhDetail(SakuraShipment s) => new PmcWhShipmentDetail
    {
        Id = s.Id,
        OrderNumber = s.OrderNumber,
        CustomerName = s.CustomerName,
        DeliveryAddress = s.DeliveryAddress,
        PoErp = s.PoErp,
        OrderDate = s.OrderDate,
        Status = s.Status,
        ShippedAt = s.ShippedAt,
        ShippedBy = s.ShippedBy,
        Lines = s.Lines.OrderBy(l => l.LineIndex).Select(l => new PmcWhShipmentLineRow
        {
            Id = l.Id,
            ProductName = l.ProductName,
            Description = l.Description,
            ProductCode = l.ProductCode,
            Unit = l.Unit,
            Quantity = l.Quantity,
            DeliveredQty = l.DeliveredQty,
            Remaining = l.Quantity - l.DeliveredQty,
            Scans = l.Scans.OrderByDescending(sc => sc.ScannedAt).Select(sc => new PmcWhScanRow
            {
                Id = sc.Id,
                PalletNumber = sc.PalletNumber,
                WorkOrder = sc.WorkOrder,
                QuantityScanned = sc.QuantityScanned,
                ScannedAt = sc.ScannedAt,
                ScannedBy = sc.ScannedBy
            }).ToList()
        }).ToList()
    };
}

// 1 dòng trong hàng đợi List của tab Shipment (WH) — xem PmcWhService.GetShipmentsAsync.
public class PmcWhShipmentListRow
{
    public int Id { get; set; }
    public string OrderNumber { get; set; } = "";
    public string? PoErp { get; set; }
    public string CustomerName { get; set; } = "";
    public string? DeliveryAddress { get; set; }
    public string Status { get; set; } = "";
    public DateTime OrderDate { get; set; }
    public int TotalLines { get; set; }
    public int CompletedLines { get; set; }
}

public class PmcWhShipmentListResult
{
    public List<PmcWhShipmentListRow> Rows { get; set; } = new();
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}

// Chi tiết đầy đủ cho màn Loading (bấm GO) — xem PmcWhService.GetShipmentDetailAsync.
public class PmcWhShipmentDetail
{
    public int Id { get; set; }
    public string OrderNumber { get; set; } = "";
    public string CustomerName { get; set; } = "";
    public string? DeliveryAddress { get; set; }
    public string? PoErp { get; set; }
    public DateTime OrderDate { get; set; }
    public string Status { get; set; } = "";
    public DateTime? ShippedAt { get; set; }
    public string? ShippedBy { get; set; }
    public List<PmcWhShipmentLineRow> Lines { get; set; } = new();
}

public class PmcWhShipmentLineRow
{
    public int Id { get; set; }
    public string ProductName { get; set; } = "";
    public string? Description { get; set; }
    public string? ProductCode { get; set; }
    public string? Unit { get; set; }
    public decimal Quantity { get; set; }
    public decimal DeliveredQty { get; set; }
    public decimal Remaining { get; set; }
    public List<PmcWhScanRow> Scans { get; set; } = new();
}

public class PmcWhScanRow
{
    public int Id { get; set; }
    public string PalletNumber { get; set; } = "";
    public string? WorkOrder { get; set; }
    public decimal QuantityScanned { get; set; }
    public DateTime ScannedAt { get; set; }
    public string? ScannedBy { get; set; }
}

// Body của POST /api/sakura/whlabel/shipments/{id}/scan.
public class WhScanPalletRequest
{
    public string PalletNumber { get; set; } = "";
}
