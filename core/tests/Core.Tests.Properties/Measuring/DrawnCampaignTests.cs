using System.Globalization;
using Core.Tests.Support.Harness;
using CsCheck;

namespace Core.Tests.Properties.Measuring;

/// <summary>What the drawn campaigns are made of comes from the whole of each range, and not mostly from its ends: how often something happens among them says something only then.</summary>
public sealed class DrawnCampaignTests
{
    private const int Campaigns = 600;

    [Fact]
    [Trait("Kind", "Property")]
    public void ReadingsVisitsAndDivergencesComeFromTheWholeOfTheirRanges()
    {
        var drawn = DrawnOnce(DrawnCampaign.Drawn);

        ComesFromTheWhole(0, 1, drawn.SelectMany(campaign => campaign.Items).Select(item => item.First));
        ComesFromTheWhole(0.15, 1.6, drawn.SelectMany(campaign => campaign.Visits.Select(visit => visit.Moment).Distinct()));
        Assert.Distinct(drawn.Select(campaign => campaign.Diverging));
        ComesFromTheWhole(0.03, 0.35, drawn.Select(campaign => campaign.Items.Where(item => item.Kind.OfTwo).ToArray()).Where(pairs => pairs.Length >= 100).Select(pairs => pairs.Average(item => item.Kind.Diverged ? 1d : 0)));
    }

    [Fact]
    [Trait("Kind", "Property")]
    public void LastMeasurementAndItsOpinionComeFromTheWholeOfTheirRanges()
    {
        var closed = DrawnOnce(DrawnCampaign.Closing).Select(campaign => (campaign, Last: campaign.Visits.Last(visit => visit.Screen is Visited.Agreement).Moment)).ToArray();

        ComesFromTheWhole(0, 0.3, closed.Select(one => one.Last - one.campaign.Closed));
        ComesFromTheWhole(0, 0.3, closed.Select(one => one.campaign.Visits.First(visit => visit.Screen is Visited.Opinion && visit.Moment >= one.Last).Moment - one.Last));
    }

    [Fact]
    [Trait("Kind", "Property")]
    public void CampaignWrittenAsDataIsReadBackTheSame() => PropertyRunner.FromProcess().Check(DrawnCampaign.Closing, campaign =>
    {
        var written = WrittenCampaign.Of(campaign);
        var parts = written.Split('"');

        var read = WrittenCampaign.Read(double.Parse(parts[0].TrimEnd(',', ' '), CultureInfo.InvariantCulture), parts[1], parts[3]);

        Assert.Equal(written, WrittenCampaign.Of(read));
        Assert.Equal(campaign.EveryoneTwice, read.EveryoneTwice);
        Assert.All(campaign.Visits, visit => Assert.Equal(StandingsAt(campaign, visit.Moment), StandingsAt(read, visit.Moment)));
    });

    private static IEnumerable<string> StandingsAt(DrawnCampaign campaign, double moment) => campaign.At(moment).Select(item => item.ToString()).Order(StringComparer.Ordinal);

    private static DrawnCampaign[] DrawnOnce(Gen<DrawnCampaign> campaigns)
    {
        DrawnCampaign[] drawn = [];
        campaigns.Array[Campaigns].Sample(all => { drawn = all; }, iter: 1, seed: "4in1-zkWr4i6", threads: 1);
        return drawn;
    }

    // Of ten parts of the range, none has less than half or more than twice its share.
    private static void ComesFromTheWhole(double from, double to, IEnumerable<double> values)
    {
        int[] parts = [.. values.Select(value => Math.Clamp((int)((value - from) / (to - from) * 10), 0, 9))];

        Assert.All(Enumerable.Range(0, 10), part => Assert.InRange(parts.Count(one => one == part) / (double)parts.Length, 0.05, 0.2));
    }
}
