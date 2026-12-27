using Core.Persistence.Content;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// The answer of the database to whether the sample of a batch has the pseudonymized text up to a place: it speaks only of a batch of the domain the session declared, a batch that is not there
/// is no sample with the text, a session that declared no domain learns nothing, no place at all asks nothing, and an item emptied since the draw is no text to show and does not hold
/// the review back. The statement of the approval itself asks it, so that an item that loses the text after the reading still keeps the batch out, and a mark that writes nothing is
/// told by the places up to it only.
/// </summary>
[Trait("Category", "Database")]
public sealed class SamplePseudonymizedAnswerTests
{
    private const int OtherDomain = 2;

    private const string Answer = "SELECT public.batch_sample_pseudonymized(@id, @domain, @upto)";

    /// <summary>Takes the pseudonymized text away from the item at one place of the sample, as an item written before the pseudonymization had none.</summary>
    private const string StripAt =
        "ALTER TABLE content.item_text DISABLE TRIGGER USER; UPDATE content.item_text SET pseudonymized_text = NULL "
        + "WHERE id = (string_to_array((SELECT review_sample FROM content.ingestion_batch WHERE id = @id), ',')::bigint[])[@place]; "
        + "ALTER TABLE content.item_text ENABLE TRIGGER USER";

    /// <summary>Empties the item at one place of the sample, with the columns the emptying of the system clears.</summary>
    private const string EmptyAt =
        "ALTER TABLE content.item_text DISABLE TRIGGER USER; UPDATE content.item_text SET emptied_at = now(), raw_text = NULL, sanitized_text = NULL, pseudonymized_text = NULL, "
        + "occurrences = NULL, removed_passages = 0, pseudonymized_passages = 0, preserved_passages = 0, sanitization_version = NULL, sanitization_trail = NULL, "
        + "sanitization_counts = NULL, sanitization_untreated = NULL, dek_epoch = NULL, dek_wrapped = NULL "
        + "WHERE id = (string_to_array((SELECT review_sample FROM content.ingestion_batch WHERE id = @id), ',')::bigint[])[@place]; "
        + "ALTER TABLE content.item_text ENABLE TRIGGER USER";

    [DatabaseFact]
    public async Task TheAnswerAboutABatchOfAnotherDomainIsFalseToASessionOfThisDomain()
    {
        await using var world = await BatchesWorld.CreateAsync();
        var batch = await DrawnAsync(world, OtherDomain);

        var asked = await world.InDomainAsync(IngestionWorld.Domain, Answer, ("id", batch), ("domain", OtherDomain), ("upto", 3));
        var own = await world.InDomainAsync(OtherDomain, Answer, ("id", batch), ("domain", OtherDomain), ("upto", 3));

        Assert.Equal((false, true), ((bool)asked!, (bool)own!));
    }

    [DatabaseFact]
    public async Task TheAnswerAboutABatchOfAnotherDomainIsFalseEvenAskedAsOfTheDomainOfTheSession()
    {
        await using var world = await BatchesWorld.CreateAsync();
        var batch = await DrawnAsync(world, OtherDomain);

        var asked = await world.InDomainAsync(IngestionWorld.Domain, Answer, ("id", batch), ("domain", IngestionWorld.Domain), ("upto", 3));

        Assert.False((bool)asked!);
    }

    [DatabaseFact]
    public async Task TheAnswerToASessionThatDeclaredNoDomainIsFalse()
    {
        await using var world = await BatchesWorld.CreateAsync();
        var batch = await DrawnAsync(world, IngestionWorld.Domain);

        var asked = await world.AsSuperuserAsync(Answer, ("id", batch), ("domain", IngestionWorld.Domain), ("upto", 3));

        Assert.False((bool)asked!);
    }

    [DatabaseFact]
    public async Task TheAnswerAboutABatchThatIsNotThereIsFalse()
    {
        await using var world = await BatchesWorld.CreateAsync();

        var asked = await world.InDomainAsync(IngestionWorld.Domain, Answer, ("id", 999_999L), ("domain", IngestionWorld.Domain), ("upto", 3));

        Assert.False((bool)asked!);
    }

