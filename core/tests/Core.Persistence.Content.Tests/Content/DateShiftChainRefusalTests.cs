using Core.Persistence.Content;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>When the database refuses the shift of the dates because the chain is broken, the store says so with the refusal of the chain, and no shift is kept.</summary>
[Trait("Category", "Database")]
public sealed class DateShiftChainRefusalTests
{
    private const string RefuseWhileBroken =
        "CREATE FUNCTION public.refuse_date_shift_test() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'the chain is broken' USING ERRCODE = 'CE002'; END $$; "
        + "CREATE TRIGGER date_shift_test_refusal BEFORE INSERT ON content.date_shift FOR EACH ROW EXECUTE FUNCTION public.refuse_date_shift_test()";

    [DatabaseFact]
    public async Task ARefusalOfTheChainIsTheRefusalOfTheShift()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await world.AsSuperuserAsync(RefuseWhileBroken);

        _ = await Assert.ThrowsAsync<CustodyChainBrokenException>(
            () => world.DateShifts.EstablishAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, TestContext.Current.CancellationToken));

        Assert.Equal(0L, await world.OwnerInDomainAsync(1, "SELECT count(*) FROM content.date_shift"));
    }
}
