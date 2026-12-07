namespace Toast.Web.Features.LabelTemplate;

/// <summary>Mẫu tem ZPL (bảng Toast_LabelTemplate). Chuyển từ bảng SVN_label_template của Twist.</summary>
public class LabelTemplate
{
    public int Id { get; set; }
    public string DefaultCode { get; set; } = "";
    public string Type { get; set; } = "";
    // Phân biệt dự án (Toast, ...)
    public string Operation { get; set; } = "";
    public string Size { get; set; } = "";
    // DPI máy in mà ZPL được thiết kế cho: 300 (chuẩn, in được cả máy 600 dpi nhờ ZplDpi) hoặc 600 (chỉ máy 600 dpi)
    public int Dpi { get; set; } = 300;
    public string ZplData { get; set; } = "";
    // Giá trị các biến {KEY} trong ZPL, lưu dạng JSON. Value trống = điền lúc in.
    public List<LabelVariable> Variables { get; set; } = [];
    // Khoá: không cho sửa / xoá. Bật tắt tuỳ ý.
    public bool IsLocked { get; set; }
    // File thiết kế ZebraDesigner (.nlbl / .lbl) lưu kèm mẫu để sau này mở lại sửa (01/12/2026, người dùng chốt). Chỉ lưu trữ, Toast không đọc.
    // Nội dung không trả trong JSON (GET api/{id}/design để tải về).
    public string? DesignFileName { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public byte[]? DesignFile { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

public class LabelVariable
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}
