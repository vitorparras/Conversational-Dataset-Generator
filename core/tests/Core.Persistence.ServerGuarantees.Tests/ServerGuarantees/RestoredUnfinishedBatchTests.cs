using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Custody;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>
/// A copy with a batch whose submission stopped in the middle, sampled before the database refused it, goes back whole: the load does not trip on the refusal, and in the database restored
/// the batch is still unfinished, still not accepted, and can be rejected.
/// </summary>
[Trait("Category", "Database")]
public sealed class RestoredUnfinishedBatchTests
{
    private const string Draw =
        "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason) VALUES (1, 'ingestion_batch', @id, 'batch_sampled', 'administrative_act'); "
        + "UPDATE content.ingestion_batch SET review_sample = @item WHERE id = @id";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ACopyWithAnInterruptedBatchIsRestoredAndTheBatchCanStillOnlyBeRejected()
    {
        long batch = 0;
        await using var copied = await CopiedWorld.CreateAsync(seed: async world => batch = await InterruptedAsync(world));
        await using var restored = await RestoredCopy.LoadAsync(copied);
        var register = new BatchRegister(restored.App);
        var batches = new IngestionBatches(restored.App, TestConditions.Known);

        var entry = await register.ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), [1], batch, Token);
        var approved = await new BatchApprovals(restored.App).ApproveAsync(new BatchApproval(1, batch, 1), Token);
        var rejected = await batches.RejectAsync(new BatchClosing(1, batch, CustodyAuthor.Person(1)), BatchMotives.SubmissionInterrupted, Token);

        Assert.Equal((BatchState.Open, true), (entry!.State, entry.Unfinished));
        Assert.Equal((BatchReviewOutcome.Unfinished, BatchOutcome.Rejected), (approved.Outcome, rejected.Outcome));
    }

    /// <summary>Opens a batch by a submission that wrote one item and stopped, and draws its sample as it could be drawn before.</summary>
    private static async Task<long> InterruptedAsync(FidelityWorld world)
    {
        await world.RunAsOwnerAsync(SeededGrants.FollowingTheRegistry);
        var receipt = new SubmissionReceipt(new string('a', 32), 10, new string('a', 64));
        var opening = new BatchOpening(1, 1, null, new SubmissionOpening(receipt, OriginDeclaration.Unknown));
        var opened = await new IngestionBatches(world.DataSource, TestConditions.Known).OpenAsync(opening, Token);
        var batch = opened.BatchId!.Value;
        var written = await world.RealWriter.AddPseudonymizedItemAsync(
            1, batch, ItemTexts.PseudonymizedItem("texto parcial zqx", "texto sanitizado parcial zqx", "texto pseudonimizado parcial zqx"), Token);
        await world.RunAsOwnerAsync("ALTER TABLE content.ingestion_batch DISABLE TRIGGER batch_waits_for_its_submission");
        _ = await world.InDomainAsync(1, Draw, ("id", batch), ("item", written.ItemId!.Value.ToString(CultureInfo.InvariantCulture)));
        await world.RunAsOwnerAsync("ALTER TABLE content.ingestion_batch ENABLE ALWAYS TRIGGER batch_waits_for_its_submission");
        return batch;
    }
}
