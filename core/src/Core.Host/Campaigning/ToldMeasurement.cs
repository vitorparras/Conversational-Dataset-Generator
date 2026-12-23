using Core.Agreement;
using Core.Ingestion.Contracts.Measuring;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Content.Opinions;

namespace Core.Host.Campaigning;

/// <summary>A measurement kept and what may be told of it.</summary>
/// <param name="Kept">The measurement, with the base it was made over.</param>
/// <param name="Shown">Its results; none when its base is hidden.</param>
/// <param name="Diagnosed">Whether it says where the divergence sits, which the first ones kept do not.</param>
public sealed record ToldMeasurement(Measurement Kept, ShownMeasurement? Shown, bool Diagnosed)
{
    /// <summary>Why its results are not shown, if they are not.</summary>
    public Concealment Withheld { get; private init; }

    /// <summary>Every measurement of a campaign, the last first, each told given the ones made before it and what the progress and the opinions were telling.</summary>
    /// <param name="kept">The measurements, the last first.</param>
    /// <param name="limit">The limit of the small slice of the domain.</param>
    internal static IReadOnlyList<ToldMeasurement> Of(IReadOnlyList<Measurement> kept, int limit)
    {
        List<CampaignMeasurement> read = [];
        List<ToldMeasurement> told = [];
        foreach (var one in kept.Reverse())
        {
            read.Add(MeasurementText.Parse(one.Results));

            // One that knows what it sits beside is weighed with it whole, where two counts close by coincidence give nothing back.
            int[] readTwice = one.Beside is not null ? [] : [.. told.Select(earlier => earlier.Kept.ReadTwice).Append(one.ReadTwice).OfType<int>()];
            var alone = new ToldMeasurement(one, MeasurementDisclosure.Of(read, limit, readTwice), read[^1].Diagnosis is not null) { Withheld = MeasurementDisclosure.OfTheBase(read[^1], limit, readTwice) };
            told.Add(alone.CutBeside(told.FindLast(earlier => earlier.Shown is not null), limit));
        }

        told.Reverse();
        return told;
    }

    /// <inheritdoc cref="CampaignTelling" />
    internal static IReadOnlyList<CampaignScreen> Telling(IReadOnlyList<Measurement> kept, IReadOnlyList<KeptOpinion> given, ToldCampaign now, int limit) =>
        [.. Of(kept, limit).Reverse().Select(told => told.ScreenAt(told.Kept.Beside?.At ?? now)).OfType<CampaignScreen>().TakeLast(2), .. CampaignOpinion.Telling(given, limit)];

    private static ShownResult Cut(ShownResult shown, long? told) => told is null && shown.Concealment is Concealment.None ? new ShownResult(null, null, Concealment.Together) : shown;

    // One kept before it said where the campaign was has no moment to be weighed at: it hides only by what the progress told of the items read more than once.
    private ToldMeasurement CutBeside(ToldMeasurement? before, int limit)
    {
        if (Kept.Beside is not { } beside || ScreenAt(beside.At) is not { } screen)
        {
            return this;
        }

        var earlier = before?.Kept.Beside is { } its ? before.ScreenAt(its.At) : null;

        // The measurement before comes first: an opinion on the same counts was given after it, and what the opinion says of its moment is not said of the measurement's.
        CampaignScreen[] others = [.. earlier is null ? Array.Empty<CampaignScreen>() : [earlier], .. beside.Others.Select(at => new CampaignScreen(at))];
        if (MeasurementCut.Of(screen, others, new SmallGroups(Kept.EveryoneTwice, limit)) is not { } told)
        {
            return this with { Shown = null, Withheld = Concealment.Together };
        }

        var shown = Shown! with { SingleReading = Cut(Shown.SingleReading, told.SingleReading), Undecided = Cut(Shown.Undecided, told.Undecided), Replicated = Cut(Shown.Replicated, told.Replicated) };
        return this with { Shown = shown };
    }

    /// <summary>The counts it tells of the campaign, or none when it tells nothing. Of one that did not keep how many diverged, the ones whose sets differ, which the total gives.</summary>
    private CampaignScreen? ScreenAt(ToldCampaign at)
    {
        if (Shown?.Total is not { Items: { } items } total)
        {
            return null;
        }

        var diverged = Kept.Beside?.Diverged ?? (total.Value is { } agreed ? items - (int)(agreed.Numerator * items / agreed.Denominator) : 0);
        return new CampaignScreen(at, new MeasuredCounts(items, diverged, Shown.SingleReading.Items, Shown.Undecided.Items, Shown.Replicated.Items, Kept.Base.EveryReplicated));
    }
}
