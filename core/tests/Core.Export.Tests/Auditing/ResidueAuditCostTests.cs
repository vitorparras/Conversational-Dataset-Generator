using System.Diagnostics;
using Core.Export.Auditing;
using static Core.Export.Tests.Auditing.Auditing;

namespace Core.Export.Tests.Auditing;

/// <summary>The audit reads a text in linear time, whatever the names it looks for: a text eight times as long costs within the ceiling, read alone and side by side with the short one.</summary>
[CollectionDefinition(Clock, DisableParallelization = true)]
[Collection(Clock)]
public sealed class ResidueAuditCostTests
{
    private const string Clock = "clock readings";

    /// <summary>The ceiling of the growth: 8 when linear, 64 when quadratic.</summary>
    private const double LinearGrowth = 40;

    private const int Rounds = 10;

    [Theory]
    [InlineData("zqxana ", 5_000)]
    [InlineData("z q x a n a ", 2_000)]
    [InlineData("000.000.000-01 , ", 1_000)]
    [InlineData("a@b.invalid ", 1_000)]
    [InlineData("3, ", 5_000)]
    [InlineData("12 03 ", 3_000)]
    [InlineData("\u200B", 50_000)]
    public void LongTextIsReadInLinearTime(string unit, int length)
    {
        var knowledge = Named with { Names = new Dictionary<string, IReadOnlyCollection<string>> { [Item] = [Name, .. Enumerable.Range(0, 1_000).Select(at => $"Zqxana Qz{at}")] } };
        var (shortText, longText) = (Run(unit, length), Run(unit, 8 * length));
        var (shortest, longest) = (double.MaxValue, double.MaxValue);
        _ = Reading(shortText, knowledge);
        for (var round = 0; round < Rounds && (round == 0 || longest / shortest > LinearGrowth); round++)
        {
            shortest = Math.Min(shortest, Reading(shortText, knowledge));
            longest = Math.Min(longest, Reading(longText, knowledge));
        }

        Assert.InRange(longest / shortest, 0, LinearGrowth);
    }

    private static AuditedFile Run(string unit, int length) => Items(string.Concat(Enumerable.Repeat(unit, length)));

    private static double Reading(AuditedFile file, AuditKnowledge knowledge)
    {
        var watch = Stopwatch.StartNew();
        _ = Report(knowledge, file);
        return watch.Elapsed.TotalMilliseconds;
    }
}
