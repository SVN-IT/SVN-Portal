namespace PrintApp.Models;

// Payload gửi lên từ view Carton SN (PrintApp/Views/Sakura/CartonSN.cshtml) để build ZPL
// cho tem Carton Label (template key "CartonLabel" trong SM_Sakura_ZplTemplate).
public class CartonLabelPrintRequest
{
    public string CartonNumber { get; set; } = "";
    public string Color { get; set; } = "";
    public string Condition { get; set; } = "";
    public List<string> SerialNumbers { get; set; } = new();
    // Work Order + Pallet ID hiện đang nhập trên UI — chỉ dùng để chặn SỚM (trước khi build ZPL)
    // nếu Pallet ID này đã thuộc 1 Work Order khác (xem BuildCartonLabelZplAsync). Không bắt buộc.
    public string? WorkOrder { get; set; }
    public string? PalletId { get; set; }

    // ── Tem "Carton Delivery" (chỉ thị trường HongKong — ProductCode KHÔNG chứa "C54") ─────────
    // IncludeCartonDelivery: client tự tính từ ProductCode lúc lookup WO (xem CartonSN.cshtml
    // isCartonNumberAutoMode) — true = HongKong -> in thêm 1 tem "Carton Delivery" ngay sau tem Carton
    // Label chính. PoNumber/InboundReference/WarehouseReference: lấy từ CHÍNH khối Pallet Info
    // Template đang chọn trên form (đã validate không rỗng trước khi Carton Number được mở khoá —
    // xem validatePalletInfoFields()), CÙNG giá trị sẽ dùng cho tem Pallet của WO này.
    public bool IncludeCartonDelivery { get; set; }
    public string? PoNumber { get; set; }
    public string? InboundReference { get; set; }
    public string? WarehouseReference { get; set; }
}

// Trả về từ workorder-lookup — Color/TotalQuantity lấy từ Odoo (giống SnLabel), PrintedQuantity/
// RemainingQuantity tính từ SM_Sakura_CartonLabel_Data. ExpectedQuantity là số serial cần quét cho
// CARTON HIỆN TẠI: bằng CartonPcsPerCarton nếu còn đủ hộp, hoặc bằng đúng RemainingQuantity
// nếu đây là carton lẻ hộp cuối cùng (RemainingQuantity < CartonPcsPerCarton).
public class CartonWorkOrderLookupResponse
{
    public string WorkOrder { get; set; } = "";
    public string Color { get; set; } = "";
    public int TotalQuantity { get; set; }
    public int PrintedQuantity { get; set; }
    public int RemainingQuantity { get; set; }
    public int ExpectedQuantity { get; set; }
    public int TotalCarton { get; set; }
    public int RemainingCarton { get; set; }
    public int? ProductId { get; set; }

    // Mã sản phẩm (bracket code từ Odoo, vd "RM15A-1001RW") + EAN thật của WO — client tự suy ra
    // WO này có phải Rework WO không (hậu tố "RW") để rẽ nhánh sang chế độ Repack ngay trong
    // trang CartonSN, không cần trang riêng — xem CartonSN.cshtml's lookupWorkOrder().
    public string? ProductCode { get; set; }
    public string? Ean { get; set; }

    // PO Number/Inbound Reference/Warehouse Reference cho tem Pallet/Carton Delivery — do PMC tự
    // nhập theo Work Order qua /sakura/pmc (xem PmcService.GetPalletInfoByWorkOrderAsync), KHÔNG
    // còn lấy từ Odoo nữa. null/rỗng = PMC chưa nhập cho WO này — CartonSN.cshtml tự khoá "bước
    // tiếp theo" và báo rõ cần vào trang PMC bổ sung, xem validatePalletInfoFields().
    public string? PoNumber { get; set; }
    public string? InboundReference { get; set; }
    public string? WarehouseReference { get; set; }
}

// Trình duyệt gọi SAU KHI đã gửi ZPL thành công tới bridge cục bộ (in thật, không phải Preview)
// — lưu các serial không rỗng vào SM_Sakura_CartonLabel_Data. SerialNumbers PHẢI đúng vị trí SN1..SN10
// trên form (ô trống giữ ""), giống payload gửi cho /api/sakura/cartonsn/print.
public class CartonReportPrintResultRequest
{
    public string WorkOrder { get; set; } = "";
    public string CartonNumber { get; set; } = "";
    public string Color { get; set; } = "";
    public string Condition { get; set; } = "";
    public List<string> SerialNumbers { get; set; } = new();
    // Pallet ID hiện đang nhập trên UI (nếu có) — carton này được gom thẳng vào pallet đó ngay
    // lúc lưu kết quả in, không cần thao tác "Manage" thủ công. Xem RecordCartonScanAsync.
    public string? PalletId { get; set; }

    // PO Number/Inbound Reference/Warehouse Reference đang chọn trên UI lúc in carton này — snapshot
    // NGAY LÚC IN (không đợi Pallet "chốt" mới có), để Reprint Carton (tem Carton Delivery, thị
    // trường HongKong) luôn có sẵn dữ liệu này dù pallet CHƯA từng chốt lần nào. Xem RecordCartonScanAsync.
    public string? PoNumber { get; set; }
    public string? InboundReference { get; set; }
    public string? WarehouseReference { get; set; }

    // Cùng cờ IncludeCartonDelivery đã gửi ở /api/sakura/cartonsn/print (client tự biết sẵn từ lúc
    // lookup WO, KHÔNG cần đoán lại) — true = HongKong -> RecordCartonScanAsync tra thêm Delivery
    // Address từ Odoo để snapshot NGAY LÚC IN, giống PoNumber/InboundReference/WarehouseReference ở
    // trên. false (KF) -> KHÔNG gọi Odoo, giữ đúng nguyên tắc "KF đi thẳng, không tốn thêm round-trip
    // nào" đang áp dụng ở CartonSnPrint.
    public bool IncludeCartonDelivery { get; set; }
}

