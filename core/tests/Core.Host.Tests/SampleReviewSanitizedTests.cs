using System.Net;
using Core.Host.Screens;
using Core.Host.Submissions;
using Core.Host.Tests.Analysis;
using Core.Host.Tests.Submissions;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests;

/// <summary>
/// The review of the sample reads the pseudonymized text of each item, which the sanitization treated first (#842, issues 98 and 939): only whoever the domain of the batch is granted to
/// reads it, the read is recorded in the chain, every item of the batch already has its sanitized text when the sample is drawn, and what the sanitization removed is shown by the marker
/// of its kind.
/// </summary>
[Trait("Category", "Database")]
public sealed class SampleReviewSanitizedTests
{
    private const string Read = "pseudonymized_text_read,content_read";

    /// <summary>The access of the clearance to each item the system wrote, recorded by the system.</summary>
    private const string Cleared = "-,item_cleared,content_read";

    [DatabaseFact]
    public async Task PseudonymizedTextIsReadOnlyWithTheGrantAndTheReadIsRecorded()
    {
        await using var world = await SampleReviewWorld.StartAsync();
        await world.DrawAndReviewAsync(reviewed: 0);

        var refused = await world.GetAsync(world.ReviewRoute, world.Stranger);
        var readsAfterTheRefusal = await ReadsAsync(world);
        var page = await world.GetAsync(world.ReviewRoute, world.Curator);

        Assert.Equal(HttpStatusCode.NotFound, refused.Status);
        Assert.Equal([Cleared, Cleared, Cleared, Cleared], readsAfterTheRefusal);
        Assert.DoesNotContain("ZQXTEXTO", refused.Page, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, page.Status);
        Assert.Equal([Cleared, Cleared, Cleared, Cleared, $"{world.Curator},{Read}", $"{world.Curator},{Read}"], (await ReadsAsync(world)).Order(StringComparer.Ordinal));
    }

    [DatabaseFact]
    public async Task SampleIsDrawnOnlyAfterEveryItemIsSanitized()
    {
        await using var world = await SampleReviewWorld.StartAsync(messages: 4);
        await world.DrawAndReviewAsync(reviewed: 0);

        var page = await world.GetAsync(world.ReviewRoute, world.Curator);

        Assert.Equal(
            ["4", "0"],
            [.. await world.Submissions.StoredAsync("SELECT count(*)::text FROM content.item_text"),
             .. await world.Submissions.StoredAsync("SELECT count(*)::text FROM content.item_text WHERE sanitized_text IS NULL")]);
        Assert.Equal(2, Occurrences(page.Page, SampleTexts.VersionOf(CompositionRoot.StepsOf().Version)));
        Assert.DoesNotContain(SampleTexts.Absent, page.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task SampleReviewShowsTheVersionOfTheStepsThatSanitizedTheText()
    {
        await using var world = await SampleReviewWorld.StartAsync();
        await world.DrawAndReviewAsync(reviewed: 0);

        var page = await world.GetAsync(world.ReviewRoute, world.Curator);

        Assert.Equal(2, Occurrences(page.Page, $"Texto pseudonimizado, sanitizado pela versão {CompositionRoot.StepsOf().Version} da lista de passos."));
    }

    [DatabaseFact]
    public async Task BatchWhoseSanitizationFailedHasNoItemAndItsDrawIsRefused()
    {
        await using var world = await SampleReviewWorld.StartAsync(messages: 4);
        var submissions = world.Submissions;
        var intake = SubmissionWorld.Intake(1_000_000, OriginConditions.Of([SubmissionWorld.Loosest]), submissions.Content, submissions.DataSource);
        var failing = intake with { Cleaner = SanitizingStep.FailingAt(2).Alone() };
        var service = new SubmissionService(failing, submissions.Batches, submissions.DataSource, new SubmissionLog());
        var content = SubmissionWorld.Messages(("ZQXUM", "ZQXOUTRO01"), ("ZQXDOIS", "ZQXOUTRO02"), ("ZQXUM", "ZQXOUTRO03"));
        var outcome = await service.SubmitAsync(SubmissionWorld.Request(content), TestContext.Current.CancellationToken);
        var rejected = outcome.Batch!.Value;

        var drawn = await world.PostAsync($"/lotes/{rejected}/amostra", world.Curator);

        Assert.EndsWith($"?{SampleReviewScreen.ResultKey}={SampleReviewScreen.RefusedMark}", drawn.Location, StringComparison.Ordinal);
        Assert.Equal(["0"], await submissions.StoredAsync($"SELECT count(*)::text FROM content.item_text WHERE batch_id = {rejected}"));
        var held = await world.StateAsync(rejected);
        Assert.Equal(BatchState.Rejected, held!.State);
        Assert.Null(held.Sample);
    }

    [DatabaseFact]
    public async Task SampleReviewShowsThePseudonymizedTextWithTheTypedMarkerOfTheSanitization()
    {
        await using var world = await SampleReviewWorld.StartAsync(recognizer: AnsweringRecognizer.FindingRemoved());
        await world.DrawAndReviewAsync(reviewed: 0);

        var page = await world.GetAsync(world.ReviewRoute, world.Curator);

        Assert.Equal(HttpStatusCode.OK, page.Status);
        Assert.Equal(2, Occurrences(page.Page, "[dado]QXTEXTO"));
        Assert.DoesNotContain("ZQXTEXTO", page.Page, StringComparison.Ordinal);
        Assert.Contains(SampleTexts.VersionOf(CompositionRoot.StepsOf().Version), page.Page, StringComparison.Ordinal);
    }

    /// <summary>Who read which text of the items, and why, one line per read, as the owner sees the chain.</summary>
    private static Task<IReadOnlyList<string>> ReadsAsync(SampleReviewWorld world) =>
        world.Submissions.Database.FirstColumnAsOwnerAsync(
            "SELECT coalesce(actor_person_id::text, '-') || ',' || step || ',' || reason FROM public.custody_event WHERE item_kind = 'item_text' ORDER BY item_id");

    private static int Occurrences(string page, string text) => page.Split(text).Length - 1;
}
