namespace SigmaHub.Web.Data;

/// <summary>
/// Hub time = wall clock in <c>Hub:TimeZone</c> (default Asia/Ho_Chi_Minh), independent of the server's own time zone
/// (cloud servers usually run on UTC). Every "now" in the app goes through this class instead of <see cref="DateTime.Now"/>.
/// The zone is set once at startup (Program.cs); tests can freeze the clock with <see cref="Freeze"/>.
/// </summary>
public static class HubClock
{
    public const string DefaultZone = "Asia/Ho_Chi_Minh";

    static Func<DateTimeOffset> utcNow = () => DateTimeOffset.UtcNow;

    public static TimeZoneInfo Zone { get; private set; } = Find(DefaultZone);

    /// <summary>Current instant (UTC). Use for durations and cookie timestamps.</summary>
    public static DateTimeOffset UtcNow => utcNow();

    /// <summary>
    /// <see cref="System.TimeProvider"/> backed by <see cref="UtcNow"/>, for framework code that takes one
    /// (cookie expiry), so a frozen clock in tests also moves cookie lifetimes.
    /// </summary>
    public static TimeProvider TimeProvider { get; } = new HubTimeProvider();

    /// <summary>Current local time in <see cref="Zone"/>, without offset (what the DB stores).</summary>
    public static DateTime Now => TimeZoneInfo.ConvertTime(UtcNow, Zone).DateTime;

    /// <summary>Converts a UTC value (e.g. from Viindoo) to hub local time.</summary>
    public static DateTime FromUtc(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);

    /// <summary>Sets the zone from config. Empty means the default; an unknown id fails fast at startup.</summary>
    public static void Use(string? id) => Zone = Find(string.IsNullOrWhiteSpace(id) ? DefaultZone : id.Trim());

    /// <summary>
    /// Test hook: makes <see cref="UtcNow"/> return the value of <paramref name="now"/> until the result is disposed.
    /// The clock is process-wide, so tests that freeze it must not run in parallel with time-sensitive tests.
    /// </summary>
    public static IDisposable Freeze(Func<DateTimeOffset> now)
    {
        var previous = utcNow;
        utcNow = now;
        return new Restore(() => utcNow = previous);
    }

    public static IDisposable Freeze(DateTimeOffset now) => Freeze(() => now);

    // Accepts IANA (Asia/Ho_Chi_Minh) or Windows ids (SE Asia Standard Time); older Windows hosts may lack IANA lookups.
    static TimeZoneInfo Find(string id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (TimeZoneNotFoundException)
        {
            if (id == DefaultZone)
                return TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time");
            if (TimeZoneInfo.TryConvertIanaIdToWindowsId(id, out var windowsId))
                return TimeZoneInfo.FindSystemTimeZoneById(windowsId);
            throw new InvalidOperationException($"Hub:TimeZone = \"{id}\": máy này không có múi giờ đó (ví dụ đúng: {DefaultZone}).");
        }
    }

    sealed class HubTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => UtcNow;
    }

    sealed class Restore(Action restore) : IDisposable
    {
        Action? pending = restore;

        public void Dispose()
        {
            pending?.Invoke();
            pending = null;
        }
    }
}
