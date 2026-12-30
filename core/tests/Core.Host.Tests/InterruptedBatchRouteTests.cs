using System.Net;
using Core.Host.Submissions;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Custody;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests;

/// <summary>
/// A batch whose submission stopped between two groups of items, behind the real gates: the screens say it was interrupted and what to do, no sample is drawn for it, and the curation
/// rejects it in its own name. A batch still being written is never told interrupted nor rejected there.
/// </summary>
[Trait("Category", "Database")]
public sealed class InterruptedBatchRouteTests
{
    private const string Interrupted = "Envio interrompido";
    private const string Recording = "Gravando";
    private const string Advice = "A gravação parou no meio, e o lote guarda só parte do material. Rejeite o lote, na revisão da amostra, e envie o arquivo de novo.";
    private const string Reject = "Rejeitar o lote interrompido";
    private const string Draw = "Sortear a amostra";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ABatchStoppedBetweenTwoGroupsIsToldInterruptedAndNoSampleIsDrawnForIt()
    {
        await using var world = await SampleReviewWorld.StartAsync();
        var (batch, _) = await SubmissionGroupsTests.FallenBetweenTwoGroupsAsync(world.Submissions);

        var listed = await world.GetAsync("/lotes", world.Curator);
        var detail = await world.GetAsync($"/lotes/{batch}", world.Curator);
        var review = await world.GetAsync(SampleReviewWorld.RouteOf(batch), world.Curator);
        var drawn = await world.PostAsync($"/lotes/{batch}/amostra", world.Curator);

        Assert.All([listed, detail, review], reply => Assert.Equal((HttpStatusCode.OK, true, true), (reply.Status, Says(reply, Interrupted), Says(reply, Advice))));
        Assert.Equal((true, false), (Says(review, Reject), Says(review, Draw)));
        Assert.Equal((HttpStatusCode.SeeOther, "open,-,-,-"), (drawn.Status, await StateAsync(world, batch)));
        Assert.EndsWith("resultado=recusado", drawn.Location, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task TheCurationRejectsTheInterruptedBatchInItsOwnNameAndNoItemStays()
    {
        await using var world = await SampleReviewWorld.StartAsync();
        var (batch, _) = await SubmissionGroupsTests.FallenBetweenTwoGroupsAsync(world.Submissions);

        var stranger = await world.PostAsync(RouteOf(batch), world.Stranger);
        var untouched = await StateAsync(world, batch);
        var rejected = await world.PostAsync(RouteOf(batch), world.Curator);
        var detail = await world.GetAsync($"/lotes/{batch}", world.Curator);

        Assert.Equal((HttpStatusCode.NotFound, "open,-,-,-"), (stranger.Status, untouched));
        Assert.Equal((HttpStatusCode.SeeOther, $"/lotes/{batch}"), (rejected.Status, rejected.Location));
        Assert.Equal($"rejected,submission_interrupted,-,{world.Curator}", await StateAsync(world, batch));
        Assert.Equal(0L, await ItemsAsync(world, batch));
        Assert.True(Says(detail, "Envie o arquivo de novo."));
    }

    [DatabaseFact]
    public async Task AnInterruptedBatchSampledBeforeTheRefusalOpensNoItemAndIsRejectedTheSameWay()
    {
        await using var world = await SampleReviewWorld.StartAsync();
        var (batch, _) = await SubmissionGroupsTests.FallenBetweenTwoGroupsAsync(world.Submissions);
        await SampledBeforeAsync(world, batch);

        var review = await world.GetAsync(SampleReviewWorld.RouteOf(batch), world.Curator);
        var rejected = await world.PostAsync(RouteOf(batch), world.Curator);

        Assert.Equal((HttpStatusCode.OK, true, false), (review.Status, Says(review, Reject), Says(review, " viu ")));
        Assert.Equal(HttpStatusCode.SeeOther, rejected.Status);
        Assert.StartsWith("rejected,submission_interrupted,", await StateAsync(world, batch), StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ABatchStillBeingWrittenIsToldSoIsNotRejectedAndCanBeReviewedOnceItEnds()
    {
        await using var world = await SampleReviewWorld.StartAsync();
        var held = new WaitingRecognizer();
        var submitting = SubmitAsync(world, held);
        await held.Asked.WaitAsync(TimeSpan.FromMinutes(1), Token);
        var batch = await LastBatchAsync(world);

        var listed = await world.GetAsync("/lotes", world.Curator);
        var review = await world.GetAsync(SampleReviewWorld.RouteOf(batch), world.Curator);
        var refused = await world.PostAsync(RouteOf(batch), world.Curator);
        var during = await StateAsync(world, batch);
        held.Release();
        var outcome = await submitting;
        var after = await world.GetAsync(SampleReviewWorld.RouteOf(batch), world.Curator);

        Assert.Equal((true, false), (Says(listed, Recording), Says(listed, Interrupted)));
        Assert.Equal((true, false, false), (Says(review, Recording), Says(review, Reject), Says(review, Draw)));
        Assert.Equal((HttpStatusCode.SeeOther, "open,-,-,-"), (refused.Status, during));
        Assert.Equal((SubmissionKind.Done, (long?)batch, true), (outcome.Kind, outcome.Batch, Says(after, Draw)));
    }

    // The rehearsal of the recovery submits from a process of its own, whose submission the list does not hold: the batch may be rejected while it is written.
    [DatabaseFact]
    public async Task ABatchRejectedWhileAnotherProcessWritesItKeepsNoItemAndThatSubmissionFails()
    {
        await using var world = await SampleReviewWorld.StartAsync();
        var held = new WaitingRecognizer();
        var submitting = SubmitAsync(world, held, new RunningSubmissions());
        await held.Asked.WaitAsync(TimeSpan.FromMinutes(1), Token);
        var batch = await LastBatchAsync(world);

        _ = await world.PostAsync(RouteOf(batch), world.Curator);
        held.Release();
        var outcome = await submitting;

        Assert.NotEqual(SubmissionKind.Done, outcome.Kind);
        Assert.Equal(($"rejected,submission_interrupted,-,{world.Curator}", 0L), (await StateAsync(world, batch), await ItemsAsync(world, batch)));
    }

    // The end of the submission is written and not yet committed when the route reads the batch: the rejection waits for it at the chain and reads the batch again.
    [DatabaseFact]
    public async Task ABatchWhoseSubmissionEndsWhileItIsRejectedStaysOpenAndThePersonIsTakenToIt()
    {
        await using var world = await SampleReviewWorld.StartAsync();
        var (batch, _) = await SubmissionGroupsTests.FallenBetweenTwoGroupsAsync(world.Submissions);
        Task<Reply> rejecting;
        await using (var ending = await ContentTransaction.BeginAsync(world.Submissions.DataSource, ContentActor.Of(SystemWork.GuaranteeCheck), SubmissionWorld.Domain, Token))
        {
            await using var ended = ending.CreateCommand(
                "INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason, reference) "
                + "VALUES (true, 'ingestion_batch', @batch, 'batch_sanitized', 'administrative_act', repeat('0', 64))");
            _ = ended.Parameters.AddWithValue("batch", batch);
            _ = await ended.ExecuteNonQueryAsync(Token);
            rejecting = world.PostAsync(RouteOf(batch), world.Curator);
            await world.WaitingForTheTurnAsync(1);
            await ending.CommitAsync(Token);
        }

        var answered = await rejecting;

        Assert.Equal((HttpStatusCode.SeeOther, $"/lotes/{batch}", "open,-,-,-"), (answered.Status, answered.Location, await StateAsync(world, batch)));
        Assert.Equal((long)SubmissionSwapping.GroupSize, await ItemsAsync(world, batch));
    }

    /// <summary>Draws the first item of the batch as it could be drawn before the database refused it.</summary>
    private static async Task SampledBeforeAsync(SampleReviewWorld world, long batch)
    {
        var database = world.Submissions.Database;
        await database.RunAsOwnerAsync("ALTER TABLE content.ingestion_batch DISABLE TRIGGER batch_waits_for_its_submission");
        await database.ExecuteAsSuperuserAsync(
            "SELECT set_config('app.actor', 'system:copy', true), set_config('app.domain', (SELECT domain_id::text FROM content.ingestion_batch WHERE id = @batch), true); "
            + "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason) VALUES (@person, 'ingestion_batch', @batch, 'batch_sampled', 'administrative_act'); "
            + "UPDATE content.ingestion_batch SET review_sample = (SELECT min(id)::text FROM content.item_text WHERE batch_id = @batch) WHERE id = @batch",
            ("batch", batch),
            ("person", world.Curator));
        await database.RunAsOwnerAsync("ALTER TABLE content.ingestion_batch ENABLE ALWAYS TRIGGER batch_waits_for_its_submission");
    }

    private static string RouteOf(long batch) => $"/lotes/{batch}/interrompido";

    private static bool Says(Reply reply, string words) => reply.Page.Contains(words, StringComparison.Ordinal);

    private static Task<SubmissionOutcome> SubmitAsync(SampleReviewWorld world, WaitingRecognizer held, RunningSubmissions? running = null)
    {
        var submissions = world.Submissions;
        var conditions = OriginConditions.Of([SubmissionWorld.Strictest, "zqx_media", SubmissionWorld.Loosest]);
        var intake = SubmissionWorld.Intake(1_000_000, conditions, submissions.Content, submissions.DataSource, recognizer: held) with { Running = running ?? world.Running };
        return new SubmissionService(intake, submissions.Batches, submissions.DataSource, submissions.Log)
            .SubmitAsync(SubmissionWorld.Request(SubmissionWorld.Messages(("ZQXANA", "ZQXOUTROTEXTO"))), Token);
    }

    private static async Task<long> LastBatchAsync(SampleReviewWorld world) =>
        long.Parse(Assert.Single(await world.Submissions.StoredAsync("SELECT max(id)::text FROM content.ingestion_batch")), System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The state of the batch, its motive, its sample and the person the chain says closed it.</summary>
    private static async Task<string> StateAsync(SampleReviewWorld world, long batch) =>
        Assert.Single(await world.Submissions.StoredAsync(string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"SELECT b.state || ',' || coalesce(b.motive, '-') || ',' || coalesce(b.review_sample, '-') || ',' || coalesce((SELECT e.actor_person_id::text FROM public.custody_event e "
            + $"WHERE e.item_kind = 'ingestion_batch' AND e.item_id = b.id AND e.step = 'batch_closed'), '-') FROM content.ingestion_batch b WHERE b.id = {batch}")));

    private static async Task<long> ItemsAsync(SampleReviewWorld world, long batch) =>
        long.Parse(
            Assert.Single(await world.Submissions.StoredAsync(string.Create(
                System.Globalization.CultureInfo.InvariantCulture, $"SELECT count(*)::text FROM content.item_text WHERE batch_id = {batch}"))),
            System.Globalization.CultureInfo.InvariantCulture);
}
