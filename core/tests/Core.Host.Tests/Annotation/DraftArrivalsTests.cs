using System.Globalization;
using Core.Host.Marking;

namespace Core.Host.Tests.Annotation;

/// <summary>The wait of a page loaded again for the last sending of the one before it.</summary>
public sealed class DraftArrivalsTests
{
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(50);

    private static readonly DraftOrder.Place Last = new("zqx-pagina", 3);

    private readonly DraftArrivals arrivals = new();

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task SendingThatArrivedIsNotWaitedFor(long number)
    {
        arrivals.Add(Last with { Number = number });
        arrivals.Add(Last with { Number = 1 });

        Assert.True(await arrivals.WaitAsync(Last, TimeSpan.Zero, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void PageThatSentLongestAgoIsForgottenBeyondTheLimit()
    {
        arrivals.Add(Last);
        foreach (var page in Enumerable.Range(0, RecentPages<string, long>.Limit))
        {
            arrivals.Add(new(string.Create(CultureInfo.InvariantCulture, $"zqx-mais-{page}"), 1));
        }

        Assert.False(arrivals.Has(Last));
        Assert.True(arrivals.Has(new("zqx-mais-0", 1)));
    }

    [Fact]
    public async Task SendingThatArrivesMeanwhileEndsTheWaitAndAnotherDoesNot()
    {
        var waited = arrivals.WaitAsync(Last, Long, TestContext.Current.CancellationToken);

        arrivals.Add(Last with { Number = 2 });
        arrivals.Add(new("zqx-outra", 9));
        Assert.False(arrivals.Has(Last));
        Assert.False(waited.IsCompleted);
        arrivals.Add(Last);

        Assert.True(await waited);
    }

    [Fact]
    public void OnlyALaterSendingOfThePageIsAfterTheOneGiven()
    {
        arrivals.Add(Last);
        arrivals.Add(new("zqx-outra", 9));

        Assert.True(arrivals.HasAfter(Last with { Number = 2 }));
        Assert.False(arrivals.HasAfter(Last));
        Assert.False(arrivals.HasAfter(new("zqx-nova", 1)));
    }

    [Fact]
    public async Task WaitEndsAtTheLimitWithoutTheSending() => Assert.False(await arrivals.WaitAsync(Last, Short, TestContext.Current.CancellationToken));

    [Fact]
    public async Task WaitThePageGaveUpIsCancelled()
    {
        using var left = new CancellationTokenSource();
        var waited = arrivals.WaitAsync(Last, Long, left.Token);

        await left.CancelAsync();

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waited);
    }
}
