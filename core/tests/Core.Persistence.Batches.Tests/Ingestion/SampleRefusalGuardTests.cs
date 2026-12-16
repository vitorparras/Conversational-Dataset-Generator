using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// The database tells the review that stops at an item without the pseudonymized text apart from a finding of personal data (issue 946), on the statement of the review itself with
/// the events it needs: review_refused holds only with the finding sem_pseudonimizado and that finding only with review_refused, at the first item of the sample without the text and
/// with the motive of that refusal, which no other rejection takes; the combinations of before hold as they did.
/// </summary>
[Trait("Category", "Database")]
public sealed class SampleRefusalGuardTests
{
    private const string WithoutEvent = "CE005";
    private const string Absent = "sem_pseudonimizado";
    private const string AbsentMotive = "sample_item_not_pseudonymized";
    private const string WithheldMotive = "sample_item_withheld";
    private const string MotiveConstraint = "ingestion_batch_refusal_motive";
    private const string Personal = "contact_not_treated";
    private const string PersonalMotive = "review_found_personal_data";
    private const string EventMissing = "a batch changes only with the event of the change, with the same outcome and motive, in the same transaction";
    private const string NotTheFirst = "a review stops at an item without the pseudonymized text only at the first such item of the sample, and rejects the batch with the motive of that";

    private const string Events =
        "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason) VALUES (@person, 'ingestion_batch', @id, 'batch_reviewed', @reason); "
        + "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason, reference) VALUES (@person, 'ingestion_batch', @id, 'batch_closed', 'batch_rejected', @motive)";

    private const string ClosingEvent =
        "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason, reference) VALUES (@person, 'ingestion_batch', @id, 'batch_closed', 'batch_rejected', @motive)";

    private const string Close = "UPDATE content.ingestion_batch SET state = 'rejected', motive = @motive WHERE id = @id RETURNING state";

    private const string Review =
        "UPDATE content.ingestion_batch SET reviewed_by = @person, review_finding = @finding, finding_position = @place, state = 'rejected', motive = @motive WHERE id = @id RETURNING state";

    /// <summary>Takes the pseudonymized text away from the item at one place of the sample, as an item written before the pseudonymization had none.</summary>
    private const string StripAt =
        "ALTER TABLE content.item_text DISABLE TRIGGER USER; UPDATE content.item_text SET pseudonymized_text = NULL "
        + "WHERE id = (string_to_array((SELECT review_sample FROM content.ingestion_batch WHERE id = @id), ',')::bigint[])[@place]; "
        + "ALTER TABLE content.item_text ENABLE TRIGGER USER";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task TheRefusalAtTheFirstItemWithoutTheTextRejectsTheBatch()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await DrawnAsync(world, marked: 1, stripped: [2]);

        var state = await ReviewAsync(world, batch, "review_refused", Absent, 2, AbsentMotive);

        Assert.Equal("rejected", state);
    }

    [DatabaseFact]
    public async Task AFindingOfPersonalDataWithItsReasonRejectsTheBatchAsBefore()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await DrawnAsync(world, marked: 1, stripped: [2]);

        var state = await ReviewAsync(world, batch, "review_found", Personal, 1, PersonalMotive);

        Assert.Equal("rejected", state);
    }

    [DatabaseTheory]
    [InlineData("review_found", Absent, 2, AbsentMotive)]
    [InlineData("review_refused", Personal, 1, PersonalMotive)]
    [InlineData("review_refused", Personal, 2, AbsentMotive)]
    [InlineData("review_clean", Personal, 1, PersonalMotive)]
    [InlineData("review_clean", Absent, 2, AbsentMotive)]
    public async Task AReasonThatIsNotTheOneOfTheFindingIsRefused(string reason, string finding, int place, string motive)
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await DrawnAsync(world, marked: 1, stripped: [2]);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => ReviewAsync(world, batch, reason, finding, place, motive));

        Assert.Equal((WithoutEvent, EventMissing), (refused.SqlState, refused.MessageText));
    }

    [DatabaseTheory]
    [InlineData(1, AbsentMotive)]
    [InlineData(2, PersonalMotive)]
    public async Task TheRefusalAtAnItemWithTheTextOrWithAnotherMotiveIsRefused(int place, string motive)
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await DrawnAsync(world, marked: 1, stripped: [2]);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => ReviewAsync(world, batch, "review_refused", Absent, place, motive));

        Assert.Equal((WithoutEvent, NotTheFirst), (refused.SqlState, refused.MessageText));
    }

    [DatabaseFact]
    public async Task TheRefusalAtAnItemWithoutTheTextThatIsNotTheFirstSuchIsRefused()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await DrawnAsync(world, marked: 2, stripped: [1, 2]);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => ReviewAsync(world, batch, "review_refused", Absent, 2, AbsentMotive));

        Assert.Equal((WithoutEvent, NotTheFirst), (refused.SqlState, refused.MessageText));
    }

    [DatabaseTheory]
    [InlineData(AbsentMotive)]
    [InlineData(WithheldMotive)]
    public async Task AFindingOfPersonalDataWithTheMotiveOfARefusalIsRefused(string motive)
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await DrawnAsync(world, marked: 1, stripped: [2]);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => ReviewAsync(world, batch, "review_found", Personal, 1, motive));

        Assert.Equal((PostgresErrorCodes.CheckViolation, MotiveConstraint), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseTheory]
    [InlineData(AbsentMotive)]
    [InlineData(WithheldMotive)]
    public async Task ARejectionWithoutAReviewWithTheMotiveOfARefusalIsRefused(string motive)
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);

        var refused = await Assert.ThrowsAsync<PostgresException>(
            () => world.InDomainAfterAsync(ClosingEvent, IngestionWorld.Domain, Close, ("id", batch), ("person", IngestionWorld.Person), ("motive", motive)));

        Assert.Equal((PostgresErrorCodes.CheckViolation, MotiveConstraint), (refused.SqlState, refused.ConstraintName));
    }

    private static Task<object?> ReviewAsync(ContentWorld world, long batch, string reason, string finding, int place, string motive) =>
        world.InDomainAfterAsync(
            Events, IngestionWorld.Domain, Review, ("id", batch), ("person", IngestionWorld.Person), ("reason", reason), ("finding", finding), ("place", place), ("motive", motive));

    /// <summary>A batch of three items with the text, drawn whole and marked up to the place given; then the items at the places given lose the text, as items written before it.</summary>
    private static async Task<long> DrawnAsync(ContentWorld world, int marked, int[] stripped)
    {
        var batch = await IngestionWorld.OpenAsync(world);
        for (var item = 0; item < 3; item++)
        {
            _ = Assert.NotNull((await world.RealWriter.AddPseudonymizedItemAsync(IngestionWorld.Domain, batch, PseudonymizedTexts.Holding(PseudonymizedTexts.Draw(1)), Token)).ItemId);
        }

        Assert.Equal(BatchReviewOutcome.Drawn, (await new BatchReviews(world.DataSource, 3).DrawAsync(new BatchSampling(IngestionWorld.Domain, batch, IngestionWorld.Person), Token)).Outcome);
        var marks = new SampleMarks(world.DataSource);
        for (var place = 1; place <= marked; place++)
        {
            Assert.Equal(BatchReviewOutcome.Marked, (await marks.MarkAsync(new BatchMarking(IngestionWorld.Domain, batch, IngestionWorld.Person, place), Token)).Outcome);
        }

        foreach (var place in stripped)
        {
            Assert.Equal(1, await world.AsSuperuserAsync(StripAt, ("id", batch), ("place", place)));
        }

        return batch;
    }
}
