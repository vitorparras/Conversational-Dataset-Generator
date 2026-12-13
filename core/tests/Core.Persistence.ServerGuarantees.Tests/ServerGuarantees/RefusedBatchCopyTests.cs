using Core.Persistence.Content;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>
/// The batch whose review stopped at an item without the pseudonymized text goes in the copy and comes back as it was (issue 946): rejected with the motive of that refusal, the finding
/// and its place kept, the reason review_refused in the chain, and the chain of the restored database verifies.
/// </summary>
[Trait("Category", "Database")]
public sealed class RefusedBatchCopyTests
{
    private const string Reasons = "SELECT reason FROM public.custody_event WHERE step = 'batch_reviewed' ORDER BY sequence";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ARefusedBatchComesBackFromTheCopyRejectedWithItsReasonAndTheChainVerifies()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: RefusedAsync);
        await using var restored = await RestoredCopy.LoadAsync(copied);

        var held = await new IngestionBatches(restored.App, TestConditions.Known).ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, 3, Token);
        var review = await new BatchReviews(restored.App, 3).ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, 3, Token);
        var verified = await new CustodyVerifier(restored.App, TimeProvider.System).VerifyAsync(Token);

        Assert.Equal(new IngestionBatch(BatchState.Rejected, "sample_item_not_pseudonymized", 1, TestConditions.Strictest), held);
        Assert.Equal(("sem_pseudonimizado", 1), (review!.Finding, review.FindingPosition));
        Assert.Equal(["review_refused"], await restored.Database.FirstColumnAsOwnerAsync(Reasons));
        Assert.True(verified.Passed);
    }

    /// <summary>The third batch, with two items written before the pseudonymization, without the text, drawn whole and refused at the first of them.</summary>
    private static async Task RefusedAsync(FidelityWorld world)
    {
        await world.RunAsOwnerAsync(SeededGrants.FollowingTheRegistry);
        var opened = await new IngestionBatches(world.DataSource, TestConditions.Known).OpenAsync(new BatchOpening(1, 1), Token);
        Assert.Equal((BatchOutcome.Opened, 3L), (opened.Outcome, opened.BatchId));
        _ = await world.RealWriter.AddItemTextAsync(1, 3, ItemTexts.Of("texto do lote recusado zqx", "texto sanitizado do lote recusado zqx"), Token);
        _ = await world.RealWriter.AddItemTextAsync(1, 3, ItemTexts.Of("outro texto do lote recusado zqx", "outro texto sanitizado do lote recusado zqx"), Token);
        Assert.Equal(BatchReviewOutcome.Drawn, (await new BatchReviews(world.DataSource, 3).DrawAsync(new BatchSampling(1, 3, 1), Token)).Outcome);

        var refused = await new SampleRefusals(world.DataSource).RefuseAsync(new BatchRefusing(1, 3, 1, 1), Token);

        Assert.Equal(BatchReviewOutcome.Rejected, refused.Outcome);
    }
}
