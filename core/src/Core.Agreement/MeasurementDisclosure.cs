namespace Core.Agreement;

/// <summary>
/// What may be told of a measurement kept, given the ones before it. A count below the limit of the small slice, or that changed by less than it since any of them, is hidden with its rate, and so
/// is what would give it back. The items measured are told from the limit up, whatever they changed: what is kept is already weighed by them, save the last one of a closed campaign, which
/// is told all the same, without the coefficient, which would say of which categories the few items more are. They are hidden, and the whole measurement with them, when the progress had already told a count of the items read more than once that is a few items away from them: the screen
/// that publishes last hides its number.
/// </summary>
public sealed class MeasurementDisclosure
{
    private const char Between = '\n';
    private const string Tied = "";
    private readonly IReadOnlyList<CampaignMeasurement> measurements;
    private readonly CampaignMeasurement last;
    private readonly int limit;
    private readonly bool exchanged;

    private MeasurementDisclosure(IReadOnlyList<CampaignMeasurement> measurements, int limit)
    {
        (this.measurements, last, this.limit) = (measurements, measurements[^1], limit);

        // The first occurrence of a message, read after the others, takes the place of the one measured: with the base about the same, only the repeated say that it may have happened, and not how often.
        var now = last.All.Observed.Base;
        exchanged = measurements.Select(one => one.All.Observed.Base).Any(before =>
            before.ReplicatedCounting == now.ReplicatedCounting && before.Replicated != now.Replicated && Math.Abs(before.Items - now.Items) < limit);
    }

    /// <summary>The last of the measurements as it may be told; none when its base is hidden, since every result has it.</summary>
    /// <param name="measurements">The measurements of one campaign, from the first to the one told.</param>
    /// <param name="limit">The limit of the small slice of the domain, one at least.</param>
    /// <param name="readTwice">The counts of items read more than once that the progress had told when each of them was made.</param>
    public static ShownMeasurement? Of(IReadOnlyList<CampaignMeasurement> measurements, int limit, params IReadOnlyCollection<int> readTwice)
    {
        ArgumentNullException.ThrowIfNull(measurements);
        ArgumentOutOfRangeException.ThrowIfZero(measurements.Count);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        var disclosure = new MeasurementDisclosure(measurements, limit);
        return OfTheBase(measurements[^1], limit, readTwice) is Concealment.None ? disclosure.Shown(disclosure.Count(one => one.All.Observed.Base.Items)) : null;
    }

    /// <summary>Why the items measured, and every number over them, are hidden, if they are.</summary>
    /// <param name="measurement">The measurement told.</param>
    /// <param name="limit">The limit of the small slice of the domain, one at least.</param>
    /// <param name="readTwice">The counts of items read more than once that the progress had told by then.</param>
    public static Concealment OfTheBase(CampaignMeasurement measurement, int limit, params IReadOnlyCollection<int> readTwice)
    {
        ArgumentNullException.ThrowIfNull(measurement);
        ArgumentNullException.ThrowIfNull(readTwice);
        var whole = new TrackedCount([.. readTwice, measurement.All.Observed.Base.Items], limit);
        return whole switch
        {
            { IsSmall: true } => Concealment.Small,
            { GivesAway: true } => Concealment.Together,
            _ => Concealment.None,
        };
    }

