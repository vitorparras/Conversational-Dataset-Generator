using Core.Agreement;
using Core.Host.Campaigning;
using Core.Ingestion.Contracts.Measuring;
using Core.Persistence.Content.Opinions;

namespace Core.Tests.Properties.Measuring;

/// <summary>A drawn campaign as its screens tell it, visit after visit: the progress publishes and says what it tells, the agreement measures and says what it tells beside it, and the opinion is given by the rule of production.</summary>
internal sealed class WatchedCampaign(DrawnCampaign campaign, int limit)
{
    private readonly SmallGroups _groups = new(campaign.EveryoneTwice, limit);
    private readonly List<(double Moment, ToldCampaign Told)> _readings = [];
    private readonly List<(double Moment, MeasuredCounts Whole, CampaignScreen? Shown)> _measurements = [];
    private readonly List<(double Moment, KeptOpinion Kept)> _opinions = [];

    /// <summary>After each visit, the numbers of the two last of each screen: readings of the progress, measurements shown and opinions.</summary>
    internal IEnumerable<IReadOnlyList<ToldNumber>> Visits()
    {
        foreach (var (moment, screen) in campaign.Visits)
        {
            switch (screen)
            {
                case Visited.Agreement:
                    Measure(moment, campaign.At(moment));
                    break;
                case Visited.Opinion:
                    Judge(moment, campaign.At(moment));
                    break;
                default:
                    Read(moment, campaign.At(moment), giving: null);
                    break;
            }

            yield return
            [
                .. _readings.TakeLast(2).SelectMany(Numbers).Concat(Shown().SelectMany(one => Numbers(one.Moment, one.Shown!.Measured!)))
                    .Concat(Enumerable.Range(0, _opinions.Count).TakeLast(2).SelectMany(NumbersOfOpinion)),
            ];
        }
    }

