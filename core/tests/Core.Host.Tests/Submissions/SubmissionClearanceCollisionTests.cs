using Core.Boundary.Fake;
using Core.Host.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Submissions;

/// <summary>
/// The access of the clearance of an item that loses the tip of the chain at every try of the writer: the caller is told to try again, as for any other collision, the batch is
/// rejected for the collision, and no item of it is kept.
/// </summary>
[Trait("Category", "Database")]
public sealed class SubmissionClearanceCollisionTests
{
    [DatabaseFact]
    public async Task AClearanceThatAlwaysLosesTheTipOfTheChainIsToldToTryAgainAndTheBatchIsRejectedForTheCollision()
    {
        await using var world = await SubmissionWorld.CreateAsync(recognizer: new FakeRecognizer());
        await world.Database.ExecuteAsSuperuserAsync(
            "CREATE FUNCTION public.zqx_clearance_contested() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
            + "BEGIN RAISE EXCEPTION 'contested' USING ERRCODE = '23505', CONSTRAINT = 'custody_event_previous_digest_key'; END $f$; "
            + "CREATE TRIGGER zqx_clearance_contested BEFORE INSERT ON public.custody_event FOR EACH ROW WHEN (NEW.step = 'item_cleared') "
            + "EXECUTE FUNCTION public.zqx_clearance_contested()");

        var outcome = await world.SubmitAsync(SubmissionWorld.Request(SubmissionWorld.Messages(("ZQXANA", "ZQX-FAKE-PERSON-1 viu"), ("ZQXBETO", "e saiu"))));

        var detail = await world.Service.DetailAsync(ContentActor.Of(SystemWork.GuaranteeCheck), [SubmissionWorld.Domain], outcome.Batch!.Value, TestContext.Current.CancellationToken);
        Assert.Equal((SubmissionKind.Collided, BatchState.Rejected, SubmissionStoring.Collision, 0L), (outcome.Kind, detail!.State, detail.Reason, await world.ItemRowsAsync()));
    }
}
