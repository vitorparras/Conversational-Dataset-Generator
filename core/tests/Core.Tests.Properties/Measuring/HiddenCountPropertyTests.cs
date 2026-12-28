using Core.Ingestion.Contracts.Measuring;
using Core.Tests.Support.Harness;
using CsCheck;

namespace Core.Tests.Properties.Measuring;

/// <summary>
/// What holds for the counts of the progress over any sequence of readings (decision 0088): a part published never moves by less than the limit, and no count of the
/// campaign shown, its total among them, does.
/// </summary>
public sealed class HiddenCountPropertyTests
{
    // A limit, and three counts of up to twenty items read up to eight times.
    private static readonly Gen<(int Limit, long[][] Readings)> Sequences =
        from limit in Gen.Int[1, 6]
        from readings in Gen.Long[0, 20].Array[3].Array[2, 8]
        select (limit, readings);

    // A limit, and up to eight readings of a campaign of up to forty items, which items leave as they are emptied.
    private static readonly Gen<(int Limit, (long Decided, long Waiting, long Twice, long Items)[] Readings)> Campaigns =
        from limit in Gen.Int[1, 6]
        from readings in (from items in Gen.Long[0, 40]
                          from decided in Gen.Long[0, items]
                          from waiting in Gen.Long[0, items - decided]
                          from twice in Gen.Long[0, items]
                          select (decided, waiting, twice, items)).Array[2, 8]
        select (limit, readings);

    [Fact]
    [Trait("Kind", "Property")]
    public void SuccessiveReadingsNeverGiveBackAHiddenCount() =>
        PropertyRunner.FromProcess().Check(Sequences, sequence =>
        {
            var (limit, readings) = sequence;
            long[]? published = null;
            foreach (var reading in readings)
            {
                if (!SuccessiveCountsRule.Publishes(published, reading, limit))
                {
                    continue;
                }

                var changes = (published ?? reading).Zip(reading, (was, now) => Math.Abs(now - was));
                Assert.All(changes, change => Assert.True(change == 0 || change >= limit, $"a part moved by {change}, below the limit {limit}"));
                published = reading;
            }
        });

    [Fact]
    [Trait("Kind", "Property")]
    public void CampaignCountsShownNeverMoveByLessThanTheLimit() =>
        PropertyRunner.FromProcess().Check(Campaigns, sequence =>
        {
            var (limit, readings) = sequence;
            long[]? published = null;
            foreach (var (decided, waiting, twice, items) in readings)
            {
                var current = CampaignParts.Of(decided, waiting, twice, items);
                if (!SuccessiveCountsRule.Publishes(published, current, limit))
                {
                    continue;
                }

                // What the screen shows of the campaign: the decided, the waiting, the read twice, and the items they are a share of.
                if (published is not null)
                {
                    long[][] shown = [[published[0], current[0]], [published[1], current[1]], [published[3], current[3]], [published[5], current[5]]];
                    Assert.All(shown, pair => Assert.True(pair[0] == pair[1] || Math.Abs(pair[1] - pair[0]) >= limit, $"a count shown moved from {pair[0]} to {pair[1]}, below the limit {limit}"));
                }

                published = current;
            }
        });
}
