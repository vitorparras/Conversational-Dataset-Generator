using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Core.Ingestion.Sanitizing;
using static Core.Ingestion.Tests.Sanitizing.Sanitizing;

namespace Core.Ingestion.Tests.Sanitizing;

/// <summary>
/// The removal of identifiers, the replacement of dates and the repair of the encoding read a long run in linear time: a reading eight times as long grows within the ceiling. The growth is read in
/// rounds that put a short and a long reading side by side, so that a load on the runner reaches both ends of the same round; the rule of the rounds is held without a clock.
/// Most short runs have some five thousand characters, enough for a quadratic to pass the ceiling, and no more: every mutant that never ends waits for the time these tests take.
/// What is read faster, or costs more by itself, takes a longer run. The two runs of a hundred addresses with an hour or a date are too short to tell a quadratic.
/// </summary>
[CollectionDefinition(Clock, DisableParallelization = true)]
[Collection(Clock)]
public sealed class IdentifierStepCostTests
{
    /// <summary>The collection of the tests that read time on the clock: it runs alone, after the others, so that no other test takes the processor or collects garbage meanwhile.</summary>
    private const string Clock = "clock readings";

    /// <summary>The ceiling of the growth of a reading eight times as long: 8 when linear, twice that with the cache missed, 64 when quadratic.</summary>
    private const double LinearGrowth = 40;

    /// <summary>The most rounds read before the growth is taken as it stands: a real quadratic is read in all ten before it fails, twice the time of five rounds, the price of a load on the runner not failing the linear.</summary>
    private const int Rounds = 10;

    [Theory]
    [InlineData("\u200B", 50_000, false)]
    [InlineData("1-", 2_500, true)]
    [InlineData("1;", 3_500, false)]
    [InlineData("1 ", 2_500, true)]
    [InlineData("①⓪⓪\n②⓪⓪\n③⓪⓪\n⓪⓪\n", 350, false)]
    public void LongRunOfInvisibleCharactersOrDigitsIsReadInLinearTime(string unit, int length, bool removed)
    {
        var growth = Growth(unit, length, removed);

        Told(growth);
        Assert.InRange(growth, 0, LinearGrowth);
    }

    [Theory]
    [InlineData("", "\u00C3\u00A9", 2_500)]
    [InlineData("\u00C3", "\u0192", 5_000)]
    public void LongRunOfMisreadCharactersIsRepairedInLinearTime(string lead, string unit, int length)
    {
        var (shortRun, longRun) = (lead + string.Concat(Enumerable.Repeat(unit, length)), lead + string.Concat(Enumerable.Repeat(unit, 8 * length)));

        var growth = Growth(() => Repairing(shortRun), () => Repairing(longRun));

        Told(growth);
        Assert.InRange(growth, 0, LinearGrowth);
    }

    [Theory]
    [InlineData("\u200B", 100_000)]
    [InlineData("1/", 2_500)]
    [InlineData("99 ", 2_000)]
    [InlineData("vinte e ", 650)]
    [InlineData("2024 mar ", 600)]
    [InlineData("3mar", 1_500)]
    [InlineData("1/1\u00B2/", 1_000)]
    [InlineData("dois mil e ", 500)]
    [InlineData("mar/99 ", 750)]
    [InlineData("mar de5\u00B2", 650)]
    [InlineData("mar/12 ", 750)]
    [InlineData("12 de ", 850)]
    [InlineData("12/03:", 850)]
    [InlineData("das 05.03 a ", 450)]
    [InlineData("3/24,", 1_000)]
    [InlineData("3 de 2024,", 500)]
    [InlineData("03-24 ", 850)]
    [InlineData("mar 24-", 750)]
    public void LongRunOfPiecesOfDatesIsReadInLinearTime(string unit, int length)
    {
        var (shortRun, longRun) = (Run(unit, length), Run(unit, 8 * length));

        var growth = Growth(() => Dating(shortRun), () => Dating(longRun));

        Told(growth);
        Assert.InRange(growth, 0, LinearGrowth);
    }

