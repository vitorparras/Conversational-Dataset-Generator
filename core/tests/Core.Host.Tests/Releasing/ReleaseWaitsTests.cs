using Core.Host.Releasing;

namespace Core.Host.Tests.Releasing;

/// <summary>A domain whose check keeps failing is tried less and less, never less than once in the ceiling, and no other domain waits for it.</summary>
public sealed class ReleaseWaitsTests
{
    private const int Failing = 1;
    private const int Other = 2;

    [Fact]
    public void EachFailureInARowDoublesTheWaitUpToTheCeiling()
    {
        var clock = new ManualClock();
        var waits = new ReleaseWaits(clock);

        var lasted = Enumerable.Range(0, 12).Select(_ => WaitAfterAFailure(waits, clock)).ToList();

        Assert.Equal([5, 10, 20, 40, 80, 160, 320, 640, 1_280, 2_560, 3_600, 3_600], lasted);
    }

    [Fact]
    public void CheckThatEndsBringsTheFirstWaitBack()
    {
        var clock = new ManualClock();
        var waits = new ReleaseWaits(clock);
        _ = WaitAfterAFailure(waits, clock);
        waits.Lengthen(Failing);

        waits.End(Failing);

        Assert.False(waits.Holds(Failing));
        Assert.Equal(5, WaitAfterAFailure(waits, clock));
    }

    [Fact]
    public void DomainThatFailsHoldsNoOther()
    {
        var waits = new ReleaseWaits(new ManualClock());
        waits.Lengthen(Failing);

        waits.End(Other);

        Assert.Equal((true, false), (waits.Holds(Failing), waits.Holds(Other)));
    }

    /// <summary>How many seconds the domain is held after one more failure.</summary>
    private static int WaitAfterAFailure(ReleaseWaits waits, ManualClock clock)
    {
        waits.Lengthen(Failing);
        var seconds = 0;
        while (waits.Holds(Failing))
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            seconds++;
        }

        return seconds;
    }
}