    private ShownMeasurement Shown(TrackedCount whole)
    {
        var observed = last.All.Observed;
        var tied = Count(one => one.All.Observed.Principal.ChosenAgainstTied);
        var pairs = Rows(one => one.All.Kappa.Select(pair => (Key(pair.First.Person, pair.Second.Person), pair.Observed.Items)));

        // The base is told, and every item of it is of a pair or left out of the principal: the ones left out are a row like the pairs.
        var hiddenPairs = whole.Minus(tied).GivesAway ? [Tied, .. pairs.Keys] : HiddenRows.Of(pairs.Append(new(Tied, tied)));
        var categories = Rows(one => (one.Diagnosis?.Categories ?? []).Select(category => (category.Category, category.Items)));

        // The categories add up to the base, the items exchanged and the ones left out of the principal: with these hidden, one category at least is.
        var hiddenCategories = HiddenRows.Of(categories, hiddenPairs.Contains(Tied));
        var (swaps, hidesSwaps) = Swaps(hiddenPairs.Contains(Tied));

        // The progress tells the items read more than once: less the ones measured, they are these two added up.
        var (undecided, replicated) = (Count(one => one.All.Observed.Base.Undecided), Count(one => one.All.Observed.Base.Replicated));
        var hidesLeftOut = undecided.GivesAway || replicated.GivesAway;
        return new ShownMeasurement
        {
            Total = OverAll(observed.Total.Value),
            Partial = OverAll(observed.Partial.Value),
            Alpha = whole.Shown(last.All.Alpha.Overlap.Value),
            Principal = whole.Minus(tied).Shown(observed.Principal.Observed.Value, hiddenPairs.Contains(Tied)),
            Dimensions = [.. last.All.Dimensions.Axes.Select(axis => Dimension(axis, whole))],
            SingleReading = Count(one => one.All.Observed.Base.SingleReading).Shown(null),
            Undecided = undecided.Shown(null, hidesLeftOut),
            Replicated = replicated.Shown(null, hidesLeftOut),
            ChosenAgainstTied = tied.Shown(null, hiddenPairs.Contains(Tied)),
            WithoutAccepted = WithoutAccepted(whole),
            Categories = [.. categories.Select(row => new ShownRow([row.Key], row.Value.Shown(ValueOf(last.Diagnosis?.Categories, row.Key), hiddenCategories.Contains(row.Key))))],
            Swaps = swaps,
            HidesSwaps = hidesSwaps,
            Pairs = [.. last.All.Kappa.Select(pair => Pair(pair, pairs, hiddenPairs))],
            Uses = Uses(whole, hiddenCategories, hiddenPairs),
            Consistency = [.. last.Consistency.Select(Consistency)],
        };
    }

    private ShownResult OverAll(Fraction? value) => new(value, last.All.Observed.Base.Items, Concealment.None);

    private ShownRow Dimension(DimensionAgreement axis, TrackedCount whole)
    {
        var without = Count(one => one.All.Dimensions.Axes.FirstOrDefault(other => other.Axis.Axis == axis.Axis.Axis)?.WithoutValue ?? 0);
        return new ShownRow([axis.Axis.Axis], whole.Minus(without).Shown(axis.Observed.Value, without.GivesAway));
    }

    private IReadOnlyList<ShownResult> WithoutAccepted(TrackedCount whole)
    {
        var (measured, items) = (last.WithoutAccepted, Count(one => one.WithoutAccepted.Observed.Base.Items));
        var hidden = whole.Minus(items).GivesAway;
        return [.. new[] { measured.Observed.Total.Value, measured.Observed.Partial.Value, measured.Alpha.Overlap.Value }.Select(value => items.Shown(value, hidden))];
    }

    // The rates of the categories may give a hidden swap back, so it is not even named. The items not agreed on are the ones exchanged and the ones left out of the principal: with these hidden, one swap at
    // least is, and that there is none is not told either.
    private (IReadOnlyList<ShownRow> Told, bool Hides) Swaps(bool leftOutHidden)
    {
        var swaps = Rows(one => (one.Diagnosis?.Swaps ?? []).Select(swap => (Key(swap.First, swap.Second), swap.Items)));
        var hidden = HiddenRows.Of(swaps, leftOutHidden);
        return ([.. swaps.Where(row => !hidden.Contains(row.Key)).Select(row => new ShownRow(row.Key.Split(Between), row.Value.Shown(null))).OrderByDescending(row => row.Result.Items)], leftOutHidden || hidden.Count > 0);
    }

