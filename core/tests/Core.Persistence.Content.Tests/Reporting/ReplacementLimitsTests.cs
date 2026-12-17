using Core.Persistence.Content;
using Core.Persistence.Content.Reporting;
using Core.Persistence.Content.Writing;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Reporting;

/// <summary>Where the replacement of a span stops: an item without a pseudonymized text is not held, and the draw of a marker ends after as many tries as a batch is given.</summary>
[Trait("Category", "Database")]
public sealed class ReplacementLimitsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task OnlyAnItemWithAPseudonymizedTextIsHeld()
    {
        await using var world = await ReportedWorld.CreateAsync();
        var without = await world.People.Content.Writer.AddItemTextAsync(1, ItemTexts.Of("bruto zqx", "sanitizado zqx"), Token);
        await using var transaction = await ContentTransaction.BeginAsync(world.People.Content.DataSource, ContentActor.Person(world.People.Curator), 1, Token);

        var held = await PseudonymizedReplacement.HoldAsync(transaction.AsCustodyScope(), (1, world.Item), Token);
        var missing = await PseudonymizedReplacement.HoldAsync(transaction.AsCustodyScope(), (1, without), Token);

        Assert.Equal((world.Item, null), (held?.ItemId, missing));
        Assert.Null(await PseudonymizedReplacement.HoldAsync(transaction.AsCustodyScope(), (1, long.MaxValue), Token));
    }

    [DatabaseFact]
    public async Task MarkerHeldAtEveryDrawEndsTheReplacementWithNothingWritten()
    {
        await using var world = await ReportedWorld.CreateAsync();
        var taken = Assert.Single(PseudonymizedTexts.Draw(1));
        _ = await world.People.Content.Writer.AddPseudonymizedItemAsync(1, PseudonymizedTexts.Holding(taken), Token);
        _ = await world.ReportAsync(ReportedWorld.One);
        var before = await world.EverythingAsync();
        var draws = 0;

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => world.DecideAsync(new SpanDecision([1], Draw)));

        Assert.Equal(("Every draw of the replacement met a marker a batch holds.", 8, before), (refused.Message, draws, await world.EverythingAsync()));

        string Draw()
        {
            draws++;
            return taken;
        }
    }
}
