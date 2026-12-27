using Core.Boundary.Fake;
using Core.Host.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Submissions;

/// <summary>
/// Submissions that reach the same link of the chain together (issue 75): a collision is told to try again, apart from the database being down, and submissions made together
/// are each kept or told to try again, never rejected as a failure of the writing.
/// </summary>
[Trait("Category", "Database")]
public sealed class SubmissionCollisionTests
{
    private const int Simultaneous = 8;
    private const string ChainInOrder = "SELECT (count(*) = max(sequence) AND min(sequence) = 1)::text FROM public.custody_event";

    /// <summary>How many times the submission behind meets the one ahead, which has as many groups of items.</summary>
    private const int Meetings = 3;

    /// <summary>The first domain is ahead. The sequences count, whatever is rolled back, the tips the one behind read and the links the one ahead took; the triggers run after the one that reads the tip. The one ahead waits once in each transaction, at its first event: the ones after it are of the same group, and the one behind waits for its commit.</summary>
    private static readonly string MeetingOfTheTwoDomains =
        "CREATE SEQUENCE public.zqx_read MINVALUE 0; CREATE SEQUENCE public.zqx_taken MINVALUE 0; GRANT SELECT ON SEQUENCE public.zqx_read TO PUBLIC; "
        + "SELECT pg_catalog.setval('public.zqx_read', 0), pg_catalog.setval('public.zqx_taken', 0); "
        + "CREATE FUNCTION public.zqx_meet() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + "DECLARE deadline timestamptz := clock_timestamp() + interval '20 seconds'; ahead boolean := current_setting('app.domain') = '1'; meeting bigint; "
        + "BEGIN IF ahead AND current_setting('zqx.met', true) = 'met' THEN RETURN NEW; END IF; "
        + "IF TG_WHEN = 'AFTER' THEN PERFORM set_config('zqx.met', 'met', true), nextval('public.zqx_taken'); RETURN NULL; END IF; "
        + "IF ahead THEN SELECT last_value + 1 INTO meeting FROM public.zqx_taken; ELSE meeting := nextval('public.zqx_read'); END IF; "
        + $"WHILE meeting <= {Meetings} AND meeting > (SELECT CASE WHEN ahead THEN r.last_value ELSE t.last_value END FROM public.zqx_read r, public.zqx_taken t) LOOP "
        + "IF clock_timestamp() > deadline THEN RAISE EXCEPTION 'the two submissions never met'; END IF; PERFORM pg_sleep(0.005); END LOOP; RETURN NEW; END $f$; "
        + "CREATE TRIGGER zqx_meet BEFORE INSERT ON public.custody_event FOR EACH ROW WHEN (NEW.step = 'item_cleared') EXECUTE FUNCTION public.zqx_meet(); "
        + "CREATE TRIGGER zqx_taken AFTER INSERT ON public.custody_event FOR EACH ROW "
        + "WHEN (NEW.step = 'item_cleared' AND pg_catalog.current_setting('app.domain') = '1') EXECUTE FUNCTION public.zqx_meet()";

    /// <summary>A file of its own for each submission, so that none of them is a repeat of another.</summary>
    private static SubmissionRequest Distinct(int at) => SubmissionWorld.Request(SubmissionWorld.Messages(("ZQXUM", $"ZQXum {at}"), ("ZQXDOIS", $"ZQXdois {at}")));

    [DatabaseFact]
    public async Task EightSubmissionsMadeTogetherAreEachKeptOrToldToTryAgainAndEveryBatchThatWasNotKeptIsRejectedForTheCollisionAndTheChainIsWhole()
    {
        await using var world = await SubmissionWorld.CreateAsync();

        var outcomes = await Task.WhenAll(Enumerable.Range(0, Simultaneous).Select(at => Task.Run(() => world.SubmitAsync(Distinct(at)), TestContext.Current.CancellationToken)));

        var kept = outcomes.Count(outcome => outcome.Kind == SubmissionKind.Done);
        var told = outcomes.Count(outcome => outcome.Kind == SubmissionKind.Collided);
        var entries = await world.Service.ListAsync(new BatchFilter { Actor = ContentActor.Of(SystemWork.GuaranteeCheck), Domains = [SubmissionWorld.Domain], Take = 100 }, TestContext.Current.CancellationToken);
        var open = entries.Count(entry => entry.State == BatchState.Open);
        var rejected = entries.Where(entry => entry.State == BatchState.Rejected).Select(entry => entry.Reason).ToArray();
        var chain = string.Join(',', await world.Database.FirstColumnAsOwnerAsync(ChainInOrder));
        Assert.Equal(
            (Simultaneous, kept, 0, kept * 2L, "true", true),
            (kept + told, open, entries.Count(entry => entry.State == BatchState.Accepted), await world.ItemRowsAsync(), chain, rejected.Length <= told && entries.Count == kept + rejected.Length));
        Assert.All(rejected, reason => Assert.Equal(SubmissionStoring.Collision, reason));
    }