    private static ShownRow Pair(PairKappa pair, SortedDictionary<string, TrackedCount> pairs, HashSet<string> hidden)
    {
        var key = Key(pair.First.Person, pair.Second.Person);
        var result = pairs[key].Shown(pair.Observed.Value, hidden.Contains(key));
        return new ShownRow([pair.First.Person, pair.Second.Person], result) { BeyondChance = result.Items is null ? null : pair.Value };
    }

    // The people of a category add up to its uses, which its rate gives back, and the categories of a person to what they read: a category is hidden for everybody or for nobody.
    // What a person read, less the pairs told, gives back the hidden one: everything of the people in it is hidden. Of two people only, what each read is the base, already told.
    // Of who read about everything, the total is the base, and a category told tells about how much they used it: no use is hidden while its category is told, unless they all are.
    private IReadOnlyList<ShownRow> Uses(TrackedCount whole, HashSet<string> hiddenCategories, HashSet<string> hiddenPairs)
    {
        List<string> people = [.. measurements.SelectMany(one => one.Diagnosis?.People ?? []).Select(person => person.Person).Distinct().Order(StringComparer.Ordinal)];
        var uses = people.ConvertAll(person => Rows(one => (UsesOf(one, person) ?? []).Select(use => (use.Category, use.Items))));
        var none = Count(_ => 0);
        List<KeyValuePair<string, IReadOnlyList<TrackedCount>>> categories =
        [
            .. uses.SelectMany(person => person.Keys).Distinct().Order(StringComparer.Ordinal)
                .Select(category => new KeyValuePair<string, IReadOnlyList<TrackedCount>>(category, uses.ConvertAll(person => person.GetValueOrDefault(category, none))))
        ];
        var hidden = HiddenRows.Of(categories, hiddenCategories);
        var readAll = people.Exists(person => whole.Minus(Count(one => (UsesOf(one, person) ?? []).Sum(use => use.Items))).Readings.Any(left => left < limit));
        var hiddenPeople = (readAll && !hidden.IsSubsetOf(hiddenCategories), people.Count < 3) switch
        {
            (true, _) => people,
            (_, true) => [],
            _ => people.FindAll(person => hiddenPairs.Any(pair => pair == Tied || pair.Split(Between).Contains(person))),
        };
        return
        [
            .. people.SelectMany((person, column) => categories.Select(row =>
                new ShownRow([person, row.Key], row.Value[column].Shown(ValueOf(UsesOf(last, person), row.Key), hidden.Contains(row.Key) || hiddenPeople.Contains(person)))))
        ];
    }

    // What comes back to a person is never one of the repeated, so no occurrence takes the place of another there.
    private ShownRow Consistency(PersonConsistency person) =>
        new([person.Person], (Count(one => one.Consistency.FirstOrDefault(other => other.Person == person.Person)?.All.Base.Items ?? 0) with { Exchanged = false }).Shown(person.All.Total.Value));

    private static IReadOnlyList<CategoryCompany>? UsesOf(CampaignMeasurement measurement, string person) =>
        measurement.Diagnosis?.People.FirstOrDefault(one => one.Person == person)?.Categories;

    private static Fraction? ValueOf(IReadOnlyList<CategoryCompany>? categories, string category) => categories?.FirstOrDefault(one => one.Category == category)?.Value;

    private static string Key(string first, string second) => first + Between + second;

    private TrackedCount Count(Func<CampaignMeasurement, int> count) => new([.. measurements.Select(count)], limit) { Exchanged = exchanged };

    /// <summary>The rows any of the measurements has, each with its count in all of them.</summary>
    private SortedDictionary<string, TrackedCount> Rows(Func<CampaignMeasurement, IEnumerable<(string Key, int Items)>> rows)
    {
        var tables = measurements.Select(one => rows(one).ToDictionary(row => row.Key, row => row.Items, StringComparer.Ordinal)).ToList();
        return new SortedDictionary<string, TrackedCount>(
            tables.SelectMany(table => table.Keys).Distinct().ToDictionary(key => key, key => new TrackedCount([.. tables.Select(table => table.GetValueOrDefault(key))], limit) { Exchanged = exchanged }),
            StringComparer.Ordinal);
    }
}
