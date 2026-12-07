using Microsoft.Extensions.Caching.Memory;
using SigmaHub.Web.Data;

namespace SigmaHub.Tests;

[Collection(HubClockCollection.Name)]
public class LoginThrottleTests
{
    static readonly ThrottlePolicy Policy = new(3, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(2));

    readonly LoginThrottle throttle = new(new MemoryCache(new MemoryCacheOptions()));
    DateTimeOffset now = new(2026, 11, 28, 1, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Enter_policy_matches_d18()
    {
        Assert.Equal(new ThrottlePolicy(20, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(2)), ThrottlePolicy.Enter);
    }

    [Fact]
    public void Locks_after_max_failures_and_unlocks_after_lockout()
    {
        using var _ = HubClock.Freeze(() => now);
        Assert.False(throttle.RecordFailure("k", Policy));
        Assert.False(throttle.RecordFailure("k", Policy));
        Assert.False(throttle.IsLocked("k"));
        Assert.True(throttle.RecordFailure("k", Policy));
        Assert.True(throttle.IsLocked("k"));

        now = now.AddMinutes(2).AddSeconds(-1);
        Assert.True(throttle.IsLocked("k"));
        now = now.AddSeconds(1);
        Assert.False(throttle.IsLocked("k"));
        // Counter starts over after a lockout
        Assert.False(throttle.RecordFailure("k", Policy));
    }

    [Fact]
    public void Failures_outside_window_do_not_count()
    {
        using var _ = HubClock.Freeze(() => now);
        throttle.RecordFailure("k", Policy);
        throttle.RecordFailure("k", Policy);
        now = now.AddMinutes(5);
        Assert.False(throttle.RecordFailure("k", Policy));
        Assert.False(throttle.IsLocked("k"));
    }

    [Fact]
    public void Keys_are_independent_and_reset_clears()
    {
        using var _ = HubClock.Freeze(() => now);
        for (int i = 0; i < 3; i++)
            throttle.RecordFailure("ip-a", Policy);
        Assert.True(throttle.IsLocked("ip-a"));
        Assert.False(throttle.IsLocked("ip-b"));
        throttle.Reset("ip-a");
        Assert.False(throttle.IsLocked("ip-a"));
    }
}