    /// <summary>A date is looked for after each address that ends in digits, and one domain may hold any number of labels.</summary>
    [Theory]
    [InlineData("a@b.invalid12/03 ", "", 100)]
    [InlineData("a@b", ".invalid12", 500)]
    [InlineData("a@b.invalid14h30 ", "", 100)]
    [InlineData("a@b", ".invalid12x", 500)]
    [InlineData("a@b.invalid", ".12", 2_000)]
    [InlineData("a@b", ".1c", 1_500)]
    [InlineData("a@b.invalid", "_c.invalid", 500)]
    [InlineData("a@b.invalid", "_", 5_000)]
    [InlineData("a", "@[", 2_500)]
    [InlineData("a@b.invalid", ".xn--c", 850)]
    [InlineData("a@b.invalid", "\u00B7c.invalid", 500)]
    [InlineData("a@b.invalid", "\u3002c", 2_500)]
    [InlineData("a@'", "\u2019a", 2_500)]
    [InlineData("a@b.invalid", "-c", 2_500)]
    [InlineData("a'b@b.invalid/", "", 400)]
    [InlineData("a@b", "'a@b", 1_500)]
    [InlineData("a@'", "&a", 2_500)]
    [InlineData("a@b.invalid", "1", 5_000)]
    [InlineData("a@b.invalid1", "\u200B", 10_000)]
    public void LongRunOfAddressesWithDigitsIsReadInLinearTime(string lead, string unit, int length)
    {
        var (shortRun, longRun) = unit.Length == 0 ? (Run(lead, length), Run(lead, 8 * length)) : (lead + Run(unit, length)[3..], lead + Run(unit, 8 * length)[3..]);

        var growth = Growth(() => Auditing(shortRun), () => Auditing(longRun));

        Told(growth);
        Assert.InRange(growth, 0, LinearGrowth);
    }

    /// <summary>The detectors as the audit of residue runs them, over what the steps leave.</summary>
    [Theory]
    [InlineData("000.000.000-01 , ", 300)]
    [InlineData("a@b.invalid ", 450)]
    [InlineData("a@b.invalid2x ", 400)]
    [InlineData("a@b.2c", 850)]
    [InlineData("a@b_c.invalid,", 400)]
    [InlineData("a@", 2_500)]
    [InlineData("@.", 2_500)]
    [InlineData("3, ", 4_000)]
    [InlineData("12 03 ", 850)]
    [InlineData("\u200B", 50_000)]
    public void LongRunOfResidueIsReadInLinearTime(string unit, int length)
    {
        var (shortRun, longRun) = (Run(unit, length), Run(unit, 8 * length));

        var growth = Growth(() => Auditing(shortRun), () => Auditing(longRun));

        Told(growth);
        Assert.InRange(growth, 0, LinearGrowth);
    }

    [Fact]
    public void QuadraticGrowthFailsAfterTheLastRound()
    {
        // Ten rounds and one reading left over: the count holds the limit of rounds by itself.
        var longs = new Queue<double>(Enumerable.Repeat(640.0, 11));

        var growth = Growth(() => 10, longs.Dequeue);

        Assert.Equal((64.0, 1), (growth, longs.Count));
    }

    [Fact]
    public void ShortReadingsSlowerByLessThanTheCeilingAllowsDoNotPassTheQuadratic()
    {
        var shorts = new Queue<double>([10, 15, 15, 15, .. Enumerable.Repeat(10.0, 3 * (Rounds - 1))]);

        var growth = Growth(shorts.Dequeue, () => 640);

        Assert.Equal((64.0, 0), (growth, shorts.Count));
    }

    [Fact]
    public void GrowthJustAboveTheCeilingAsksForAnotherRound()
    {
        var longs = new Queue<double>([405, 80]);

        var growth = Growth(() => 10, longs.Dequeue);

        Assert.Equal((8.0, 0), (growth, longs.Count));
    }

    [Fact]
    public void LinearGrowthStopsAtTheFirstRoundWithinTheCeiling()
    {
        var longs = new Queue<double>([80, 80]);

        var growth = Growth(() => 10, longs.Dequeue);

        Assert.Equal((8.0, 1), (growth, longs.Count));
    }

    [Fact]
    public void LoadOnTheLongReadingOfEveryRoundButTheLastDoesNotFailTheLinear()
    {
        // Nine rounds loaded: the tenth still reads within the ceiling.
        var longs = new Queue<double>([.. Enumerable.Repeat(900.0, 9), 80, 80]);

        var growth = Growth(() => 10, longs.Dequeue);

        Assert.Equal((8.0, 1), (growth, longs.Count));
    }

    [Fact]
    public void LoadOnTheLongReadingOfEveryRoundFailsTheLinearAfterTheLastRound()
    {
        var longs = new Queue<double>([.. Enumerable.Repeat(900.0, Rounds), 80]);

        var growth = Growth(() => 10, longs.Dequeue);

        Assert.Equal((90.0, 1), (growth, longs.Count));
    }

