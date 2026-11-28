using Messenger.Infrastructure;

namespace Messenger.Tests;

/// <summary>PostgreSQL speichert Mikrosekunden. Die Uhr des Servers muss so genau sein wie die Datenbank (ADR-008).</summary>
public sealed class MicrosecondTimeProviderTests
{
    [Fact]
    public void The_clock_never_has_a_fraction_of_a_microsecond()
    {
        var clock = new MicrosecondTimeProvider();

        for (var i = 0; i < 1000; i++)
        {
            Assert.Equal(0, clock.GetUtcNow().Ticks % 10);
        }
    }

    [Fact]
    public void The_clock_is_close_to_the_system_time_and_keeps_its_offset()
    {
        var before = DateTimeOffset.UtcNow;
        var now = new MicrosecondTimeProvider().GetUtcNow();

        Assert.InRange((now - before).TotalMilliseconds, -1, 1000);
        Assert.Equal(TimeSpan.Zero, now.Offset);
    }
}
