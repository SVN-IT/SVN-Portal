using SigmaHub.Web.Data;

namespace SigmaHub.Tests;

/// <summary>HubClock follows Hub:TimeZone (Vietnam by default), not the machine zone, and can be frozen by tests.</summary>
[Collection(HubClockCollection.Name)]
public class HubClockTests
{
    [Fact]
    public void Default_zone_is_vietnam()
    {
        Assert.Equal(TimeSpan.FromHours(7), HubClock.Zone.GetUtcOffset(DateTime.UtcNow));
        Assert.InRange((HubClock.Now - DateTime.UtcNow.AddHours(7)).Duration(), TimeSpan.Zero, TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void From_utc_converts_to_vietnam_time()
    {
        // Viindoo stores UTC: 01:30 UTC = 08:30 in Vietnam
        Assert.Equal(new DateTime(2026, 11, 20, 8, 30, 0), HubClock.FromUtc(new DateTime(2026, 11, 20, 1, 30, 0)));
    }

    [Fact]
    public void Freeze_sets_now_and_restores_on_dispose()
    {
        var frozen = new DateTimeOffset(2026, 11, 28, 2, 0, 0, TimeSpan.Zero);
        using (HubClock.Freeze(frozen))
        {
            Assert.Equal(frozen, HubClock.UtcNow);
            Assert.Equal(new DateTime(2026, 11, 28, 9, 0, 0), HubClock.Now);
        }
        Assert.InRange((HubClock.UtcNow - DateTimeOffset.UtcNow).Duration(), TimeSpan.Zero, TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void Freeze_with_function_lets_tests_move_time_forward()
    {
        var now = new DateTimeOffset(2026, 11, 28, 0, 0, 0, TimeSpan.Zero);
        using (HubClock.Freeze(() => now))
        {
            now = now.AddHours(12).AddSeconds(1);
            Assert.Equal(new DateTimeOffset(2026, 11, 28, 12, 0, 1, TimeSpan.Zero), HubClock.UtcNow);
        }
    }

    [Fact]
    public void Use_accepts_empty_and_windows_ids_and_rejects_unknown()
    {
        try
        {
            HubClock.Use("");
            Assert.Equal(TimeSpan.FromHours(7), HubClock.Zone.BaseUtcOffset);
            HubClock.Use("SE Asia Standard Time");
            Assert.Equal(TimeSpan.FromHours(7), HubClock.Zone.BaseUtcOffset);
            var ex = Assert.Throws<InvalidOperationException>(() => HubClock.Use("Not/AZone"));
            Assert.Contains("Hub:TimeZone", ex.Message);
        }
        finally
        {
            HubClock.Use(HubClock.DefaultZone);
        }
    }
}

/// <summary>HubClock is process-wide: tests that change it must not run in parallel with each other.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class HubClockCollection
{
    public const string Name = "HubClock";
}
