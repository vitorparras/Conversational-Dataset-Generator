namespace Core.Tests.Properties.Measuring;

/// <summary>What is known not to be hidden is told from a leak only when it is all that was found.</summary>
public sealed class ScreensReadTests
{
    private const double Moment = 1;

    // Of the few found, below zero the ones that only say nobody else is among a few already told; then what the screens give back taken together, taken apart, and by a yes.
    [Theory]
    [Trait("Kind", "Property")]
    [InlineData(nameof(PassedOver.StillTheSameFew), new long[] { -2 }, new long[] { 2 }, new long[0], new long[0])]
    [InlineData(nameof(PassedOver.None), new long[] { -2, 1 }, new long[] { 1 }, new long[0], new long[0])]
    [InlineData(nameof(PassedOver.MomentsMixed), new long[] { -2, 1 }, new long[] { -2 }, new long[] { -2 }, new long[0])]
    [InlineData(nameof(PassedOver.None), new long[] { 2 }, new long[0], new long[0], new long[0])]
    [InlineData(nameof(PassedOver.AlreadyByAYes), new long[] { -2, 1 }, new long[0], new long[] { 1 }, new long[] { 1 })]
    [InlineData(nameof(PassedOver.None), new long[] { 1 }, new long[0], new long[] { 1 }, new long[0])]
    [InlineData(nameof(PassedOver.None), new long[] { 1 }, new long[0], new long[] { 1 }, new long[] { 2 })]
    [InlineData(nameof(PassedOver.None), new long[] { 2 }, new long[0], new long[] { 2 }, new long[] { 2 })]
    public void LeakAmongWhatIsKnownIsStillALeak(string kind, long[] found, long[] together, long[] apart, long[] byAYes)
    {
        Queue<long[]> tried = new([together, apart, byAYes]);

        var read = ScreensRead.KindOf(GivenBackOf(found), Told, OpinionAlone, _ => GivenBackOf(tried.Dequeue()));

        Assert.Equal(kind, read.ToString());
    }

    [Fact]
    [Trait("Kind", "Property")]
    public void ProgressReadWithTheOpinionIsTakenApartAsTheOneBefore()
    {
        List<IReadOnlyList<ToldNumber>> tried = [];

        _ = ScreensRead.KindOf(GivenBackOf([1]), Told, OpinionAlone, numbers =>
        {
            tried.Add(numbers);
            return [];
        });

        Assert.Equal([("decided", 0d), ("opinion ready", 1d)], tried[1].Select(number => (number.Name, number.Moment)));
    }

    private static ToldNumber[] Told => [new("opinion ready", Moment, item => item.Decided, 1, Weighed: false), new("decided", Moment, item => item.Decided, 1, Weighed: false)];

    private static DrawnCampaign OpinionAlone => new([], EveryoneTwice: true, [(Moment, Visited.Opinion)]);

    private static GivenBack[] GivenBackOf(long[] told) => [.. told.Select(one => new GivenBack(string.Empty, Math.Abs(one), New: Math.Abs(one), StillTheSameFew: one < 0))];
}
