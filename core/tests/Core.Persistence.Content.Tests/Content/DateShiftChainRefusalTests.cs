using Core.Persistence.Content;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;

namespace Core.Persistence.Tests.Content;

/// <summary>When the chain is broken, the store says so with the refusal of the chain, and neither the shift of the dates nor its event is kept.</summary>
[Trait("Category", "Database")]
public sealed class DateShiftChainRefusalTests
{
    private const string Step = "date_shift_drawn";

    [DatabaseFact]
    public async Task BrokenChainKeepsNeitherTheShiftNorItsEvent()
    {
        await using var world = await ContentWorld.CreateAsync();
        await world.BreakTheChainAsync();

        await RefusedWithNothingKeptAsync(world);
    }

    [DatabaseFact]
    public async Task ShiftWhoseEventTheChainRefusesIsNotKept()
    {
        await using var world = await ContentWorld.CreateAsync();
        await ReversalReveals.RefuseInTheChainAsync(world, Step);

        await RefusedWithNothingKeptAsync(world);
    }

    [DatabaseFact]
    public async Task ShiftWhoseEventIsRefusedAtTheCommitIsNotKept()
    {
        await using var world = await ContentWorld.CreateAsync();
        await ReversalReveals.RefuseAtTheCommitAsync(world, Step, "CE002");

        await RefusedWithNothingKeptAsync(world);
    }

    private static async Task RefusedWithNothingKeptAsync(ContentWorld world)
    {
        _ = await Assert.ThrowsAsync<CustodyChainBrokenException>(
            () => world.DateShifts.EstablishAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, TestContext.Current.CancellationToken));

        Assert.Equal(
            (0L, 0L),
            ((long)(await world.OwnerInDomainAsync(1, "SELECT count(*) FROM content.date_shift"))!,
             (long)(await world.OwnerInDomainAsync(1, $"SELECT count(*) FROM public.custody_event WHERE step = '{Step}'"))!));
    }
}
