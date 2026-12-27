using System.Globalization;
using Core.Boundary.Fake;
using Core.Host.Submissions;
using Core.Ingestion;
using Core.Persistence.Content;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Submissions;

/// <summary>
/// The items of a submission written in groups: the batch enters whole or not at all, whatever group a failure is in; the chain holds one event for each item, in the order of the items; and
/// two submissions of the same items in inverse order, made together, end as they would one after the other.
/// </summary>
[Trait("Category", "Database")]
public sealed class SubmissionGroupsTests
{
    /// <summary>More items than one group holds, and fewer than two.</summary>
    private const int MoreThanAGroup = SubmissionSwapping.GroupSize + 5;

    /// <summary>For each batch, whether its events are of its items in their order, one for each, and how many.</summary>
    private const string EventsOfTheItems =
        "SELECT (array_agg(e.item_id ORDER BY e.sequence) = array_agg(i.id ORDER BY i.position))::text || ':' || count(*) || ':' || count(DISTINCT i.id) FROM content.item_text i "
        + "JOIN public.custody_event e ON e.item_kind = 'item_text' AND e.item_id = i.id AND e.step = 'item_cleared' GROUP BY i.batch_id ORDER BY i.batch_id";

    /// <summary>The items, the maps and the markers of the items the domain holds.</summary>
    private const string Left =
        "SELECT (SELECT count(*) FROM content.item_text) || ',' || (SELECT count(*) FROM content.reversal_map) || ',' || (SELECT count(*) FROM content.item_marker)";