// 1 dòng lịch sử = 1 carton đã in (khớp 1-1 với SM_Sakura_CartonLabel_Data) — dùng cho trang
// History của Carton SN Label.
public class CartonSnHistoryItemDto
{
    public int Id { get; set; }
    public string CartonNumber { get; set; } = "";
    public string WorkOrder { get; set; } = "";
    public string Color { get; set; } = "";
    public string Condition { get; set; } = "";
    public int CountSerial { get; set; }
    public string Serial { get; set; } = ""; // CSV toàn bộ serial của carton này
    public DateTime ScanDate { get; set; }
    public string? PalletId { get; set; }
    public string? PalletNumber { get; set; }

    // Thời điểm tem Pallet của Pallet Number này được in LẦN ĐẦU (SM_Sakura_CartonLabel_Data.Package_Date)
    // — null nếu carton chưa từng được gom vào 1 lô Pallet đã in tem.
    public DateTime? PackageDate { get; set; }
    public bool IsReprint { get; set; }
    public DateTime? LastReprintAt { get; set; }
    public int ReprintCount { get; set; }
    public string? ReworkWorkOrder { get; set; }
    public DateTime? LastRepackedAt { get; set; }
    public int RepackCount { get; set; }
}

public class CartonSnHistoryPageDto
{
    public List<CartonSnHistoryItemDto> Items { get; set; } = new();
    public int TotalCount { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}

// 1 dòng = 1 Pallet Number đã in tem (nhóm nhiều carton của SM_Sakura_CartonLabel_Data theo
// PalletNumber) — dùng cho tab "Pallet Labels" ở trang Reprint.
public class CartonSnPalletReprintItemDto
{
    public string PalletNumber { get; set; } = "";
    public string PalletId { get; set; } = "";
    public string WorkOrder { get; set; } = "";
    public string Color { get; set; } = "";
    public int CartonCount { get; set; }
    public int UnitCount { get; set; }
    public bool IsPalletReprint { get; set; }
    public DateTime? LastPalletReprintAt { get; set; }
    public int PalletReprintCount { get; set; }
    public DateTime LastScanDate { get; set; }

    // Snapshot PO Number/Inbound Reference/Warehouse Reference lấy từ đúng lô carton của Pallet
    // Number này (ghi lúc "chốt"/in tem — xem SakuraService.BuildPalletLabelZplAsync). SkuPvId/Ean
    // KHÔNG lưu DB — suy ra động từ Color qua SerialConfigService.GetColorMetaMapAsync (đúng logic dùng lúc in
    // tem thật), hiển thị để người dùng biết rõ tem Pallet này in nội dung SKU/EAN gì.
    public string? PoNumber { get; set; }
    public string? InboundReference { get; set; }
    public string? WarehouseReference { get; set; }
    public string? DeliveryAddress { get; set; }
    public string? SkuPvId { get; set; }
    public string? Ean { get; set; }

    // Thời điểm tem Pallet của Pallet Number này được in LẦN ĐẦU (SM_Sakura_CartonLabel_Data.Package_Date)
    // — cùng 1 giá trị cho mọi carton của Pallet Number này. Null cho các bản ghi cũ trước khi
    // thêm cột này (chưa backfill).
    public DateTime? PackageDate { get; set; }
}

public class CartonSnPalletReprintPageDto
{
    public List<CartonSnPalletReprintItemDto> Items { get; set; } = new();
    public int TotalCount { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}

public class CartonReprintRequest
{
    public int Id { get; set; }
}

public class PalletReprintRequest
{
    public string PalletNumber { get; set; } = "";
}

// Kết quả build lại ZPL cho Reprint (carton lẫn pallet) — trả về cho client để gửi tới Local
// Bridge, giống hệt luồng in thật (bridge cục bộ, không gửi trực tiếp từ server).
public class CartonReprintZplResponse
{
    public string Zpl { get; set; } = "";
    public string CartonNumber { get; set; } = "";

    // Tem "Carton Delivery" đi kèm — CHỈ có giá trị nếu carton này thuộc thị trường HongKong
    // (ProductCode KHÔNG chứa "C54") VÀ tra lại được EAN/Delivery Address từ Odoo lúc reprint
    // (best-effort — lỗi Odoo ở bước này KHÔNG chặn reprint tem Carton Label chính, xem
    // SakuraService.ReprintCartonLabelAsync).
    public string? CartonDeliveryZpl { get; set; }

    // Lý do CartonDeliveryZpl = null — luôn có giá trị khi CartonDeliveryZpl null (kể cả lý do
    // bình thường "không phải HongKong", không riêng gì lỗi thật) để client biết chính xác vì sao
    // thiếu tem, không phải đoán mò.
    public string? CartonDeliveryWarning { get; set; }
}

public class PalletReprintZplResponse
{
    public string Zpl { get; set; } = "";
    public string PalletNumber { get; set; } = "";
    public int QuantityCartons { get; set; }
    public int QuantityUnits { get; set; }
    public List<string> Pdf417Zpls { get; set; } = new();
}

// Payload gửi lên khi người vận hành bấm "Confirm & Continue" trên modal cảnh báo thiếu PO
// Number/Inbound Reference/Warehouse Reference/Delivery Address (palletInfoConfirmOverlay ở
// CartonSN.cshtml) — xem SakuraController.LogPalletInfoConfirm/SakuraService.LogPalletInfoConfirmAsync.
public class PalletInfoConfirmLogRequest
{
    public string WorkOrder { get; set; } = "";
    public List<string> MissingFields { get; set; } = new();
}
