using Core.Ingestion.Contracts.Measuring;
using Core.Ingestion.Measuring;
using Core.Tests.Support.Harness;
using CsCheck;

namespace Core.Tests.Properties.Measuring;

/// <summary>
/// What holds for the counts of the progress over any sequence of readings (decisions 0080 and 0088): a part published never moves by less than the limit, the domain is the sum of what the
/// batches published, and a total known from elsewhere less the parts shown never gives back a count that hides.
/// </summary>
public sealed class HiddenCountPropertyTests
{
    private const int Width = 3;

    // A limit, and up to three batches read up to eight times, each reading three counts of up to twenty items.
    private static readonly Gen<(int Limit, long[][][] Readings)> Sequences =
        from limit in Gen.Int[1, 6]
        from batches in Gen.Int[1, 3]
        from readings in Gen.Long[0, 20].Array[Width].Array[batches].Array[2, 8]
        select (limit, readings);

    // A limit, and the counts of up to three batches of up to four parts, the domain at least the limit, as a campaign that tells how many items it has.
    private static readonly Gen<(int Limit, long[][] Batches)> Known =
        from limit in Gen.Int[1, 8]
        from width in Gen.Int[2, 4]
        from batches in Gen.Long[0, 30].Array[width].Array[1, 3]
        where batches.Sum(batch => batch.Sum()) >= limit
        select (limit, batches);

    [Fact]
    [Trait("Kind", "Property")]
    public void SuccessiveReadingsNeverGiveBackAHiddenCount() =>
        PropertyRunner.FromProcess().Check(Sequences, sequence =>
        {
            var (limit, readings) = sequence;
            var published = new long[readings[0].Length][];
            foreach (var reading in readings)
            {
                var before = published.Select(batch => batch?.ToArray()).ToArray();
                for (var batch = 0; batch < reading.Length; batch++)
                {
                    if (SuccessiveCountsRule.Publishes(published[batch], reading[batch], limit))
                    {
                        published[batch] = reading[batch];
                    }
                }

                var changes = before.Zip(published, (was, now) => was is null ? [] : was.Zip(now, (part, then) => Math.Abs(then - part))).SelectMany(change => change);
                Assert.All(changes, change => Assert.True(change == 0 || change >= limit, $"a part moved by {change}, below the limit {limit}"));
                var domain = SmallSliceRule.OfBatches(published, Width, limit);
                Assert.All(Enumerable.Range(0, Width), part => Assert.True(domain.Parts[part] is null || domain.Parts[part] == published.Sum(batch => batch[part])));
            }
        });

    [Fact]
    [Trait("Kind", "Property")]
    public void CampaignTotalNeverGivesBackAHiddenCount() =>
        PropertyRunner.FromProcess().Check(Known, known =>
        {
            var (limit, batches) = known;
            var width = batches[0].Length;
            var sums = Enumerable.Range(0, width).Select(part => batches.Sum(batch => batch[part])).ToArray();
            foreach (var (parts, cut) in batches.Select(batch => (batch, SmallSliceRule.WithTotalKnown(batch, limit))).Append((sums, SmallSliceRule.OfBatches(batches, width, limit))))
            {
                var hidden = parts.Sum() - cut.Parts.Sum(part => part ?? 0);
                Assert.True(hidden == 0 || hidden >= limit || parts.Sum() < limit, $"the total less the parts shown gives back {hidden}, below the limit {limit}");
                Assert.All(cut.Parts, part => Assert.True(part is null or 0 || part >= limit, $"a part of {part} shows, below the limit {limit}"));
            }
        });
}