    private const string EventsWritten = "SELECT count(*)::text FROM public.custody_event WHERE step = 'item_cleared'";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseTheory]
    [InlineData(SubmissionSwapping.GroupSize)]
    [InlineData(SubmissionSwapping.GroupSize + 1)]
    public async Task ChainOfABatchAroundTheSizeOfAGroupHoldsWithOneEventForEachItemInOrder(int items)
    {
        await using var world = await SubmissionWorld.CreateAsync(recognizer: new FakeRecognizer());

        var outcome = await world.SubmitAsync(Conversation(Texts(items)));

        var events = Assert.Single(await world.StoredAsync(EventsOfTheItems));
        var verified = await new CustodyVerifier(world.DataSource, TimeProvider.System).VerifyAsync(Token);
        Assert.Equal(
            (SubmissionKind.Done, (long)items, string.Create(CultureInfo.InvariantCulture, $"true:{items}:{items}"), true),
            (outcome.Kind, await world.ItemRowsAsync(), events, verified.Passed));
    }

    // The first group is written before the second fails: the batch is rejected with none of its items, and the events that stay are only the ones of the first group.
    [DatabaseFact]
    public async Task FailureInTheMiddleOfTheSecondGroupRejectsTheBatchWithNoItemAndNoEventOfThatGroupAndTellsThePosition()
    {
        const int Position = SubmissionSwapping.GroupSize + 2;
        await using var world = await SubmissionWorld.CreateAsync(recognizer: new FakeRecognizer());
        await world.Database.ExecuteAsSuperuserAsync(
            "CREATE SEQUENCE public.zqx_items; CREATE FUNCTION public.zqx_item_refused() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
            + string.Create(CultureInfo.InvariantCulture, $"BEGIN IF nextval('public.zqx_items') = {Position + 1} THEN RAISE EXCEPTION 'recusa sintética'; END IF; RETURN NEW; END $f$; ")
            + "CREATE TRIGGER zqx_item_refused BEFORE INSERT ON content.item_text FOR EACH ROW EXECUTE FUNCTION public.zqx_item_refused()");
        var log = new SubmissionLog();
        var intake = SubmissionWorld.Intake(
            1_000_000, OriginConditions.Of([SubmissionWorld.Strictest, "zqx_media", SubmissionWorld.Loosest]), world.Content, world.DataSource, recognizer: new FakeRecognizer());

        var outcome = await new SubmissionService(intake, world.Batches, world.DataSource, log).SubmitAsync(Conversation(Texts(MoreThanAGroup)), Token);

        var detail = await world.Service.DetailAsync(ContentActor.Of(SystemWork.GuaranteeCheck), [SubmissionWorld.Domain], outcome.Batch!.Value, Token);
        var left = Assert.Single(await world.StoredAsync(Left));
        var events = Assert.Single(await world.Database.FirstColumnAsOwnerAsync(EventsWritten));
        Assert.Equal((BatchState.Rejected, SubmissionStoring.WriteFailed, "0,0,0"), (detail!.State, detail.Reason, left));
        Assert.Equal(SubmissionSwapping.GroupSize.ToString(CultureInfo.InvariantCulture), events);
        Assert.Contains(
            string.Create(CultureInfo.InvariantCulture, $"Position={Position} "), Assert.Single(log.Lines, entry => entry.EventId == 352).Line, StringComparison.Ordinal);
    }

    // The revocation is committed with the last event of the first group, so that group is whole and the next one opens with no grant; the clean-up is work of the system, which needs none.
    [DatabaseFact]
    public async Task GrantRevokedBetweenTwoGroupsRejectsTheBatchWithNoItemMapOrMarkerLeft()
    {
        await using var world = await SubmissionWorld.CreateAsync(recognizer: new FakeRecognizer());
        await world.Database.ExecuteAsSuperuserAsync(
            "CREATE SEQUENCE public.zqx_events; CREATE FUNCTION public.zqx_revoke() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
            + string.Create(CultureInfo.InvariantCulture, $"BEGIN IF nextval('public.zqx_events') = {SubmissionSwapping.GroupSize} THEN ")
            + string.Create(CultureInfo.InvariantCulture, $"UPDATE public.domain_grant SET revoked_at = now() WHERE domain_id = {SubmissionWorld.Domain}; END IF; RETURN NULL; END $f$; ")
            + "CREATE CONSTRAINT TRIGGER zqx_revoke AFTER INSERT ON public.custody_event DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW.step = 'item_cleared') "
            + "EXECUTE FUNCTION public.zqx_revoke()");

        var outcome = await world.SubmitAsync(Conversation(Texts(MoreThanAGroup)));

        var detail = await world.Service.DetailAsync(ContentActor.Of(SystemWork.GuaranteeCheck), [SubmissionWorld.Domain], outcome.Batch!.Value, Token);
        var left = Assert.Single(await world.StoredAsync(Left));
        var events = Assert.Single(await world.Database.FirstColumnAsOwnerAsync(EventsWritten));
        Assert.Equal((BatchState.Rejected, SubmissionStoring.WriteFailed, "0,0,0"), (detail!.State, detail.Reason, left));
        Assert.Equal(SubmissionSwapping.GroupSize.ToString(CultureInfo.InvariantCulture), events);
    }

    [DatabaseFact]
    public async Task TwoSubmissionsOfTheSameItemsInInverseOrderMadeTogetherAreBothKeptAsOneAfterTheOther()
    {
        await using var world = await SubmissionWorld.CreateAsync(recognizer: new FakeRecognizer());
        var texts = Texts(MoreThanAGroup);
        string[] inverse = [.. Enumerable.Reverse(texts)];

        var outcomes = await Task.WhenAll(new[] { texts, inverse }.Select(sent => Task.Run(() => world.SubmitAsync(Conversation(sent)), Token)));

        Assert.All(outcomes, outcome => Assert.Equal(SubmissionKind.Done, outcome.Kind));
        Assert.Equal(texts, await SanitizedOfAsync(world, outcomes[0].Batch!.Value));
        Assert.Equal(inverse, await SanitizedOfAsync(world, outcomes[1].Batch!.Value));
        var each = string.Create(CultureInfo.InvariantCulture, $"true:{MoreThanAGroup}:{MoreThanAGroup}");
        Assert.Equal([each, each], await world.StoredAsync(EventsOfTheItems));
        Assert.True((await new CustodyVerifier(world.DataSource, TimeProvider.System).VerifyAsync(Token)).Passed);
    }

    private static string[] Texts(int count) => [.. Enumerable.Range(0, count).Select(at => string.Create(CultureInfo.InvariantCulture, $"ZQX-FAKE-PERSON-1 viu {at}"))];

    private static SubmissionRequest Conversation(string[] texts) => SubmissionWorld.Request(SubmissionWorld.Messages([.. texts.Select(text => ("ZQXANA", text))]));

    /// <summary>The sanitized texts of the batch, in the order of its items; the batch is a number the submission gave, never input.</summary>
    private static Task<string[]> SanitizedOfAsync(SubmissionWorld world, long batch) =>
        SealedColumns.OpenedAsync(world, ContentColumns.SanitizedText, "item_text", string.Create(CultureInfo.InvariantCulture, $"WHERE batch_id = {batch}"));
}
