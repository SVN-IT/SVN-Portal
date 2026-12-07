namespace Toast.Web.Data;

// Giờ của Toast = giờ theo Toast:TimeZone (mặc định Asia/Ho_Chi_Minh), không theo múi giờ máy server (server cloud thường để UTC).
// Mọi chỗ lấy "bây giờ" dùng ToastClock.Now thay DateTime.Now. DB lưu giờ này (không kèm múi giờ), giống SVN_ProductionInputLogs /
// dashboard đang đọc giờ VN. Đặt 1 lần lúc khởi động (Program.cs): đổi múi giờ phải khởi động lại app.
public static class ToastClock
{
    public const string DefaultZone = "Asia/Ho_Chi_Minh";

    public static TimeZoneInfo Zone { get; private set; } = Find(DefaultZone);

    public static DateTime Now => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Zone).DateTime;

    // Giờ UTC (VD Viindoo lưu UTC) -> giờ Toast
    public static DateTime FromUtc(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);

    public static void Use(string? id) => Zone = Find(string.IsNullOrWhiteSpace(id) ? DefaultZone : id.Trim());

    // Nhận tên IANA (Asia/Ho_Chi_Minh) hoặc tên Windows (SE Asia Standard Time); Windows không đổi được tên IANA thì thử tên Windows tương ứng
    static TimeZoneInfo Find(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (TimeZoneNotFoundException)
        {
            if (id == DefaultZone) return TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time");
            if (TimeZoneInfo.TryConvertIanaIdToWindowsId(id, out var win)) return TimeZoneInfo.FindSystemTimeZoneById(win);
            throw new InvalidOperationException($"Toast:TimeZone = \"{id}\": máy này không có múi giờ đó (VD đúng: {DefaultZone}).");
        }
    }
}
