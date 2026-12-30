using Core.Persistence.Content.Reporting;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;
using static Core.Persistence.Tests.Reporting.ReportedWorld;

namespace Core.Persistence.Tests.Reporting;

/// <summary>The replacement writes the text of the item again with a marker in the place of each outermost span, whatever the order they come in, and a text that does not open, or whose reading the chain refuses, stays as it was.</summary>
[Trait("Category", "Database")]
public sealed class PseudonymizedReplacementTests
{
    private const string First = "PESSOA_90000001";
    private const string Inner = "PESSOA_90000002";
    private const string Second = "PESSOA_90000003";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task SpansOutOfOrderGiveTheirPlacesToTheMarkersOfTheOutermost()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(Two, (One.Start, One.End - 1), One);

        var outcome = await world.DecideAsync(Confirmed(Second, 1), Confirmed(Inner, 2), Confirmed(First, 3));

        Assert.Equal((ItemDecisionOutcome.Decided, $"{First} {Second} zqx tres."), (outcome, await world.TextAsync()));
    }

    [DatabaseFact]
    public async Task SpansStretchedOverTheSamePlaceGiveItToTheMarkerOfTheFirst()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(One, Two);
        var replacement = ReplacementOver(world.People.Content.DataSource, world.People.Content.Content, (points, _) => 4..(points.Count - 1));

        var outcome = await world.Items.DecideAsync(replacement, new ItemDecision(world.People.Curator, 1, world.Item, [Confirmed(Second, 2), Confirmed(First, 1)]), Token);

        Assert.Equal((ItemDecisionOutcome.Decided, $"zqx {First}."), (outcome, await world.TextAsync()));
    }

    [DatabaseFact]
    public async Task TextWhoseKeyWasDeclaredLostIsNotReplaced()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(One);
        Assert.True(KeyLossScope.TryRead("texto-bruto/1/v1", out var scope));
        var declared = await new CustodyChain(world.People.Content.DataSource).AppendAsync(CustodyEvent.KeyLossDeclared(scope!, KeyLossAttempts.SafekeepingCopy), Token);
        var before = await world.EverythingAsync();

        var outcome = await world.DecideAsync(Confirmed(First, 1));

        Assert.Equal((CustodyOutcome.Appended, ItemDecisionOutcome.TextUnavailable, before), (declared.Outcome, outcome, await world.EverythingAsync()));
    }

    [DatabaseFact]
    public async Task TextWhoseReadingTheChainRefusesIsNotReplaced()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(One);
        await ReversalReveals.RefuseInTheChainAsync(world.People.Content, "pseudonymized_text_read");
        var before = await world.EverythingAsync();

        var outcome = await world.DecideAsync(Confirmed(First, 1));

        Assert.Equal((ItemDecisionOutcome.NotRecorded, before), (outcome, await world.EverythingAsync()));
    }
}