    private static IEnumerable<ToldNumber> Numbers((double Moment, ToldCampaign Told) reading)
    {
        var (moment, told) = reading;
        return new (string Name, CampaignNumbers Number, Func<Standing, bool> Counts, long Told)[]
        {
            ("decided", CampaignNumbers.Decided, item => item.Decided, told.Decided),
            ("waiting", CampaignNumbers.Waiting, item => item.Waiting, told.Waiting),
            ("read twice", CampaignNumbers.Twice, item => !item.Gone && item.Twice, told.Twice),
            ("rest", CampaignNumbers.Rest, item => !item.Gone && !item.Decided && !item.Waiting, told.Rest),
            ("items", CampaignNumbers.Items, item => !item.Gone, told.Items),
        }.Where(one => told.Told.HasFlag(one.Number)).Select(one => new ToldNumber(one.Name, moment, one.Counts, one.Told, Weighed: false) { AfterFall = told.SaysFell });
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

    private IEnumerable<ToldNumber> NumbersOfOpinion(int at)
    {
        List<Readiness> given = [.. _opinions.Take(at + 1).Select(one => Readiness.Parse(one.Kept.Text))];
        var opinion = given[^1];
        var old = at < campaign.OldOpinions;
        bool LeavesOut(Standing item) => item.LeftOut && !(old && item.OnceResolved);
        var shown = ReadinessDisclosure.Of([.. given.Select(one => one.Counts)], limit);
        var reasons = shown.Excluded.ToDictionary();
        return
        [
            .. new (string Name, Func<Standing, bool> Counts, long? Told)[]
            {
                ("opinion missing", item => !item.Gone && (item.Stage == 0 || item.Waiting), opinion.EveryReading ? 0 : shown.Missing),
                ("opinion open", item => item.Open, opinion.NoneOpen ? 0 : shown.Open),
                ("opinion resolved", item => item is { Stage: 3, Gone: false } && !LeavesOut(item), opinion.IsReady ? shown.Resolved : null),
                ("opinion items", item => !item.Gone && !LeavesOut(item), opinion.IsReady ? shown.Items : null),
                (ToldNumber.Emptied, item => item.Gone, reasons.GetValueOrDefault(ReadinessItem.Emptied)),
                ("opinion left out", LeavesOut, shown.ExcludedInAll - (reasons.GetValueOrDefault(ReadinessItem.Emptied) ?? 0)),
            }.Concat(Enumerable.Range(1, Standing.Reasons).Select(reason =>
                (Name: $"opinion reason {reason}", Counts: (Func<Standing, bool>)(item => LeavesOut(item) && item.Reason == reason), Told: reasons.TryGetValue(CodeOf(reason), out var told) ? told : (long?)0)))
                .Where(one => one.Told is not null).Select(one => new ToldNumber(one.Name, _opinions[at].Moment, one.Counts, one.Told!.Value, false)
                {
                    IsYes = (one.Name == "opinion missing" && opinion.EveryReading) || (one.Name == "opinion open" && opinion.NoneOpen),
                }),
        ];
    }

    private static string CodeOf(int reason) => $"{ReadinessItem.OfTheTaxonomy}zqx-{reason}";

    private static bool Moves(long count, long? before, int limit) => before is { } other && count != other && Math.Abs(count - other) < limit;

    private IEnumerable<(double Moment, MeasuredCounts Whole, CampaignScreen? Shown)> Shown() => _measurements.Where(one => one.Shown is not null).TakeLast(2);

    private IEnumerable<CampaignScreen> Readings() => _readings.TakeLast(2).Select(one => new CampaignScreen(one.Told));

    /// <summary>What the opinions told, with the one being given.</summary>
    private IEnumerable<CampaignScreen> Opinions(params KeptOpinion[] giving) => CampaignOpinion.Telling([.. _opinions.Select(one => one.Kept), .. giving], limit);

    private void Read(double moment, IReadOnlyList<Standing> items, Func<ToldCampaign, KeptOpinion>? giving)
    {
        var now = StateOf(items).After([.. _readings.TakeLast(2).Reverse().Select(one => one.Told)]);
        var last = _readings.Count > 0 ? _readings[^1].Told : null;
        if (last is null || SuccessiveCountsRule.Publishes(PartsOf(last), PartsOf(now), limit))
        {
            _readings.Add((moment, now with { Told = ProgressCut.Of(now, last, [.. Shown().Select(one => one.Shown!), .. Opinions(giving is null ? [] : [giving(now)])], _groups) }));
        }
    }

    private void Measure(double moment, IReadOnlyList<Standing> items)
    {
        long Count(Func<Standing, bool> counts) => items.Count(counts);
        var whole = new MeasuredCounts(Count(item => item.Measured), Count(item => item.Measured && item.Diverged), Count(item => item.Single), Count(item => item.LeftUndecided), Count(item => item.StoodFor), false);
        if (moment < campaign.Closed && _measurements.Count > 0 && Moves(whole.Items, _measurements[^1].Whole.Items, limit))
        {
            return;
        }

        var told = whole.Items > 0 && whole.Items < limit ? null : MeasurementCut.Of(new CampaignScreen(StateOf(items), CutBefore(whole)), [.. Shown().TakeLast(1).Select(one => one.Shown!), .. Readings(), .. Opinions()], _groups);
        _measurements.Add((moment, whole, told is null ? null : new CampaignScreen(StateOf(items), told)));
    }

    /// <summary>Gives the opinion, the progress told again first as production does.</summary>
    private void Judge(double moment, IReadOnlyList<Standing> items)
    {
        var standing = new CampaignStanding(Closed: true, [.. items.Select((item, at) => ItemOf(item, at, old: _opinions.Count < campaign.OldOpinions))], _measurements.Count > 0 && items.Zip(campaign.At(_measurements[^1].Moment)).All(pair => Math.Min(pair.First.Stage, 2) == Math.Min(pair.Second.Stage, 2)))
        {
            Given = [.. _opinions.Select(one => one.Kept)],
            EveryoneTwice = campaign.EveryoneTwice,
            Limit = limit,
        };
        var old = _opinions.Count < campaign.OldOpinions;
        KeptOpinion Giving(CampaignStanding on) => new(old ? Unmarked(CampaignOpinion.Judge(on)) : CampaignOpinion.Judge(on), string.Empty, default);
        Read(moment, items, now => Giving(standing with { Told = now }));
        var told = _readings[^1].Told;
        var opinion = Giving(standing with { Told = told, ReadTwice = told.Shown(CampaignNumbers.Twice, told.Twice), Others = [.. Readings(), .. Shown().Select(one => one.Shown!), .. Opinions()] });
        _opinions.Add((moment, opinion));
    }

    /// <summary>An opinion as it was kept before it said where it counts the items whose resolution chose a reading that did not decide.</summary>
    private static string Unmarked(string text)
    {
        var given = Readiness.Parse(text);
        return (given with { Counts = given.Counts with { LeavesChosenOut = false } }).ToText();
    }

    private static StandingItem ItemOf(Standing item, int at, bool old) => new(at, item.OfTwo ? 2 : 1, Math.Min(item.Stage, 2))
    {
        Emptied = item.Gone,
        Diverged = item.Twice && item.Diverged,
        Chosen = item.Stage == 3 ? item.Reason == 0 || (old && item.OnceResolved) : null,
        Decided = item.Diverged || item.Reason == 0,
        Reasons = item.Reason == 0 ? [] : [$"zqx-{item.Reason}"],
    };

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

    private static ToldCampaign StateOf(IReadOnlyList<Standing> items) => new(items.Count(item => item.Decided), items.Count(item => item.Waiting), items.Count(item => !item.Gone && item.Twice), items.Count(item => !item.Gone));

    private static long[] PartsOf(ToldCampaign campaign) => CampaignParts.Of(campaign.Decided, campaign.Waiting, campaign.Twice, campaign.Items);
}
