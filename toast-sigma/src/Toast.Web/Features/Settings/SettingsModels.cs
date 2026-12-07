using Toast.Web.Features.LabelTemplate;
using Toast.Web.Features.Station;
using Toast.Web.Features.Viindoo;

namespace Toast.Web.Features.Settings;

// Màn Cài đặt: các mục sửa được trên trang (ghi vào appsettings.json). PIN / mật khẩu không bao giờ trả về trình duyệt.
public sealed class SettingsData
{
    public StationSettings Station { get; set; } = new();
    public List<AdminUserSetting> AdminUsers { get; set; } = [];
    public LabelTemplateOptions LabelTemplate { get; set; } = new();
    public List<ViindooProjectInfo> Projects { get; set; } = [];
    public TestWoOptions TestWo { get; set; } = new();
}

// Mục Toast (trạm). LeaderPin: trả về luôn trống; gửi lên trống = giữ PIN cũ
public sealed class StationSettings
{
    public string PushProduction { get; set; } = PushModes.Off;
    public bool WriteDashboardLog { get; set; }
    public bool RequireLeaderPin { get; set; } = true;
    public string? LeaderPin { get; set; }
    public bool HasLeaderPin { get; set; }
    // Ca làm việc (Toast:Shifts), kiểm tra bằng ShiftRules.Check; có lỗi thì không lưu
    public List<ShiftOptions> Shifts { get; set; } = [];
    public int ScanSyncEvery { get; set; }
    public int ScanSyncIdleSeconds { get; set; } = 30;
}

// Tài khoản admin. OriginalUserName = tên trước khi sửa (trống = tài khoản mới); Password trống = giữ mật khẩu cũ
public sealed class AdminUserSetting
{
    public string UserName { get; set; } = "";
    public string? OriginalUserName { get; set; }
    public string? Password { get; set; }
    public bool HasPassword { get; set; }
}
