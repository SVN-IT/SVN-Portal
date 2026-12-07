namespace Toast.Web.Features.WalterInbox;

/// <summary>
/// KHÔNG DÙNG NỮA (04/12/2026, người dùng chốt ID duy nhất theo ngày, xem LabelPallet / LabelCounter): giữ class để migration không xoá bảng đã tạo (023 / 024).
/// Lệnh in theo PO (bảng Toast_LabelBatch, 03/12/2026, người dùng chốt): mỗi PO + mã sản phẩm 1 dòng, chốt lúc in lần đầu và dùng lại lần sau
/// (không phải nhập lại). Số thứ tự Carton ID chạy liên tục cả PO (1..CartonTotal), pallet tự chuyển theo CartonsPerPallet
/// (thùng 41 với 40 thùng / pallet = pallet 2). Thùng = dòng Toast_LabelPrintLog có BatchId.
/// </summary>
public class LabelBatch
{
    public int Id { get; set; }
    // Công đoạn của mẫu tem (VD "Walter Inbox")
    public string Project { get; set; } = "";
    public string Po { get; set; } = "";
    public string DefaultCode { get; set; } = "";
    // Tổng pcs của PO + QTY / thùng (03/12/2026, người dùng chốt): tổng số thùng = làm tròn lên PoQty / QtyPerCarton, thùng cuối là thùng lẻ
    // (QTY = phần còn lại, VD 6400 / 2000 = 3 × 2000 + 1 × 400). null = lệnh in tạo trước khi có 2 cột này (QTY lấy theo ô nhập)
    public int? PoQty { get; set; }
    public int? QtyPerCarton { get; set; }
    // Tổng số thùng của PO (số trong Carton ID, quyết định số chữ số)
    public int CartonTotal { get; set; }
    public int CartonsPerPallet { get; set; }
    // Lot Code đang dùng (đổi được giữa chừng PO; mỗi thùng lưu lot của nó ở LabelPrintLog.LotCode)
    public string? LotCode { get; set; }
    // WO gần nhất in PO này: mở lại WO thì tự điền PO
    public string? WoName { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public int PalletTotal => CartonsPerPallet > 0 ? (CartonTotal + CartonsPerPallet - 1) / CartonsPerPallet : 0;
    public int PalletOf(int cartonSeq) => (cartonSeq - 1) / Math.Max(CartonsPerPallet, 1) + 1;

    public static int CartonsFor(int poQty, int qtyPerCarton) => (poQty + qtyPerCarton - 1) / qtyPerCarton;

    // QTY in trên tem của thùng số seq: thùng cuối = phần còn lại, còn lại = QTY / thùng. null = lệnh in cũ (không có tổng pcs)
    public int? QtyOf(int cartonSeq) => PoQty is { } po && QtyPerCarton is { } per && per > 0
        ? (cartonSeq >= CartonTotal ? po - (CartonTotal - 1) * per : per)
        : null;
}
