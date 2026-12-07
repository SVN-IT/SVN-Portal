using Toast.Web.Data;

namespace Toast.Tests;

// Giờ của Toast theo Toast:TimeZone (mặc định giờ VN), không theo múi giờ máy chạy
public class ToastClockTests
{
    [Fact]
    public void Default_zone_is_vietnam()
    {
        Assert.Equal(TimeSpan.FromHours(7), ToastClock.Zone.GetUtcOffset(DateTime.UtcNow));
        Assert.InRange((ToastClock.Now - DateTime.UtcNow.AddHours(7)).Duration(), TimeSpan.Zero, TimeSpan.FromSeconds(5));
        // Viindoo lưu UTC: 01:30 UTC = 08:30 giờ VN
        Assert.Equal(new DateTime(2026, 11, 20, 8, 30, 0), ToastClock.FromUtc(new DateTime(2026, 11, 20, 1, 30, 0)));
    }
}