    [DatabaseFact]
    public async Task MarkersTheDatabaseNeverSerializesAreToldToTryAgainAndTheBatchIsRejectedForTheCollision()
    {
        await using var world = await SubmissionWorld.CreateAsync(recognizer: new FakeRecognizer());
        await world.Database.ExecuteAsSuperuserAsync(
            "CREATE FUNCTION public.zqx_markers_conflict() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
            + "BEGIN RAISE EXCEPTION 'conflict' USING ERRCODE = '40001'; END $f$; "
            + "CREATE TRIGGER zqx_markers_conflict BEFORE INSERT ON content.marker_in_use FOR EACH ROW EXECUTE FUNCTION public.zqx_markers_conflict()");

        var outcome = await world.SubmitAsync(SubmissionWorld.Request(SubmissionWorld.Messages(("ZQXANA", "ZQX-FAKE-PERSON-1 viu"), ("ZQXBETO", "e saiu"))));

        var detail = await world.Service.DetailAsync(ContentActor.Of(SystemWork.GuaranteeCheck), [SubmissionWorld.Domain], outcome.Batch!.Value, TestContext.Current.CancellationToken);
        Assert.Equal((SubmissionKind.Collided, BatchState.Rejected, SubmissionStoring.Collision, 0L), (outcome.Kind, detail!.State, detail.Reason, await world.ItemRowsAsync()));
    }

    // The markers are held in a transaction of their own, and then the writing of the pseudonymized item meets the conflict, which only an item with its pseudonymized text raises: the
    // caller is told to try again, as for the markers, and no item of the batch is kept. A writing that waits for another that waits for it is a conflict too.
    [DatabaseTheory]
    [InlineData("40001")]
    [InlineData("40P01")]
    public async Task PseudonymizedItemThatAlwaysConflictsIsToldToTryAgainAndTheBatchIsRejectedForTheCollision(string conflict)
    {
        await using var world = await SubmissionWorld.CreateAsync(recognizer: new FakeRecognizer());
        await world.Database.ExecuteAsSuperuserAsync(
            "CREATE FUNCTION public.zqx_item_conflicts() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
            + $"BEGIN RAISE EXCEPTION 'conflict' USING ERRCODE = '{conflict}'; END $f$; "
            + "CREATE TRIGGER zqx_item_conflicts BEFORE INSERT ON content.item_text FOR EACH ROW WHEN (NEW.pseudonymized_text IS NOT NULL) EXECUTE FUNCTION public.zqx_item_conflicts()");

        var outcome = await world.SubmitAsync(SubmissionWorld.Request(SubmissionWorld.Messages(("ZQXANA", "ZQX-FAKE-PERSON-1 viu"), ("ZQXBETO", "e saiu"))));

        var detail = await world.Service.DetailAsync(ContentActor.Of(SystemWork.GuaranteeCheck), [SubmissionWorld.Domain], outcome.Batch!.Value, TestContext.Current.CancellationToken);
        Assert.Equal((SubmissionKind.Collided, BatchState.Rejected, SubmissionStoring.Collision, 0L), (outcome.Kind, detail!.State, detail.Reason, await world.ItemRowsAsync()));
    }

    [DatabaseFact]
    public async Task OpeningThatMeetsAnotherEventOfTheChainIsToldToTryAgainWithNoBatch()
    {
        await using var world = await SubmissionWorld.CreateAsync(attempts: 1);

        var outcome = await SubmissionContention.WhilePendingAsync(world, () => world.SubmitAsync(SubmissionWorld.Request()));

        Assert.Equal((SubmissionKind.Collided, null, 0L, 0L), (outcome.Kind, outcome.Batch, await world.BatchCountAsync(), await world.ItemRowsAsync()));
    }

    // The two submissions are made to meet: the first clearance of each group of the one ahead waits for the other to read the same tip of the chain, and the other goes on only once the
    // one ahead took the link. The one behind loses the link at every group of the one ahead, and is kept once that one has no more items to write.
    [DatabaseFact]
    public async Task SubmissionThatMeetsEveryGroupOfAnotherIsKeptWithIt()
    {
        await using var world = await SubmissionWorld.CreateAsync(recognizer: new FakeRecognizer());
        await world.Database.ExecuteAsSuperuserAsync(MeetingOfTheTwoDomains);
        var ahead = SubmissionWorld.Request(SubmissionWorld.Messages([.. Enumerable.Range(0, Meetings * SubmissionSwapping.GroupSize).Select(at => ("ZQXANA", $"ZQX-FAKE-PERSON-1 viu {at}"))]));
        var behind = SubmissionWorld.Request(SubmissionWorld.Messages(("ZQXBETO", "ZQX-FAKE-PERSON-1 saiu"))) with { DomainId = SubmissionWorld.OtherDomain };

        var outcomes = await Task.WhenAll(world.SubmitAsync(ahead), world.SubmitAsync(behind));

        var met = Assert.Single(await world.Database.FirstColumnAsOwnerAsync($"SELECT (last_value >= {Meetings})::text FROM public.zqx_read"));
        Assert.Equal(("true", SubmissionKind.Done, SubmissionKind.Done, (Meetings * SubmissionSwapping.GroupSize) + 1L), (met, outcomes[0].Kind, outcomes[1].Kind, await world.ItemRowsAsync()));
    }
}
