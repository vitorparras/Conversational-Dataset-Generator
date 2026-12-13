using System.Net;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Host.Tests;

/// <summary>
/// The refusal of a batch at a withheld item of its sample, one not cleared for the version of the sanitizer it holds, at its route: the review names the item withheld and offers only this
/// refusal there, a page of confirmation warns that the whole batch is discarded and must be sent again, and a post rejects the whole batch with the motive of a withheld item, which the
/// review then says. A finding at the withheld item goes back with a mark of its own, a refusal anywhere else goes back refused, and a person without the curation or the domain finds
/// nothing. Every test builds the withheld item by a write of its text, turns no trigger off and shows the item withheld before it acts.
/// </summary>
[Trait("Category", "Database")]
public sealed class SampleReviewWithheldRefusalTests
{
    /// <summary>Writes the text of the item at one place of the sample again, as it is: the write takes its clearance away, and the item is withheld.</summary>
    internal const string WithholdAt =
        "UPDATE content.item_text SET sanitized_text = sanitized_text "
        + "WHERE id = (string_to_array((SELECT review_sample FROM content.ingestion_batch WHERE id = @id), ',')::bigint[])[@place]";

    /// <summary>How many events the custody holds, of every kind of item.</summary>
    private const string CustodyEvents = "SELECT count(*) FROM public.custody_event";

