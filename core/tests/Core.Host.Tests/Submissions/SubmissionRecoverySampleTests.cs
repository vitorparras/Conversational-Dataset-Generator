using Core.Boundary.Fake;
using Core.Host.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Content.Reading;
using Core.Persistence.Custody;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Submissions;

/// <summary>
/// The sample of the recovery (issue 862): with the door of the ingestion closed, the fixed synthetic conversation goes through the normal path and leaves raw text and map sealed in its batch,
/// which is what the rehearsal opens, while any other material stays blocked.
/// </summary>
[Trait("Category", "Database")]
public sealed class SubmissionRecoverySampleTests
{
    private const string Sealed = "SELECT (SELECT count(*) FROM content.item_text) || ',' || (SELECT count(*) > 0 FROM content.reversal_map)";

    [DatabaseFact]
    public async Task SampleIsKeptInABatchWithItsRawTextAndMapWhileTheDoorIsClosed()
    {
        await using var world = await SubmissionWorld.CreateAsync(gateOpen: false, recognizer: new FakeRecognizer());

        var outcome = await world.Service.SubmitRecoverySampleAsync(SubmissionWorld.Domain, SubmissionWorld.Person, TestContext.Current.CancellationToken);

        var kept = await world.Service.DetailAsync([SubmissionWorld.Domain], outcome.Batch!.Value, TestContext.Current.CancellationToken);
        Assert.Equal((SubmissionKind.Done, SubmissionState.Accepted, BatchState.Open), (outcome.Kind, outcome.State, kept!.State));
        Assert.Equal("2,true", Assert.Single(await world.StoredAsync(Sealed)));
    }

    [DatabaseFact]
    public async Task SampleDeclaresItsOriginAsTheSyntheticSampleOfTheRehearsal()
    {
        await using var world = await SubmissionWorld.CreateAsync(gateOpen: false, recognizer: new FakeRecognizer());
        var outcome = await world.Service.SubmitRecoverySampleAsync(SubmissionWorld.Domain, SubmissionWorld.Person, TestContext.Current.CancellationToken);
        await world.GrantTheSubmitterAsync();

        var read = await world.Reader.ReadAsync(
            new ContentRead(CustodyAuthor.Person(SubmissionWorld.Person), ContentColumns.Origin, SubmissionWorld.Domain, outcome.Batch!.Value), TestContext.Current.CancellationToken);

        Assert.Equal((ContentReadOutcome.Read, "amostra sintética do ensaio de recuperação"), (read.Outcome, read.Text));
    }

    /// <summary>The repeat operacao/057 promises: once a batch of the sample is accepted, the same sample is the same file and is turned back as already received.</summary>
    [DatabaseFact]
    public async Task SampleSentAgainAfterItsBatchWasAcceptedIsRefusedAsAlreadyReceived()
    {
        await using var world = await SubmissionWorld.CreateAsync(gateOpen: false, recognizer: new FakeRecognizer());
        var first = await world.Service.SubmitRecoverySampleAsync(SubmissionWorld.Domain, SubmissionWorld.Person, TestContext.Current.CancellationToken);
        await world.AcceptReviewedAsync(first.Batch!.Value);

        var again = await world.Service.SubmitRecoverySampleAsync(SubmissionWorld.Domain, SubmissionWorld.Person, TestContext.Current.CancellationToken);

        Assert.Equal((SubmissionState.Rejected, ReasonCodes.AlreadyReceived, first.Batch), (again.State, again.Reason!.Code, again.Reason.PreviousBatch));
    }

    [DatabaseFact]
    public async Task OtherMaterialStaysBlockedAfterTheSampleUntilTheRecoveryIsRehearsed()
    {
        await using var world = await SubmissionWorld.CreateAsync(gateOpen: false, recognizer: new FakeRecognizer());
        _ = await world.Service.SubmitRecoverySampleAsync(SubmissionWorld.Domain, SubmissionWorld.Person, TestContext.Current.CancellationToken);

        var outcome = await world.SubmitAsync(SubmissionWorld.Request());

        Assert.Equal((SubmissionKind.Blocked, "recovery_not_rehearsed", 1L), (outcome.Kind, outcome.BlockedBy, await world.BatchCountAsync()));
    }

    [DatabaseFact]
    public async Task SampleOfAPersonNobodyKnowsIsNotRecorded()
    {
        await using var world = await SubmissionWorld.CreateAsync(gateOpen: false, recognizer: new FakeRecognizer());

        var outcome = await world.Service.SubmitRecoverySampleAsync(SubmissionWorld.Domain, 99, TestContext.Current.CancellationToken);

        Assert.Equal((SubmissionKind.NotRecorded, BatchOutcome.AuthorUnknown, 0L), (outcome.Kind, outcome.Failure, await world.BatchCountAsync()));
    }
}
