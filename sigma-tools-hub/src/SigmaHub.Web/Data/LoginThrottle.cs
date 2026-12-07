using Microsoft.Extensions.Caching.Memory;

namespace SigmaHub.Web.Data;

/// <summary>Failure budget: <see cref="MaxFailures"/> failures within <see cref="Window"/> lock the key for <see cref="Lockout"/>.</summary>
public sealed record ThrottlePolicy(int MaxFailures, TimeSpan Window, TimeSpan Lockout)
{
    /// <summary>/enter (D18): 20 unknown codes per IP within 5 minutes lock that IP for 2 minutes. Valid codes are not counted.</summary>
    public static ThrottlePolicy Enter { get; } = new(20, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(2));
}

/// <summary>
/// In-memory failure counter shared by employee code entry and admin login (ADR-002, ADR-004). Times come from
/// <see cref="HubClock"/> so tests can move time; IMemoryCache only evicts idle keys. Counters reset on app restart and are
/// per instance, which is accepted (single IIS instance). Callers build the key, e.g. "enter:&lt;ip&gt;".
/// </summary>
public sealed class LoginThrottle(IMemoryCache cache)
{
    sealed class Entry
    {
        public readonly Queue<DateTimeOffset> Failures = new();
        public DateTimeOffset? LockedUntil;
    }

    public bool IsLocked(string key)
    {
        if (!cache.TryGetValue(CacheKey(key), out Entry? entry) || entry == null)
            return false;
        lock (entry)
            return entry.LockedUntil is { } until && HubClock.UtcNow < until;
    }

    /// <summary>Records one failure; returns true when this failure starts a lockout.</summary>
    public bool RecordFailure(string key, ThrottlePolicy policy)
    {
        var entry = cache.GetOrCreate(CacheKey(key), e =>
        {
            // Eviction only; the throttle decisions themselves use HubClock.
            e.SlidingExpiration = policy.Window + policy.Lockout;
            return new Entry();
        })!;
        lock (entry)
        {
            var now = HubClock.UtcNow;
            if (entry.LockedUntil is { } until && now >= until)
                entry.LockedUntil = null;
            while (entry.Failures.Count > 0 && now - entry.Failures.Peek() >= policy.Window)
                entry.Failures.Dequeue();
            entry.Failures.Enqueue(now);
            if (entry.Failures.Count < policy.MaxFailures)
                return false;
            entry.Failures.Clear();
            entry.LockedUntil = now + policy.Lockout;
            return true;
        }
    }

    public void Reset(string key) => cache.Remove(CacheKey(key));

    static string CacheKey(string key) => "hub-throttle:" + key;
}
