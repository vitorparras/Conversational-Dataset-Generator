using Core.Host.Endpoints;

namespace Core.Host.Tests;

/// <summary>
/// At most one refusal of a person, a route and a reason goes to the chain each minute; any other of the three starts a minute of its own. A refusal of the same three that comes while
/// the chain writes the admitted one waits for it, and goes to the chain if the chain did not take that one.
/// </summary>
public sealed class RefusalMinuteTests
{
    private const string Route = "/lotes/{id:long}";
    private static readonly DateTimeOffset Start = new(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RepeatedRefusalsWithinAMinuteAdmitTheFirstOnly()
    {
        var minute = new RefusalMinute();
        var first = await minute.AdmitsAsync(1, Route, AccessRefusal.NotReached, Start, Token);
        minute.Settle(1, Route, AccessRefusal.NotReached, Start, taken: true);

        bool[] admitted =
        [
            first,
            await minute.AdmitsAsync(1, Route, AccessRefusal.NotReached, Start.AddSeconds(30), Token),
            await minute.AdmitsAsync(1, Route, AccessRefusal.NotReached, Start.AddSeconds(59), Token),
        ];

        Assert.Equal([true, false, false], admitted);
    }

    [Fact]
    public async Task ARefusalAMinuteAfterTheLastAdmittedIsAdmittedAgain()
    {
        var minute = new RefusalMinute();
        _ = await minute.AdmitsAsync(1, Route, AccessRefusal.NotReached, Start, Token);
        minute.Settle(1, Route, AccessRefusal.NotReached, Start, taken: true);

        var again = await minute.AdmitsAsync(1, Route, AccessRefusal.NotReached, Start.AddMinutes(1), Token);

        Assert.True(again);
    }

    [Fact]
    public async Task AnotherPersonRouteOrReasonIsAdmittedWithinTheSameMinute()
    {
        var minute = new RefusalMinute();
        _ = await minute.AdmitsAsync(1, Route, AccessRefusal.NotReached, Start, Token);

        bool[] admitted =
        [
            await minute.AdmitsAsync(2, Route, AccessRefusal.NotReached, Start, Token),
            await minute.AdmitsAsync(1, "/esvaziamento", AccessRefusal.NotReached, Start, Token),
            await minute.AdmitsAsync(1, Route, AccessRefusal.NoAccessDeclared, Start, Token),
        ];

        Assert.Equal([true, true, true], admitted);
    }

    [Fact]
    public async Task AMinuteNotTakenAdmitsTheNextRefusalWithinIt()
    {
        var minute = new RefusalMinute();
        _ = await minute.AdmitsAsync(1, Route, AccessRefusal.NotReached, Start, Token);

        minute.Settle(1, Route, AccessRefusal.NotReached, Start, taken: false);

        Assert.True(await minute.AdmitsAsync(1, Route, AccessRefusal.NotReached, Start.AddSeconds(1), Token));
    }

    [Fact]
    public async Task ARefusalWhileTheFirstIsWrittenWaitsAndGoesWhenTheChainDidNotTakeTheFirst()
    {
        var minute = new RefusalMinute();
        _ = await minute.AdmitsAsync(1, Route, AccessRefusal.NotReached, Start, Token);
        var second = minute.AdmitsAsync(1, Route, AccessRefusal.NotReached, Start.AddSeconds(1), Token);
        var decidedBeforeTheFirst = second.IsCompleted;

        minute.Settle(1, Route, AccessRefusal.NotReached, Start, taken: false);

        Assert.Equal((false, true), (decidedBeforeTheFirst, await second));
    }

    [Fact]
    public async Task ARefusalWhileTheFirstIsWrittenWaitsAndStaysOutWhenTheChainTookTheFirst()
    {
        var minute = new RefusalMinute();
        _ = await minute.AdmitsAsync(1, Route, AccessRefusal.NotReached, Start, Token);
        var second = minute.AdmitsAsync(1, Route, AccessRefusal.NotReached, Start.AddSeconds(1), Token);
        var decidedBeforeTheFirst = second.IsCompleted;

        minute.Settle(1, Route, AccessRefusal.NotReached, Start, taken: true);

        Assert.Equal((false, false), (decidedBeforeTheFirst, await second));
    }

    [Fact]
    public async Task OfTwoRefusalsWaitingOnAFirstNotTakenOnlyOneGoes()
    {
        var minute = new RefusalMinute();
        _ = await minute.AdmitsAsync(1, Route, AccessRefusal.NotReached, Start, Token);
        var second = minute.AdmitsAsync(1, Route, AccessRefusal.NotReached, Start.AddSeconds(1), Token);
        var third = minute.AdmitsAsync(1, Route, AccessRefusal.NotReached, Start.AddSeconds(2), Token);

        minute.Settle(1, Route, AccessRefusal.NotReached, Start, taken: false);
        _ = await Task.WhenAny(second, third);
        minute.Settle(1, Route, AccessRefusal.NotReached, Start.AddSeconds(1), taken: true);
        minute.Settle(1, Route, AccessRefusal.NotReached, Start.AddSeconds(2), taken: true);

        Assert.Equal([false, true], (await Task.WhenAll(second, third)).Order());
    }

    [Fact]
    public async Task SettlingAnOlderMinuteKeepsTheOneAdmittedAfterIt()
    {
        var minute = new RefusalMinute();
        _ = await minute.AdmitsAsync(1, Route, AccessRefusal.NotReached, Start, Token);
        minute.Settle(1, Route, AccessRefusal.NotReached, Start, taken: true);
        _ = await minute.AdmitsAsync(1, Route, AccessRefusal.NotReached, Start.AddMinutes(1), Token);
        minute.Settle(1, Route, AccessRefusal.NotReached, Start.AddMinutes(1), taken: true);

        minute.Settle(1, Route, AccessRefusal.NotReached, Start, taken: false);

        Assert.False(await minute.AdmitsAsync(1, Route, AccessRefusal.NotReached, Start.AddMinutes(1).AddSeconds(1), Token));
    }

    [Fact]
    public async Task ARefusalThatGivesUpWaitingStaysOutAndLeavesTheMinuteToTheNext()
    {
        var minute = new RefusalMinute();
        _ = await minute.AdmitsAsync(1, Route, AccessRefusal.NotReached, Start, Token);
        using var deadline = new CancellationTokenSource();
        var second = minute.AdmitsAsync(1, Route, AccessRefusal.NotReached, Start.AddSeconds(1), deadline.Token);
        var decidedBeforeTheDeadline = second.IsCompleted;

        await deadline.CancelAsync();
        var gaveUp = await second;
        minute.Settle(1, Route, AccessRefusal.NotReached, Start, taken: false);

        Assert.Equal((false, false, true), (decidedBeforeTheDeadline, gaveUp, await minute.AdmitsAsync(1, Route, AccessRefusal.NotReached, Start.AddSeconds(2), Token)));
    }
}
