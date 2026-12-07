namespace Toast.Web.Features.Pop;

/// <summary>
/// Cấu hình màn POP (mục "Pop" trong appsettings.json, không có thì dùng mặc định dưới đây).
/// Mẫu tem của màn = mọi mẫu có Công đoạn này (không lọc Loại tem).
/// </summary>
public class PopOptions
{
    public const string Section = "Pop";

    public string Operation { get; set; } = "POP";
}
