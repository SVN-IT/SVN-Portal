using System.Globalization;
using System.Reflection;

namespace Toast.Web.Data;

// Phiên bản đang chạy, hiện ở cuối màn trạm: "@IT-TEAM · ver 1.0.0 · 211126-0934 · 95d3ec8"
// (Version trong csproj · giờ build theo giờ VN ddMMyy-HHmm, cùng kiểu tên thư mục deploy · mã commit). Ghi lúc build (ToastBuildInfo trong csproj)
public static class AppVersion
{
    static readonly Assembly Assembly = typeof(AppVersion).Assembly;

    public static string Version => Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "?";

    public static DateTime? BuildTimeUtc =>
        DateTime.TryParse(Metadata("BuildTime"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t) ? t : null;

    public static string? Commit => Metadata("Commit") is { Length: > 0 } c ? c : null;

    public static string Text => string.Join(" · ", new[]
    {
        "@IT-TEAM",
        "ver " + Version,
        BuildTimeUtc is { } t ? ToastClock.FromUtc(t).ToString("ddMMyy-HHmm", CultureInfo.InvariantCulture) : null,
        Commit
    }.Where(x => x != null));

    static string? Metadata(string key) =>
        Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == key)?.Value;
}
