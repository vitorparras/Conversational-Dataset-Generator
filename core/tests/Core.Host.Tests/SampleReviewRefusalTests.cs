using System.Net;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests;

/// <summary>
/// The refusal of a batch whose sample has an item without the pseudonymized text (issue 946, point 7), at its route: a page of confirmation that says what the refusal does and asks no
/// kind, and a post that rejects the whole batch with a motive of its own only at the first item without the text, at a place the review reached; the server refuses it anywhere else, and
/// the finding of personal data still asks its kind.
/// </summary>
[Trait("Category", "Database")]
public sealed class SampleReviewRefusalTests
{
    /// <summary>Takes the pseudonymized text away from the item at one place of the sample, as an item written before the pseudonymization had none.</summary>
    internal const string StripAt =
        "ALTER TABLE content.item_text DISABLE TRIGGER USER; UPDATE content.item_text SET pseudonymized_text = NULL "
        + "WHERE id = (string_to_array((SELECT review_sample FROM content.ingestion_batch WHERE id = @id), ',')::bigint[])[@place]; "
        + "ALTER TABLE content.item_text ENABLE TRIGGER USER";

    [DatabaseFact]
    public async Task TheConfirmationSaysWhatTheRefusalDoesAndAsksNoKind()
    {
        await using var world = await SampleReviewWorld.StartAsync();
        await world.DrawAndReviewAsync(reviewed: 0);
        await StripAsync(world, 1);

        var confirmation = await world.GetAsync(world.RefusalRoute(1), world.Curator);

        Assert.Equal(HttpStatusCode.OK, confirmation.Status);
        Assert.Contains(
            "O item 1 da amostra não tem texto pseudonimizado, e o lote não pode ser aprovado com ele. Recusar apaga todos os itens do lote: nenhum entra no acervo. "
            + "Para aproveitar o material, o arquivo precisa ser reenviado, e ele volta num lote novo.",
            confirmation.Page,
            StringComparison.Ordinal);
        Assert.Contains($"action=\"{world.RefusalRoute(1)}\"", confirmation.Page, StringComparison.Ordinal);
        Assert.Contains("Recusar o lote inteiro", confirmation.Page, StringComparison.Ordinal);
        Assert.Contains($"href=\"{world.ReviewRoute}\"", confirmation.Page, StringComparison.Ordinal);
        Assert.Contains("Voltar à amostra sem recusar", confirmation.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("type=\"radio\"", confirmation.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("ZQXTEXTO", confirmation.Page, StringComparison.Ordinal);
        Assert.Equal(BatchState.Open, (await world.StateAsync())!.State);
    }

    [DatabaseFact]
    public async Task ARefusalAtTheFirstItemWithoutTheTextRejectsTheWholeBatchWithItsOwnMotiveAndNoKindAsked()
    {
        await using var world = await SampleReviewWorld.StartAsync();
        await world.DrawAndReviewAsync(reviewed: 1);
        await StripAsync(world, 2);

        var refused = await world.PostAsync(world.RefusalRoute(2), world.Curator);

        var held = (await world.StateAsync())!;
        Assert.Equal(HttpStatusCode.SeeOther, refused.Status);
        Assert.EndsWith($"?{SampleReviewScreen.ResultKey}={SampleReviewScreen.RejectedMark}", refused.Location, StringComparison.Ordinal);
        Assert.Equal((BatchState.Rejected, world.Curator, 2), (held.State, held.ReviewerId, held.FindingPosition));
        Assert.Equal("sample_item_not_pseudonymized", await MotiveAsync(world));
        Assert.Contains($"{world.Curator},batch_reviewed,review_refused", await world.StepsAsync("ingestion_batch"));
    }

    [DatabaseFact]
    public async Task ARefusalAtTheFirstItemOfTheSampleRejectsTheBatchAndTheReviewSaysItWasRefused()
    {
        await using var world = await SampleReviewWorld.StartAsync();
        await world.DrawAndReviewAsync(reviewed: 0);
        await StripAsync(world, 1);

        var before = await world.GetAsync(world.ReviewRoute, world.Curator);
        var refused = await world.PostAsync(world.RefusalRoute(1), world.Curator);
        var after = await world.GetAsync(world.ReviewRoute, world.Curator);

        Assert.Contains($"href=\"{world.RefusalRoute(1)}\"", before.Page, StringComparison.Ordinal);
        Assert.DoesNotContain($"{world.ReviewRoute}/aprovar", before.Page, StringComparison.Ordinal);
        Assert.EndsWith($"?{SampleReviewScreen.ResultKey}={SampleReviewScreen.RejectedMark}", refused.Location, StringComparison.Ordinal);
        Assert.Equal((BatchState.Rejected, 1), ((await world.StateAsync())!.State, (await world.StateAsync())!.FindingPosition));
        Assert.Contains(": o item 1 da amostra não tinha texto pseudonimizado.", after.Page, StringComparison.Ordinal);
        Assert.Contains("O lote já foi recusado.", after.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("Lote reprovado por", after.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("sem-pseudonimizado\"", after.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ARefusalOfASampleWhoseItemsAllHaveTheTextIsRefusedAndWritesNothing()
    {
        await using var world = await SampleReviewWorld.StartAsync();
        await world.DrawAndReviewAsync(reviewed: 0);

        var refused = await world.PostAsync(world.RefusalRoute(1), world.Curator);

        Assert.Equal(HttpStatusCode.SeeOther, refused.Status);
        Assert.EndsWith($"?{SampleReviewScreen.ResultKey}={SampleReviewScreen.RefusedMark}", refused.Location, StringComparison.Ordinal);
        Assert.Equal((BatchState.Open, null), ((await world.StateAsync())!.State, (await world.StateAsync())!.ReviewerId));
        Assert.DoesNotContain(await world.StepsAsync("ingestion_batch"), step => step.Contains("batch_reviewed", StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task ARefusalAtAnItemWithoutTheTextThatIsNotTheFirstIsRefusedEvenAtAPlaceTheReviewReached()
    {
        await using var world = await SampleReviewWorld.StartAsync();
        await world.DrawAndReviewAsync(reviewed: 1);
        await StripAsync(world, 1);
        await StripAsync(world, 2);

        var refused = await world.PostAsync(world.RefusalRoute(2), world.Curator);

        Assert.EndsWith($"?{SampleReviewScreen.ResultKey}={SampleReviewScreen.RefusedMark}", refused.Location, StringComparison.Ordinal);
        Assert.Equal(BatchState.Open, (await world.StateAsync())!.State);
    }

    [DatabaseFact]
    public async Task ARefusalAtAnItemTheReviewDidNotReachOrAtNoPlaceOfTheSampleIsRefusedAndWritesNothing()
    {
        await using var world = await SampleReviewWorld.StartAsync();
        await world.DrawAndReviewAsync(reviewed: 0);
        await StripAsync(world, 2);

        var notReached = await world.PostAsync(world.RefusalRoute(2), world.Curator);
        var noPlace = await world.PostAsync(world.RefusalRoute(0), world.Curator);

        Assert.Equal((HttpStatusCode.SeeOther, HttpStatusCode.SeeOther), (notReached.Status, noPlace.Status));
        Assert.EndsWith($"?{SampleReviewScreen.ResultKey}={SampleReviewScreen.RefusedMark}", notReached.Location, StringComparison.Ordinal);
        Assert.EndsWith($"?{SampleReviewScreen.ResultKey}={SampleReviewScreen.RefusedMark}", noPlace.Location, StringComparison.Ordinal);
        Assert.Equal((BatchState.Open, null), ((await world.StateAsync())!.State, (await world.StateAsync())!.ReviewerId));
        Assert.DoesNotContain(await world.StepsAsync("ingestion_batch"), step => step.Contains("batch_reviewed", StringComparison.Ordinal));
    }

    [DatabaseTheory]
    [InlineData(0, new int[0], 1)]
    [InlineData(1, new[] { 2 }, 1)]
    [InlineData(1, new[] { 1, 2 }, 2)]
    [InlineData(0, new[] { 2 }, 2)]
    [InlineData(0, new[] { 1 }, 0)]
    [InlineData(0, new[] { 1 }, 3)]
    public Task TheConfirmationWhereTheRefusalIsNotTakenGoesBackToTheReviewAndWritesNothing(int reviewed, int[] withoutText, int place)
    {
        ArgumentNullException.ThrowIfNull(withoutText);
        return ConfirmationGoesBackAsync(reviewed, withoutText, place);
    }

    private static async Task ConfirmationGoesBackAsync(int reviewed, int[] withoutText, int place)
    {
        await using var world = await SampleReviewWorld.StartAsync();
        await world.DrawAndReviewAsync(reviewed);
        foreach (var stripped in withoutText)
        {
            await StripAsync(world, stripped);
        }

        var before = await world.StepsAsync("ingestion_batch");

        var confirmation = await world.GetAsync(world.RefusalRoute(place), world.Curator);
        var refused = await world.PostAsync(world.RefusalRoute(place), world.Curator);

        Assert.Equal((HttpStatusCode.SeeOther, HttpStatusCode.SeeOther), (confirmation.Status, refused.Status));
        Assert.Equal($"{world.ReviewRoute}?{SampleReviewScreen.ResultKey}={SampleReviewScreen.RefusedMark}", confirmation.Location);
        Assert.Equal(refused.Location, confirmation.Location);
        Assert.Equal(before, await world.StepsAsync("ingestion_batch"));
    }

    [DatabaseFact]
    public async Task TheConfirmationOfABatchAlreadyRefusedGoesBackToTheReview()
    {
        await using var world = await SampleReviewWorld.StartAsync();
        await world.DrawAndReviewAsync(reviewed: 0);
        await StripAsync(world, 1);
        _ = await world.PostAsync(world.RefusalRoute(1), world.Curator);

        var confirmation = await world.GetAsync(world.RefusalRoute(1), world.Curator);

        Assert.Equal(
            (HttpStatusCode.SeeOther, $"{world.ReviewRoute}?{SampleReviewScreen.ResultKey}={SampleReviewScreen.RepeatedMark}"),
            (confirmation.Status, confirmation.Location));
    }

    [DatabaseFact]
    public async Task ARefusalWithoutCurationOrOfABatchOutsideTheGrantsIsNotFound()
    {
        await using var world = await SampleReviewWorld.StartAsync();
        await world.DrawAndReviewAsync(reviewed: 0);
        await StripAsync(world, 1);

        var screen = await world.GetAsync(world.RefusalRoute(1), SampleReviewWorld.Annotator);
        var refused = await world.PostAsync(world.RefusalRoute(1), SampleReviewWorld.Annotator);
        var strangerScreen = await world.GetAsync(world.RefusalRoute(1), world.Stranger);
        var strangerRefused = await world.PostAsync(world.RefusalRoute(1), world.Stranger);

        Assert.Equal(
            (HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound),
            (screen.Status, refused.Status, strangerScreen.Status, strangerRefused.Status));
        Assert.Equal(BatchState.Open, (await world.StateAsync())!.State);
    }

    [DatabaseFact]
    public async Task TheFindingStillAsksItsKindWhenTheSampleHasAnItemWithoutTheText()
    {
        await using var world = await SampleReviewWorld.StartAsync();
        await world.DrawAndReviewAsync(reviewed: 0);
        await StripAsync(world, 1);

        var asked = await world.PostAsync(world.FindingRoute(1), world.Curator);

        Assert.Equal(HttpStatusCode.OK, asked.Status);
        Assert.Contains("Escolha o que foi achado.", asked.Page, StringComparison.Ordinal);
        Assert.Equal(BatchState.Open, (await world.StateAsync())!.State);
    }

    private static Task StripAsync(SampleReviewWorld world, int place) =>
        world.Submissions.Database.ExecuteAsSuperuserAsync(StripAt, ("id", world.Batch), ("place", place));

    private static async Task<string?> MotiveAsync(SampleReviewWorld world) =>
        (await new BatchRegister(world.Submissions.DataSource).ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), [SubmissionWorld.Domain], world.Batch, TestContext.Current.CancellationToken))?.Reason;
}
