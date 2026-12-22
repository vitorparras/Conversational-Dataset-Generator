using Core.Ingestion.Contracts.Measuring;

namespace Core.Tests.Properties.Measuring;

/// <summary>A drawn campaign as its screens tell it, visit after visit: the progress publishes and says what it tells, the agreement measures and says what it tells beside it.</summary>
internal sealed class WatchedCampaign(DrawnCampaign campaign, int limit)
{
    private readonly SmallGroups _groups = new(campaign.EveryoneTwice, limit);
    private readonly List<(double Moment, ToldCampaign Told)> _readings = [];
    private readonly List<(double Moment, MeasuredCounts Whole, CampaignScreen? Shown)> _measurements = [];

    /// <summary>After each visit, the numbers of the two last readings of the progress and of the two last measurements shown.</summary>
    internal IEnumerable<IReadOnlyList<ToldNumber>> Visits()
    {
        foreach (var (moment, measures) in campaign.Visits)
        {
            if (measures)
            {
                Measure(moment, campaign.At(moment));
            }
            else
            {
                Read(moment, campaign.At(moment));
            }

            yield return [.. _readings.TakeLast(2).SelectMany(Numbers), .. Shown().SelectMany(one => Numbers(one.Moment, one.Shown!.Measured!))];
        }
    }

    private static IEnumerable<ToldNumber> Numbers((double Moment, ToldCampaign Told) reading)
    {
        var (moment, told) = reading;
        return new (string Name, CampaignNumbers Number, Func<Standing, bool> Counts, long Told)[]
        {
            ("decided", CampaignNumbers.Decided, item => item.Decided, told.Decided),
            ("waiting", CampaignNumbers.Waiting, item => item.Waiting, told.Waiting),
            ("read twice", CampaignNumbers.Twice, item => item.Twice, told.Twice),
            ("rest", CampaignNumbers.Rest, item => !item.Decided && !item.Waiting, told.Rest),
            ("items", CampaignNumbers.Items, _ => true, told.Items),
        }.Where(one => told.Told.HasFlag(one.Number)).Select(one => new ToldNumber(one.Name, moment, one.Counts, one.Told, one.Number is CampaignNumbers.Items));
    }

    private static IEnumerable<ToldNumber> Numbers(double moment, MeasuredCounts measured) =>
        new (string Name, Func<Standing, bool> Counts, long? Told)[]
        {
            ("measured", item => item.Measured, measured.Items),
            ("diverged", item => item.Measured && item.Diverged, measured.Diverged),
            ("of one reading", item => item.Single, measured.SingleReading),
            ("undecided", item => item.LeftUndecided, measured.Undecided),
            ("repeated", item => item.StoodFor, measured.Replicated),
        }.Where(one => one.Told is not null).Select(one => new ToldNumber(one.Name, moment, one.Counts, one.Told!.Value, true));

    private static bool Moves(long count, long? before, int limit) => before is { } other && count != other && Math.Abs(count - other) < limit;

    private IEnumerable<(double Moment, MeasuredCounts Whole, CampaignScreen? Shown)> Shown() => _measurements.Where(one => one.Shown is not null).TakeLast(2);

    private void Read(double moment, IReadOnlyList<Standing> items)
    {
        var now = StateOf(items);
        var last = _readings.Count > 0 ? _readings[^1].Told : null;
        if (last is null || SuccessiveCountsRule.Publishes(PartsOf(last), PartsOf(now), limit))
        {
            _readings.Add((moment, now with { Told = ProgressCut.Of(now, last, [.. Shown().Select(one => one.Shown!)], _groups) }));
        }
    }

    private void Measure(double moment, IReadOnlyList<Standing> items)
    {
        long Count(Func<Standing, bool> counts) => items.Count(counts);
        var whole = new MeasuredCounts(Count(item => item.Measured), Count(item => item.Measured && item.Diverged), Count(item => item.Single), Count(item => item.LeftUndecided), Count(item => item.StoodFor), false);
        if (_measurements.Count > 0 && Moves(whole.Items, _measurements[^1].Whole.Items, limit))
        {
            return;
        }

        var told = whole.Items > 0 && whole.Items < limit ? null : MeasurementCut.Of(new CampaignScreen(StateOf(items), CutBefore(whole)), [.. _readings.TakeLast(2).Select(one => new CampaignScreen(one.Told)), .. Shown().TakeLast(1).Select(one => one.Shown!)], _groups);
        _measurements.Add((moment, whole, told is null ? null : new CampaignScreen(StateOf(items), told)));
    }

    // What the agreement hides by itself: a count too small, or that moved too little since any measurement of before; the undecided and the repeated go together.
    private MeasuredCounts CutBefore(MeasuredCounts whole)
    {
        bool Hides(Func<MeasuredCounts, long> count) => (count(whole) > 0 && count(whole) < limit) || _measurements.Exists(before => Moves(count(whole), count(before.Whole), limit));
        var apart = Hides(one => one.Undecided!.Value) || Hides(one => one.Replicated!.Value);
        return whole with
        {
            SingleReading = Hides(one => one.SingleReading!.Value) ? null : whole.SingleReading,
            Undecided = apart ? null : whole.Undecided,
            Replicated = apart ? null : whole.Replicated,
        };
    }

    private static ToldCampaign StateOf(IReadOnlyList<Standing> items) => new(items.Count(item => item.Decided), items.Count(item => item.Waiting), items.Count(item => item.Twice), items.Count);

    private static IReadOnlyList<long> PartsOf(ToldCampaign campaign) => CampaignParts.Of(campaign.Decided, campaign.Waiting, campaign.Twice, campaign.Items);
}