    [Fact]
    public void GrowthAtTheCeilingStopsAsWithin()
    {
        var longs = new Queue<double>([400, 80]);

        var growth = Growth(() => 10, longs.Dequeue);

        Assert.Equal((40.0, 1), (growth, longs.Count));
    }

    /// <summary>The reading left out is shorter than all, and the shortest of its round is not the first.</summary>
    [Fact]
    public void TheShortestShortReadingOfAllRoundsIsTheOneThatCounts()
    {
        var shorts = new Queue<double>([5, 25, 10, 25, .. Enumerable.Repeat(16.0, 3 * (Rounds - 1))]);

        var growth = Growth(shorts.Dequeue, () => 640);

        Assert.Equal((64.0, 0), (growth, shorts.Count));
    }

    [Fact]
    public void TheShortestLongReadingOfAllRoundsIsTheOneThatCounts()
    {
        var longs = new Queue<double>([500, .. Enumerable.Repeat(900.0, Rounds - 1)]);

        var growth = Growth(() => 10, longs.Dequeue);

        Assert.Equal((50.0, 0), (growth, longs.Count));
    }

    /// <summary>The growth of the removal from a run of the unit as many times as the length to a run eight times as long, each read whole, or under one marker when removed.</summary>
    private static double Growth(string unit, int length, bool removed)
    {
        var (shortRun, longRun) = (Run(unit, length), Run(unit, 8 * length));
        var marker = $"ok [documento]{unit[1..]} fim";
        var (shortOut, longOut) = removed ? (marker, marker) : (shortRun, longRun);
        return Growth(() => Reading(shortRun, shortOut), () => Reading(longRun, longOut));
    }

    /// <summary>
    /// After one short reading left out, the shortest long reading over the shortest short one, read in rounds of three short readings and one long, until the growth is
    /// within the ceiling or the last round is read. No long reading is left out: a slow first one only raises the growth, and the next round reads it again.
    /// </summary>
    private static double Growth(Func<double> single, Func<double> eightfold)
    {
        _ = single();
        var (shortest, longest, growth) = (double.MaxValue, double.MaxValue, double.MaxValue);
        for (var round = 0; round < Rounds && growth > LinearGrowth; round++)
        {
            shortest = Math.Min(shortest, Enumerable.Range(0, 3).Min(_ => single()));
            longest = Math.Min(longest, eightfold());
            growth = longest / shortest;
        }

        return growth;
    }

    /// <summary>The growth measured, in the output of the test, so that the report of a run keeps how far each case stands from the ceiling.</summary>
    private static void Told(double growth) =>
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture, $"growth {growth:F1} of the ceiling {LinearGrowth}"));

    /// <summary>A text with the unit repeated as many times as the length, as invisible characters or digits joined by the writing of a number or of a list.</summary>
    private static string Run(string unit, int length) => $"ok {string.Concat(Enumerable.Repeat(unit, length))} fim";

    /// <summary>One reading, in milliseconds, of the text given, which comes out as the text expected: whole, or under one marker when removed.</summary>
    private static double Reading(string raw, string expected)
    {
        var clock = Started();
        var sanitized = Sanitized(Sanitizer(new IdentifierStep(Boundaries)), raw);
        var elapsed = clock.Elapsed.TotalMilliseconds;
        Assert.Equal(expected, sanitized.Text);
        return elapsed;
    }

    /// <summary>One repair of the text given, in milliseconds.</summary>
    private static double Repairing(string raw)
    {
        var clock = Started();
        _ = new EncodingRepairStep(Boundaries).Edits(new StepInput(raw, []));
        return clock.Elapsed.TotalMilliseconds;
    }

    /// <summary>One reading of the dates of the text given, in milliseconds.</summary>
    private static double Dating(string raw)
    {
        var clock = Started();
        _ = new WrittenDateStep(Boundaries).Edits(new StepInput(raw, []));
        return clock.Elapsed.TotalMilliseconds;
    }

    /// <summary>One reading of the residue of the text given, in milliseconds.</summary>
    private static double Auditing(string raw)
    {
        var clock = Started();
        _ = new ResidueForms(Boundaries).Find(raw);
        return clock.Elapsed.TotalMilliseconds;
    }

    /// <summary>A clock started after the garbage of the readings before is collected, so that a collection they owe does not fall inside the reading it times.</summary>
    [SuppressMessage("Critical Code Smell", "S1215", Justification = "The collection is what keeps a collection owed by the readings before out of the reading timed.")]
    private static Stopwatch Started()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        return Stopwatch.StartNew();
    }
}
