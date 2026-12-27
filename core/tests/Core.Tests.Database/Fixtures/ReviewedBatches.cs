using Core.Persistence.Content;
using Core.Persistence.Custody;
using Core.Persistence.Ingestion;
using Npgsql;

namespace Core.Persistence.Tests.Fixtures;

/// <summary>
/// A batch that went through the review that accepts it, for the tests that are not about the review: the sample is drawn, each place of it is marked in order, and it is reviewed with
/// nothing found, by an active person, as the rule demands. The marks stop at the first item without the pseudonymized text, as the review stops there, so that the database still
/// refuses to accept that batch (issue 946). A batch whose submission did not record its end records it first. A batch that is not there, is closed or was sampled already is left as
/// it is, so that a test about those cases still meets them.
/// </summary>
public static class ReviewedBatches
{
    /// <summary>Records in the chain that the submission of the batch ended, as the submission does after its last item.</summary>
    /// <param name="dataSource">The data source with the credential of the application.</param>
    /// <param name="domainId">The domain of the batch.</param>
    /// <param name="batchId">The batch, open.</param>
    /// <param name="submitterId">An active person.</param>
    public static async Task EndSubmissionAsync(NpgsqlDataSource dataSource, int domainId, long batchId, long submitterId)
    {
        var ended = await new IngestionBatches(dataSource, TestConditions.Known)
            .SanitizedAsync(new BatchClosing(domainId, batchId, CustodyAuthor.Person(submitterId)), new string('a', 64), TestContext.Current.CancellationToken);
        Assert.Equal(CustodyOutcome.Appended, ended?.Outcome);
    }

    /// <summary>Draws the sample of the batch, marks its places up to the first item without the pseudonymized text and records a review that found nothing.</summary>
    /// <param name="dataSource">The data source with the credential of the application.</param>
    /// <param name="domainId">The domain of the batch.</param>
    /// <param name="batchId">The batch, open.</param>
    /// <param name="reviewerId">An active person.</param>
    public static async Task ReviewCleanAsync(NpgsqlDataSource dataSource, int domainId, long batchId, long reviewerId)
    {
        var reviews = new BatchReviews(dataSource, 3);
        if (await reviews.ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), domainId, batchId, TestContext.Current.CancellationToken) is { Unfinished: true })
        {
            await EndSubmissionAsync(dataSource, domainId, batchId, reviewerId);
        }

        var drawn = await reviews.DrawAsync(new BatchSampling(domainId, batchId, reviewerId), TestContext.Current.CancellationToken);
        if (drawn.Outcome == BatchReviewOutcome.Drawn)
        {
            var marks = new SampleMarks(dataSource);
            var place = 1;
            while (place <= drawn.Sample!.Count
                && (await marks.MarkAsync(new BatchMarking(domainId, batchId, reviewerId, place), TestContext.Current.CancellationToken)).Outcome == BatchReviewOutcome.Marked)
            {
                place++;
            }

            var reviewed = await reviews.ReviewAsync(new BatchReviewing(domainId, batchId, reviewerId), TestContext.Current.CancellationToken);
            Assert.Equal(BatchReviewOutcome.Reviewed, reviewed.Outcome);
        }
    }
}
