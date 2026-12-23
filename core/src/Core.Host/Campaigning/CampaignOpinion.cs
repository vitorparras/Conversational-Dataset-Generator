using Core.Agreement;
using Core.Ingestion.Contracts.Measuring;
using Core.Persistence.Content.Opinions;

namespace Core.Host.Campaigning;

/// <summary>The rule of the opinion over what is recorded of a campaign.</summary>
internal static class CampaignOpinion
{
    private const CampaignNumbers OfTheOpinion = CampaignNumbers.Missing | CampaignNumbers.Open | CampaignNumbers.Resolved | CampaignNumbers.Kept | CampaignNumbers.LeftOut;

    /// <inheritdoc cref="OpinionJudging" />
    internal static string Judge(CampaignStanding standing)
    {
        var given = ReadinessRule.Of(new ReadinessFacts(standing.Closed, [.. standing.Items.Select(Of)], standing.Measured)
        {
            Told = standing.Told is { } told ? new ToldProgress(told.Decided, told.Waiting, told.Items) : null,
            ReadTwice = standing.ReadTwice,
        });
        return (given with { Counts = given.Counts with { Held = Held([.. standing.Given.Select(one => Readiness.Parse(one.Text)), given], standing) } }).ToText();
    }

    /// <summary>What the last two opinions told of the campaign, the last one last; one kept before it said where the campaign was tells nothing to weigh.</summary>
    /// <param name="given">Every opinion of the campaign, the last one last.</param>
    /// <param name="limit">The limit of the small slice of the domain.</param>
    internal static IEnumerable<CampaignScreen> Telling(IReadOnlyList<KeptOpinion> given, int limit) => Telling([.. given.Select(one => Readiness.Parse(one.Text))], limit);

    // shortcut: the two last ones, since the ways an item may go grow with each moment; weigh more when a sum over an older one is found.
    private static IEnumerable<CampaignScreen> Telling(List<Readiness> read, int limit, string? reason = null) =>
        Enumerable.Range(1, read.Count).TakeLast(2).Select(upTo => ToldBy(read[..upTo], limit, reason)).OfType<ToldCampaign>().Select(at => new CampaignScreen(at));

    /// <summary>How far the last opinion holds its counts back: the ones left out are weighed all together and then each reason alone, since one may be told while another is hidden.</summary>
    private static int Held(List<Readiness> given, CampaignStanding standing)
    {
        if (standing.Others is not { } others)
        {
            return OpinionCut.Most;
        }

        // shortcut: only the opinion weighs a reason alone, the progress and the agreement told after it weigh the total; weigh each there too when a sum over one is found.
        CampaignScreen[] apart = [.. others.Where(other => (other.At.Told & OfTheOpinion) is CampaignNumbers.None)];
        var ofOneReason = new SmallGroups(standing.EveryoneTwice, standing.Limit) { OfOneReason = true };
        var reasons = given.SelectMany(one => one.Counts.Excluded.Keys).Where(reason => reason != ReadinessItem.Emptied).Distinct();
        return reasons.Select(reason => OpinionCut.Of(ToldBy(given, standing.Limit, reason)!, [.. apart, .. Telling(given[..^1], standing.Limit, reason)], ofOneReason))
            .Append(OpinionCut.Of(ToldBy(given, standing.Limit)!, others, new SmallGroups(standing.EveryoneTwice, standing.Limit))).Max();
    }

    /// <summary>Where the campaign was at the last opinion given, and which counts its screen tells; none when it did not keep it. Of one reason alone, the ones left out are the ones of that reason.</summary>
    private static ToldCampaign? ToldBy(List<Readiness> given, int limit, string? reason = null)
    {
        var last = given[^1];
        var counts = last.Counts;
        if (counts.Twice is not { } twice)
        {
            return null;
        }

        var shown = ReadinessDisclosure.Of([.. given.Select(one => one.Counts)], limit);
        var decided = counts.Settled + counts.Resolved + counts.Excluded.Where(left => left.Key != ReadinessItem.Emptied).Sum(left => left.Value);

        // The resolved and the items of the set are what all the reasons leave, so they say nothing of one.
        bool IsWeighed(string key) => reason is null ? key != ReadinessItem.Emptied : key == reason;
        (CampaignNumbers Number, bool Told)[] all =
        [
            (CampaignNumbers.Missing, last.EveryReading || shown.Missing is not null),
            (CampaignNumbers.Open, last.NoneOpen || shown.Open is not null),
            (CampaignNumbers.Resolved, reason is null && last.IsReady && shown.Resolved is not null),
            (CampaignNumbers.Kept, reason is null && last.IsReady && shown.Items is not null),
            (CampaignNumbers.LeftOut, shown.Excluded.All(left => !IsWeighed(left.Key) || left.Value is not null)),
        ];
        return new ToldCampaign(decided, counts.Partial, twice, decided + counts.Unread + counts.Partial + counts.Open)
        {
            Told = all.Where(number => number.Told).Aggregate(CampaignNumbers.None, (told, number) => told | number.Number),
            Open = counts.Open,
            Resolved = counts.Resolved,
            LeftOut = counts.Excluded.Where(left => IsWeighed(left.Key)).Sum(left => left.Value),
        };
    }

    /// <summary>The item as the rule places it.</summary>
    internal static ReadinessItem Of(StandingItem item) => new(item.Id, item.Asked)
    {
        IsEmptied = item.Emptied,
        Readers = item.Readers,
        Diverged = item.Diverged,
        Chosen = item.Chosen,
        Decided = item.Decided,
        Reasons = item.Reasons,
    };
}
