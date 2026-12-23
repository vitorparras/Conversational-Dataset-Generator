using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;

namespace Core.Persistence.Tests.Content;

/// <summary>Several texts read together: each is told what became of it, the ones that open are recorded before any opens, and none opens when the chain does not take the events.</summary>
[Trait("Category", "Database")]
public sealed class ReadingTogetherTests
{
    private const string Raw = "texto bruto sintetico zqx";
    private const string Step = "raw_text_read";
    private const string Events =
        "SELECT coalesce(string_agg(concat_ws(',', item_kind, item_id, step, reason, coalesce(actor_person_id::text, 'system')), ';' ORDER BY sequence), '') "
        + "FROM public.custody_event WHERE step IN ('raw_text_read', 'sanitized_text_read')";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task EachTextIsToldWhatBecameOfItAndOnlyTheOnesReadAreRecorded()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (item, withheld, emptied) = (await RawOnlyAsync(world), await WithheldAsync(world), await EmptiedAsync(world));

        var read = await TogetherAsync(
            world,
            (item, ContentColumns.RawText),
            (item + 100, ContentColumns.RawText),
            (item, ContentColumns.SanitizedText),
            (withheld, ContentColumns.SanitizedText),
            (emptied, ContentColumns.RawText));

        Assert.Equal(
            [
                (item, ContentReadOutcome.Read, Raw),
                (item + 100, ContentReadOutcome.NotFound, null),
                (item, ContentReadOutcome.Empty, null),
                (withheld, ContentReadOutcome.Withheld, null),
                (emptied, ContentReadOutcome.Emptied, null),
            ],
            Told(read));
        Assert.Equal($"item_text,{item},{Step},content_read,system", await world.ScalarAsync(Events));
    }

    [DatabaseFact]
    public async Task TextUnderAKeyDeclaredLostIsToldSoAndNotRecorded()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await RawOnlyAsync(world);
        Assert.True(KeyLossScope.TryRead("texto-bruto/1/v1", out var scope));
        Assert.Equal(CustodyOutcome.Appended, (await new CustodyChain(world.DataSource).AppendAsync(CustodyEvent.KeyLossDeclared(scope!, KeyLossAttempts.SafekeepingCopy), Token)).Outcome);

        var read = await TogetherAsync(world, (item, ContentColumns.RawText));

        Assert.Equal([(item, ContentReadOutcome.KeyLossDeclared, null)], Told(read));
        Assert.Equal(string.Empty, await world.ScalarAsync(Events));
    }

    [DatabaseFact]
    public async Task NoneOpensWhenTheChainRefusesAndWhatWasNotReadKeepsItsAnswer()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await RawOnlyAsync(world);
        await ReversalReveals.RefuseInTheChainAsync(world, Step);

        var read = await TogetherAsync(world, (item, ContentColumns.RawText), (item + 100, ContentColumns.RawText));

        Assert.Equal([(item, ContentReadOutcome.NotRecorded, null), (item + 100, ContentReadOutcome.NotFound, null)], Told(read));
        Assert.Equal(string.Empty, await world.ScalarAsync(Events));
    }

    [DatabaseFact]
    public async Task ConflictWithAnotherWriterOfTheChainIsTriedAgain()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await RawOnlyAsync(world);
        await ReversalReveals.RefuseTheFirstInTheChainAsync(world, Step, 1, "40001");

        var read = await TogetherAsync(world, (item, ContentColumns.RawText));

        Assert.Equal([(item, ContentReadOutcome.Read, Raw)], Told(read));
        Assert.Equal($"item_text,{item},{Step},content_read,system", await world.ScalarAsync(Events));
    }

    private static Task<long> RawOnlyAsync(ContentWorld world) => world.Writer.AddItemTextAsync(1, ItemTexts.Of(Raw), Token);

    private static async Task<long> WithheldAsync(ContentWorld world)
    {
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("bruto zqx", "sanitizado zqx"), Token);
        Assert.Equal(1, await world.AsSuperuserAsync("DELETE FROM content.item_cleared WHERE item_id = @id", ("id", item)));
        return item;
    }

    private static async Task<long> EmptiedAsync(ContentWorld world)
    {
        var item = await RawOnlyAsync(world);
        var emptying = new ItemEmptying(ContentActor.Person(await world.PersonAsync("zqx-curator")), 1, item, EmptyingMotive.ContractRequirement, "PROT-2026/0042");
        Assert.Equal(EmptyingOutcome.Emptied, (await world.Emptier.EmptyAsync(emptying, Token)).Outcome);
        return item;
    }

    private static Task<IReadOnlyList<ReadingTogether>> TogetherAsync(ContentWorld world, params (long Item, ProtectedColumn Column)[] asked) =>
        world.Reader.ReadTogetherAsync(
            () => ContentTransaction.BeginSystemAsync(world.DataSource, SystemWork.GlossaryCheck, 1, Token), 1, asked, RetryPlan.Fixed(2, TimeSpan.Zero), Token);

    private static IEnumerable<(long Item, ContentReadOutcome Outcome, string? Text)> Told(IEnumerable<ReadingTogether> read) =>
        read.Select(one => (one.Item, one.Outcome, one.Open?.Invoke()));
}