    [DatabaseFact]
    public async Task NoPlaceAtAllOfABatchOfTheDomainIsAnsweredTrueEvenWithItsFirstItemWithoutTheText()
    {
        await using var world = await BatchesWorld.CreateAsync();
        var batch = await DrawnAsync(world, IngestionWorld.Domain);
        _ = await world.AsSuperuserAsync(StripAt, ("id", batch), ("place", 1));

        var none = await world.InDomainAsync(IngestionWorld.Domain, Answer, ("id", batch), ("domain", IngestionWorld.Domain), ("upto", 0));
        var first = await world.InDomainAsync(IngestionWorld.Domain, Answer, ("id", batch), ("domain", IngestionWorld.Domain), ("upto", 1));

        Assert.Equal((true, false), ((bool)none!, (bool)first!));
    }

    [DatabaseFact]
    public async Task AnItemEmptiedSinceTheDrawDoesNotHoldTheMarksOfTheSampleBack()
    {
        await using var world = await BatchesWorld.CreateAsync();
        var batch = await DrawnAsync(world, IngestionWorld.Domain);
        _ = await world.AsSuperuserAsync(EmptyAt, ("id", batch), ("place", 2));
        var marks = new SampleMarks(world.DataSource);

        var outcomes = new List<BatchReviewOutcome>();
        for (var place = 1; place <= 3; place++)
        {
            outcomes.Add((await marks.MarkAsync(new BatchMarking(IngestionWorld.Domain, batch, IngestionWorld.Person, place), TestContext.Current.CancellationToken)).Outcome);
        }

        Assert.Equal([BatchReviewOutcome.Marked, BatchReviewOutcome.Marked, BatchReviewOutcome.Marked], outcomes);
    }

    [DatabaseFact]
    public async Task AMarkRepeatedIsAlreadyMarkedEvenWithAnItemWithoutTheTextLaterInTheSample()
    {
        await using var world = await BatchesWorld.CreateAsync();
        var batch = await DrawnAsync(world, IngestionWorld.Domain);
        _ = await world.AsSuperuserAsync(StripAt, ("id", batch), ("place", 3));
        var marks = new SampleMarks(world.DataSource);
        var marking = new BatchMarking(IngestionWorld.Domain, batch, IngestionWorld.Person, 1);

        var first = await marks.MarkAsync(marking, TestContext.Current.CancellationToken);
        var repeated = await marks.MarkAsync(marking, TestContext.Current.CancellationToken);

        Assert.Equal((BatchReviewOutcome.Marked, BatchReviewOutcome.AlreadyMarked), (first.Outcome, repeated.Outcome));
    }

    [DatabaseFact]
    public async Task TheStatementOfTheApprovalItselfChangesNoBatchWhoseSampleHasAnItemWithoutTheText()
    {
        await using var world = await BatchesWorld.CreateAsync();
        var batch = await DrawnAsync(world, IngestionWorld.Domain);
        _ = await world.AsSuperuserAsync(StripAt, ("id", batch), ("place", 3));
        var approval = $"WITH changed AS ({ContentQueries.CloseBatchApproval} RETURNING id) SELECT count(*) FROM changed";

        var changed = await world.InDomainAsync(IngestionWorld.Domain, approval, ("id", batch), ("reviewer", IngestionWorld.Person));

        Assert.Equal(0L, (long)changed!);
    }

    private static async Task<long> DrawnAsync(BatchesWorld world, int domain)
    {
        var batch = await IngestionWorld.OpenFileAsync(world, domain, 'c');
        for (var item = 0; item < 3; item++)
        {
            _ = await world.InDomainAsync(domain, IngestionWorld.PseudonymizedItem, ("domain", domain), ("batch", batch));
        }

        await ReviewedBatches.EndSubmissionAsync(world.DataSource, domain, batch, IngestionWorld.Person);
        var drawn = await new BatchReviews(world.DataSource, 3).DrawAsync(new BatchSampling(domain, batch, IngestionWorld.Person), TestContext.Current.CancellationToken);
        Assert.Equal(BatchReviewOutcome.Drawn, drawn.Outcome);
        return batch;
    }
}
