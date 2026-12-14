using Core.Host.Endpoints;

namespace Core.Host.Tests;

/// <summary>
/// At most one refusal of a person, a route and a reason goes to the chain each minute; any other of the three starts a minute of its own, and a minute given back, because the chain did
/// not take its refusal, admits the next one.
/// </summary>
public sealed class RefusalMinuteTests
{
    private const string Route = "/lotes/{id:long}";
    private static readonly DateTimeOffset Start = new(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void RepeatedRefusalsWithinAMinuteAdmitTheFirstOnly()
    {
        var minute = new RefusalMinute();

        bool[] admitted =
        [
            minute.Admits(1, Route, AccessRefusal.NotReached, Start),
            minute.Admits(1, Route, AccessRefusal.NotReached, Start.AddSeconds(30)),
            minute.Admits(1, Route, AccessRefusal.NotReached, Start.AddSeconds(59)),
        ];

        Assert.Equal([true, false, false], admitted);
    }

    [Fact]
    public void ARefusalAMinuteAfterTheLastAdmittedIsAdmittedAgain()
    {
        var minute = new RefusalMinute();
        _ = minute.Admits(1, Route, AccessRefusal.NotReached, Start);

        var again = minute.Admits(1, Route, AccessRefusal.NotReached, Start.AddMinutes(1));

        Assert.True(again);
    }

    [Fact]
    public void AnotherPersonRouteOrReasonIsAdmittedWithinTheSameMinute()
    {
        var minute = new RefusalMinute();
        _ = minute.Admits(1, Route, AccessRefusal.NotReached, Start);

        bool[] admitted =
        [
            minute.Admits(2, Route, AccessRefusal.NotReached, Start),
            minute.Admits(1, "/esvaziamento", AccessRefusal.NotReached, Start),
            minute.Admits(1, Route, AccessRefusal.NoAccessDeclared, Start),
        ];

        Assert.Equal([true, true, true], admitted);
    }

    [Fact]
    public void AMinuteGivenBackAdmitsTheNextRefusalWithinIt()
    {
        var minute = new RefusalMinute();
        _ = minute.Admits(1, Route, AccessRefusal.NotReached, Start);

        minute.Release(1, Route, AccessRefusal.NotReached, Start);

        Assert.True(minute.Admits(1, Route, AccessRefusal.NotReached, Start.AddSeconds(1)));
    }

    [Fact]
    public void GivingBackAnOlderMinuteKeepsTheOneAdmittedAfterIt()
    {
        var minute = new RefusalMinute();
        _ = minute.Admits(1, Route, AccessRefusal.NotReached, Start);
        _ = minute.Admits(1, Route, AccessRefusal.NotReached, Start.AddMinutes(1));

        minute.Release(1, Route, AccessRefusal.NotReached, Start);

        Assert.False(minute.Admits(1, Route, AccessRefusal.NotReached, Start.AddMinutes(1).AddSeconds(1)));
    }
}