    private const string Discarded = "O lote inteiro é descartado, com todo o material enviado, e precisa ser reenviado.";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task TheReviewNamesTheWithheldItemAndOffersOnlyTheRefusalAtIt()
    {
        await using var world = await SampleReviewWorld.StartAsync();
        await WithholdAsync(world, reviewed: 1, place: 2);

        var review = await world.GetAsync(world.ReviewRoute, world.Curator);

        Assert.Equal(HttpStatusCode.OK, review.Status);
        Assert.Contains("Item retido</span>", review.Page, StringComparison.Ordinal);
        Assert.Contains($"href=\"{world.WithheldRoute(2)}\"", review.Page, StringComparison.Ordinal);
        Assert.Contains($"href=\"{world.FindingRoute(1)}\"", review.Page, StringComparison.Ordinal);
        Assert.DoesNotContain($"href=\"{world.FindingRoute(2)}\"", review.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(world.RefusalRoute(2), review.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("Sem pseudonimizado", review.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(world.ApproveRoute, review.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task TheConfirmationWarnsThatTheWholeBatchIsDiscardedAndMustBeSentAgainAndWritesNothing()
    {
        await using var world = await SampleReviewWorld.StartAsync();
        await WithholdAsync(world, reviewed: 1, place: 2);

        var confirmation = await world.GetAsync(world.WithheldRoute(2), world.Curator);

        Assert.Equal(HttpStatusCode.OK, confirmation.Status);
        Assert.Contains("O item 2 da amostra está retido", confirmation.Page, StringComparison.Ordinal);
        Assert.Contains(Discarded, confirmation.Page, StringComparison.Ordinal);
        Assert.Contains($"action=\"{world.WithheldRoute(2)}\"", confirmation.Page, StringComparison.Ordinal);
        Assert.Contains($"href=\"{world.ReviewRoute}\"", confirmation.Page, StringComparison.Ordinal);
        Assert.Equal(BatchState.Open, (await world.StateAsync())!.State);
    }

    [DatabaseFact]
    public async Task ARefusalAtTheWithheldItemRejectsTheWholeBatchWithItsMotiveAndTheReviewSaysTheItemWasWithheld()
    {
        await using var world = await SampleReviewWorld.StartAsync();
        await WithholdAsync(world, reviewed: 1, place: 2);

        var refused = await world.PostAsync(world.WithheldRoute(2), world.Curator);
        var after = await world.GetAsync(world.ReviewRoute, world.Curator);

        var held = (await world.StateAsync())!;
        Assert.Equal(HttpStatusCode.SeeOther, refused.Status);
        Assert.EndsWith($"?{SampleReviewScreen.ResultKey}={SampleReviewScreen.RejectedMark}", refused.Location, StringComparison.Ordinal);
        Assert.Equal((BatchState.Rejected, world.Curator, 2, SampleRefusals.WithheldFinding), (held.State, held.ReviewerId, held.FindingPosition, held.Finding));
        Assert.Equal("sample_item_withheld", await MotiveAsync(world));
        Assert.Contains(": o item 2 da amostra estava retido, sem texto liberado para a versão vigente do sanitizador.", after.Page, StringComparison.Ordinal);
        Assert.Contains("O lote já foi recusado.", after.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("Lote reprovado por", after.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("Achado registrado", after.Page, StringComparison.Ordinal);
    }

    [DatabaseTheory]
    [InlineData("achado")]
    [InlineData("sem-pseudonimizado")]
    public async Task AFindingOrARefusalWithoutTheTextAtTheWithheldItemGoesBackWithTheWithheldMarkAndWritesNothing(string step)
    {
        await using var world = await SampleReviewWorld.StartAsync();
        await WithholdAsync(world, reviewed: 1, place: 2);

        var answered = await world.PostAsync($"{world.ReviewRoute}/itens/2/{step}", world.Curator, (SampleRejectScreen.FindingField, "endereco"));
        var review = await world.GetAsync(world.ReviewRoute + $"?{SampleReviewScreen.ResultKey}={SampleReviewScreen.WithheldMark}", world.Curator);

        Assert.Equal(HttpStatusCode.SeeOther, answered.Status);
        Assert.EndsWith($"?{SampleReviewScreen.ResultKey}={SampleReviewScreen.WithheldMark}", answered.Location, StringComparison.Ordinal);
        Assert.Equal((BatchState.Open, null), ((await world.StateAsync())!.State, (await world.StateAsync())!.ReviewerId));
        Assert.Contains("O item está retido: recuse o lote pelo item retido.", review.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ARefusalAtAPlaceThatIsNotTheWithheldItemGoesBackRefusedAndWritesNothing()
    {
        await using var world = await SampleReviewWorld.StartAsync();
        await WithholdAsync(world, reviewed: 1, place: 2);
        await using var countBefore = new NpgsqlCommand(CustodyEvents);
        await using var countAfter = new NpgsqlCommand(CustodyEvents);
        var before = (long)(await ScalarAsync(world, countBefore))!;

        var refused = await world.PostAsync(world.WithheldRoute(1), world.Curator);

        Assert.Equal(HttpStatusCode.SeeOther, refused.Status);
        Assert.EndsWith($"?{SampleReviewScreen.ResultKey}={SampleReviewScreen.RefusedMark}", refused.Location, StringComparison.Ordinal);
        Assert.Equal((BatchState.Open, null), ((await world.StateAsync())!.State, (await world.StateAsync())!.ReviewerId));
        Assert.DoesNotContain(await world.StepsAsync("ingestion_batch"), step => step.Contains("batch_reviewed", StringComparison.Ordinal));
        Assert.Equal(before, (long)(await ScalarAsync(world, countAfter))!);
    }

    [DatabaseFact]
    public async Task TheConfirmationOfAnotherRefusalOrAtAnotherPlaceGoesBackToTheReviewWithItsMark()
    {
        await using var world = await SampleReviewWorld.StartAsync();
        await WithholdAsync(world, reviewed: 1, place: 2);

        var withoutText = await world.GetAsync(world.RefusalRoute(2), world.Curator);
        var notWithheld = await world.GetAsync(world.WithheldRoute(1), world.Curator);

        Assert.Equal((HttpStatusCode.SeeOther, HttpStatusCode.SeeOther), (withoutText.Status, notWithheld.Status));
        Assert.Equal($"{world.ReviewRoute}?{SampleReviewScreen.ResultKey}={SampleReviewScreen.WithheldMark}", withoutText.Location);
        Assert.Equal($"{world.ReviewRoute}?{SampleReviewScreen.ResultKey}={SampleReviewScreen.RefusedMark}", notWithheld.Location);
        Assert.Equal((BatchState.Open, null), ((await world.StateAsync())!.State, (await world.StateAsync())!.ReviewerId));
    }

    [DatabaseFact]
    public async Task TheRefusalAtTheWithheldItemWithoutCurationOrOfABatchOutsideTheGrantsIsNotFound()
    {
        await using var world = await SampleReviewWorld.StartAsync();
        await WithholdAsync(world, reviewed: 1, place: 2);

        var screen = await world.GetAsync(world.WithheldRoute(2), SampleReviewWorld.Annotator);
        var refused = await world.PostAsync(world.WithheldRoute(2), SampleReviewWorld.Annotator);
        var strangerScreen = await world.GetAsync(world.WithheldRoute(2), world.Stranger);
        var strangerRefused = await world.PostAsync(world.WithheldRoute(2), world.Stranger);

        Assert.Equal(
            (HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound),
            (screen.Status, refused.Status, strangerScreen.Status, strangerRefused.Status));
        Assert.Equal(BatchState.Open, (await world.StateAsync())!.State);
    }

    /// <summary>Draws the sample, marks its first places, checks that the triggers of the clearance fire for every role, withholds the item at the place and shows it the only one.</summary>
    private static async Task WithholdAsync(SampleReviewWorld world, int reviewed, int place)
    {
        await using var triggers = new NpgsqlCommand(ItemTexts.ClearanceTriggers);
        await using var withheld = new NpgsqlCommand(ItemTexts.WithheldItems);
        await world.DrawAndReviewAsync(reviewed);
        Assert.Equal(ItemTexts.ClearanceTriggersAlways, (string?)await ScalarAsync(world, triggers));
        await world.Submissions.Database.ExecuteAsSuperuserAsync(WithholdAt, ("id", world.Batch), ("place", place));
        Assert.Equal(1L, (long)(await ScalarAsync(world, withheld, ("batch", world.Batch)))!);
    }

    /// <summary>The first value of the first row of the command, as the superuser; the caller builds the command where its text is a constant, and disposes of it.</summary>
    private static async Task<object?> ScalarAsync(SampleReviewWorld world, NpgsqlCommand command, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(world.Submissions.Database.SuperuserConnectionString);
        await connection.OpenAsync(Token);
        command.Connection = connection;
        foreach (var (name, value) in parameters)
        {
            _ = command.Parameters.AddWithValue(name, value);
        }

        return await command.ExecuteScalarAsync(Token);
    }

    private static async Task<string?> MotiveAsync(SampleReviewWorld world) =>
        (await new BatchRegister(world.Submissions.DataSource).ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), [SubmissionWorld.Domain], world.Batch, Token))?.Reason;
}
