using Core.Ingestion.Contracts.Dating;
using Core.Persistence.Content;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;

namespace Core.Persistence.Tests.Content;

/// <summary>The draw of the shift of the dates in the chain: one event for the shift that is kept, about its domain and with nothing of the shift, and none for the one that is only read.</summary>
[Trait("Category", "Database")]
public sealed class DateShiftEventTests
{
    private const string Step = "date_shift_drawn";
    private const string Rows = "SELECT count(*) FROM content.date_shift";

    /// <summary>Everything the application writes in the events of the draw; the server adds the sequence, the instant and the digests.</summary>
    private const string Events =
        "SELECT coalesce(string_agg(concat_ws('|', actor_system, coalesce(actor_person_id::text, '-'), item_kind, item_id, step, reason, coalesce(corrects::text, '-'), coalesce(reference, '-')), ';' ORDER BY sequence), '') "
        + "FROM public.custody_event WHERE step = 'date_shift_drawn'";

    private const string EventOfTheFirstDomain = "t|-|domain|1|date_shift_drawn|administrative_act|-|-";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task DrawLeavesOneEventWithNothingOfTheShiftAndTheNextStartLeavesNoOther()
    {
        await using var world = await ContentWorld.CreateAsync();

        Assert.Equal(DateShiftOutcome.Kept, await EstablishAsync(world));
        var afterTheFirst = await EventsAsync(world);
        Assert.Equal(DateShiftOutcome.Kept, await EstablishAsync(world));

        Assert.Equal((EventOfTheFirstDomain, EventOfTheFirstDomain), (afterTheFirst, await EventsAsync(world)));
    }

    [DatabaseFact]
    public async Task TwoDrawsAtOnceLeaveOneEvent()
    {
        await using var world = await ContentWorld.CreateAsync();

        var outcomes = await Task.WhenAll(EstablishAsync(world), EstablishAsync(world));

        Assert.All(outcomes, outcome => Assert.Equal(DateShiftOutcome.Kept, outcome));
        Assert.Equal((1L, EventOfTheFirstDomain), (await RowsAsync(world), await EventsAsync(world)));
    }

    [DatabaseFact]
    public async Task DrawThatMeetsAnotherWriterOfTheChainIsMadeAgain()
    {
        await using var world = await ContentWorld.CreateAsync();
        await ReversalReveals.RefuseTheFirstInTheChainAsync(world, Step, 2, "40001");

        Assert.Equal(DateShiftOutcome.Kept, await EstablishAsync(world));

        Assert.Equal((1L, EventOfTheFirstDomain), (await RowsAsync(world), await EventsAsync(world)));
    }

    [DatabaseFact]
    public async Task DrawThatMeetsAnotherWriterInEveryAttemptKeepsNeitherTheShiftNorItsEvent()
    {
        await using var world = await ContentWorld.CreateAsync();
        await ReversalReveals.RefuseTheFirstInTheChainAsync(world, Step, 10, "40001");

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => EstablishAsync(world));

        Assert.Equal("The shift of the dates could not be kept.", refused.Message);
        Assert.Equal((0L, string.Empty), (await RowsAsync(world), await EventsAsync(world)));
        Assert.Equal(10L, await world.OwnerInDomainAsync(1, "SELECT last_value FROM public.zqx_chain_attempts"));
    }

    private static async Task<DateShiftOutcome> EstablishAsync(ContentWorld world) =>
        (await world.DateShifts.EstablishAsync(ContentActor.Of(SystemWork.Taxonomy), 1, Token)).Outcome;

    private static async Task<long> RowsAsync(ContentWorld world) => (long)(await world.OwnerInDomainAsync(1, Rows))!;

    private static async Task<string> EventsAsync(ContentWorld world) => (string)(await world.OwnerInDomainAsync(1, Events))!;
}
