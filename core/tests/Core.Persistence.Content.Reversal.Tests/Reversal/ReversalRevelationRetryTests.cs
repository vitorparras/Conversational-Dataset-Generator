using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Reversal;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using static Core.Persistence.Tests.Reversal.ReversalReveals;

namespace Core.Persistence.Tests.Reversal;

/// <summary>
/// The revelation that meets another writer, a map gone or a chain that refuses its reading: what conflicts pauses and runs again, up to its attempts, and no identity leaves
/// without the event of its reading.
/// </summary>
[Trait("Category", "Database")]
public sealed class ReversalRevelationRetryTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task FailureToRecordTheReadingOfTheMapRevealsNothingAndKeepsTheRevelation()
    {
        await using var world = await ContentWorld.CreateAsync();
        var authorized = await AuthorizedAsync(world);
        await RefuseInTheChainAsync(world, "reversal_entries_read");

        var revealed = await world.ReversalRevelations.RevealAsync(ByWhoAsked(authorized.Request), Token);

        Assert.Equal((ReversalOutcome.NotRecorded, null), (revealed.Outcome, revealed.Identity));
        _ = Assert.NotNull(revealed.RevealedAt);
        Assert.Equal(CustodyOutcome.ChainBroken, revealed.Refusal?.Outcome);
        Assert.Equal((1L, 1L, 0L), (await ReversalAsks.CountAsync(world, CountRevelations), await CountOfStepAsync(world, "reversal_revealed"),
            await CountOfStepAsync(world, "reversal_entries_read")));
    }

    [DatabaseTheory]
    [InlineData(1)]
    [InlineData(9)]
    public async Task ConflictOnRecordingTheReadingOfTheMapIsTriedAgainAndRevealsTheIdentity(int conflicts)
    {
        await using var world = await ContentWorld.CreateAsync();
        var authorized = await AuthorizedAsync(world);
        await RefuseTheFirstInTheChainAsync(world, "reversal_entries_read", conflicts, "40001");

        var revealed = await world.ReversalRevelations.RevealAsync(ByWhoAsked(authorized.Request), Token);

        Assert.Equal((ReversalOutcome.Recorded, PseudonymizedTexts.OriginalOf(authorized.Marker)), (revealed.Outcome, revealed.Identity));
        Assert.Equal(conflicts + 1L, (long)(await world.ScalarAsync(AttemptsInTheChain))!);
        Assert.Equal((1L, 1L), (await CountOfStepAsync(world, "reversal_revealed"), await CountOfStepAsync(world, "reversal_entries_read")));
    }

    [DatabaseTheory]
    [InlineData("40001", 10, CustodyOutcome.Conflict, 10L)]
    [InlineData("CE002", 1, CustodyOutcome.ChainBroken, 1L)]
    public async Task ReadingOfTheMapRefusedPastItsAttemptsRevealsNothing(string sqlState, int refusals, CustodyOutcome refusal, long attempts)
    {
        await using var world = await ContentWorld.CreateAsync();
        var authorized = await AuthorizedAsync(world);
        await RefuseTheFirstInTheChainAsync(world, "reversal_entries_read", refusals, sqlState);

        var revealed = await world.ReversalRevelations.RevealAsync(ByWhoAsked(authorized.Request), Token);

        Assert.Equal((ReversalOutcome.NotRecorded, null, (CustodyOutcome?)refusal), (revealed.Outcome, revealed.Identity, revealed.Refusal?.Outcome));
        Assert.Equal(attempts, (long)(await world.ScalarAsync(AttemptsInTheChain))!);
        Assert.Equal(0L, await CountOfStepAsync(world, "reversal_entries_read"));
    }

    [DatabaseFact]
    public async Task ItemEmptiedAfterTheAuthorizationIsDeniedBeforeAnyRevelationIsRecorded()
    {
        await using var world = await ContentWorld.CreateAsync();
        var authorized = await AuthorizedAsync(world);
        var emptied = await world.Emptier.EmptyAsync(
            new ItemEmptying(ContentActor.Person(3), 1, authorized.Item, EmptyingMotive.ContractRequirement, "PROT-2026/0042"), Token);

        var revealed = await world.ReversalRevelations.RevealAsync(ByWhoAsked(authorized.Request), Token);

        Assert.Equal((EmptyingOutcome.Emptied, ReversalOutcome.Emptied), (emptied.Outcome, revealed.Outcome));
        Assert.Equal(0L, await ReversalAsks.CountAsync(world, CountRevelations));
        Assert.Equal($"reversal_authorization|{authorized.Authorization}|reversal_denied|reversal_emptied||3", await ReversalAsks.LastEventAsync(world));
    }

    [DatabaseFact]
    public async Task MapGoneAfterTheRevelationIsRecordedIsDeniedAsEmptied()
    {
        await using var world = await ContentWorld.CreateAsync();
        var authorized = await AuthorizedAsync(world);
        await world.Database.ExecuteAsSuperuserAsync(
            "ALTER TABLE content.reversal_map DISABLE TRIGGER map_emptied_with_item, DISABLE TRIGGER map_change_needs_event; "
            + "UPDATE content.reversal_map SET emptied_at = now(), entries = NULL, dek_epoch = NULL, dek_wrapped = NULL WHERE item_id = @item; "
            + "ALTER TABLE content.reversal_map ENABLE ALWAYS TRIGGER map_emptied_with_item, ENABLE ALWAYS TRIGGER map_change_needs_event",
            ("item", authorized.Item));

        var revealed = await world.ReversalRevelations.RevealAsync(ByWhoAsked(authorized.Request), Token);

        Assert.Equal((ReversalOutcome.Emptied, null), (revealed.Outcome, revealed.Identity));
        _ = Assert.NotNull(revealed.RevealedAt);
        Assert.Equal((1L, 0L), (await ReversalAsks.CountAsync(world, CountRevelations), await CountOfStepAsync(world, "reversal_entries_read")));
    }

    [DatabaseFact]
    public async Task TwoRevealPostsAtOnceRevealOnce()
    {
        await using var world = await ContentWorld.CreateAsync();
        var authorized = await AuthorizedAsync(world);

        var both = await Task.WhenAll(
            world.ReversalRevelations.RevealAsync(ByWhoAsked(authorized.Request), Token), world.ReversalRevelations.RevealAsync(ByWhoAsked(authorized.Request), Token));

        Assert.Equal([ReversalOutcome.Recorded, ReversalOutcome.AlreadyRevealed], both.Select(revealed => revealed.Outcome).Order());
        _ = Assert.Single(both, revealed => revealed.Identity is not null);
        Assert.Equal((1L, 1L, 1L), (await ReversalAsks.CountAsync(world, CountRevelations), await CountOfStepAsync(world, "reversal_revealed"),
            await CountOfStepAsync(world, "reversal_entries_read")));
        Assert.Equal($"reversal_authorization|{authorized.Authorization}|reversal_denied|reversal_used||3", await world.ScalarAsync(
            ReversalAsks.LastEvent.Replace("FROM public.custody_event", "FROM public.custody_event WHERE step = 'reversal_denied'", StringComparison.Ordinal)));
    }

    [DatabaseFact]
    public async Task ConflictOnRecordingTheReadingOfTheMapPausesBeforeItIsTriedAgain()
    {
        await using var world = await ContentWorld.CreateAsync();
        var authorized = await AuthorizedAsync(world);
        await RefuseTheFirstInTheChainAsync(world, "reversal_entries_read", 1, "40001");
        var clock = new PauseClock();

        var revealing = new ReversalRevelations(world.DataSource, world.Reader, clock).RevealAsync(ByWhoAsked(authorized.Request), Token);
        _ = await Task.WhenAny(clock.Waited, revealing).WaitAsync(TimeSpan.FromMinutes(1), Token);
        var attemptsBeforeThePauseEnds = (long)(await world.ScalarAsync(AttemptsInTheChain))!;
        clock.Advance(TimeSpan.FromSeconds(1));
        var revealed = await revealing.WaitAsync(TimeSpan.FromMinutes(1), Token);

        Assert.InRange(clock.Due, TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(250));
        Assert.Equal(1L, attemptsBeforeThePauseEnds);
        Assert.Equal((ReversalOutcome.Recorded, 2L), (revealed.Outcome, (long)(await world.ScalarAsync(AttemptsInTheChain))!));
    }

    [DatabaseFact]
    public async Task RevelationThatFindsItsAuthorizationTakenIsTriedAgain()
    {
        await using var world = await ContentWorld.CreateAsync();
        var authorized = await AuthorizedAsync(world);
        await TakeTheFirstRevelationAsync(world);

        var revealed = await world.ReversalRevelations.RevealAsync(ByWhoAsked(authorized.Request), Token);

        Assert.Equal((ReversalOutcome.Recorded, PseudonymizedTexts.OriginalOf(authorized.Marker)), (revealed.Outcome, revealed.Identity));
        Assert.Equal((2L, 1L), ((long)(await world.ScalarAsync(RevelationsTried))!, await ReversalAsks.CountAsync(world, CountRevelations)));
    }
}
