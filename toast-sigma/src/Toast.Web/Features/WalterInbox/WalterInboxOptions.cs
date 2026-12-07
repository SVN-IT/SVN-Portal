namespace Toast.Web.Features.WalterInbox;

/// <summary>
/// Cấu hình màn Walter Inbox (mục "WalterInbox" trong appsettings.json, không có thì dùng mặc định dưới đây).
/// Mẫu ID (04/12/2026, người dùng chốt): {DC} = D/C (yyMMdd) của thùng (Pallet ID: D/C thùng đầu tiên của pallet), {SEQ} = số thứ tự trong ngày
/// (SeqDigits = 4 chữ số, tối đa 9999 / ngày, sang D/C mới đếm lại từ 1), phải có đúng 1 lần. {KEY} khác = giá trị biến trên tem. VD C-261204-0001, P-261204-0001.
/// Lot Code: người in nhập tự do (04/12/2026, bỏ yyMM theo D/C), tối đa 50 ký tự.
/// </summary>
public class WalterInboxOptions
{
    public const string Section = "WalterInbox";

    // Công đoạn + loại của mẫu tem (mẫu tìm theo mã sản phẩm của WO + 2 giá trị này)
    public string Operation { get; set; } = "Walter Inbox";
    public string TemplateType { get; set; } = "Carton";
    public string CartonIdFormat { get; set; } = "C-{DC}-{SEQ}";
    public string PalletIdFormat { get; set; } = "P-{DC}-{SEQ}";
    public int SeqDigits { get; set; } = 4;
}
