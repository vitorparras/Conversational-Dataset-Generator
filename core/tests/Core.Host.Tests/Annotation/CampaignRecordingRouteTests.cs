using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Annotation;

/// <summary>
/// The recording of an annotation and the campaign, behind the real gates and by both doors, the screen and the JSON route: outside a campaign nothing is recorded, and a labelled sequence is
/// recorded only on a span, with a campaign or without one. Each refusal says why.
/// </summary>
[Trait("Category", "Database")]
public sealed partial class CampaignRecordingRouteTests
{
    private const string Count = "SELECT count(*)::text FROM content.annotation";

    private const string TextsRead = "SELECT count(*)::text FROM public.custody_event WHERE step = 'pseudonymized_text_read' AND actor_person_id IS NOT NULL";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task JsonRouteRefusesWithoutCampaign()
    {
        await using var world = await MarkingWorld.CreateAsync();
        await CloseAsync(world);

        var (status, body) = await world.PostAsync(world.Item, LabelOf(world));

        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Contains("nenhuma campanha está aberta", body.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal(["0"], await world.ReadAsync(Count));
    }

    [DatabaseFact]
    public async Task ScreenRefusesWithoutCampaignAndGivesBackWhatWasMarked()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var page = await world.ScreenAsync(world.Item, leaving: Token);
        await CloseAsync(world);

        var refused = await world.ScreenAsync(world.Item, Marked(page), leaving: Token);

        Assert.Equal(HttpStatusCode.Conflict, refused.Status);
        Assert.Contains("nenhuma campanha está aberta", refused.Page, StringComparison.Ordinal);
        Assert.Contains("value=\"zqx-cat-a\" checked", refused.Page, StringComparison.Ordinal);
        Assert.Equal(["0"], await world.ReadAsync(Count));
    }

    [DatabaseFact]
    public async Task FormOfAnotherCampaignIsRefusedAndGivesBackWhatWasMarked()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var page = await world.ScreenAsync(world.Item, leaving: Token);
        var (_, form) = await world.OpenAsync(world.Item);
        await CloseAsync(world);
        await SeededCampaigns.CoverAsync(world.Submissions.Database.AppConnectionString, SubmissionWorld.Domain);

        var refused = await world.ScreenAsync(world.Item, Marked(page), leaving: Token);
        var (status, body) = await world.PostWithAsync(world.Item, LabelOf(world), form.GetProperty("load").GetString());
        var before = Assert.Single(await world.ReadAsync(Count));
        var again = await world.ScreenAsync(world.Item, Marked(refused), leaving: Token);

        Assert.Equal((HttpStatusCode.Conflict, HttpStatusCode.Conflict, "0"), (refused.Status, status, before));
        Assert.Contains("a campanha em que você abriu este item já não é a aberta", refused.Page, StringComparison.Ordinal);
        Assert.Contains("value=\"zqx-cat-a\" checked", refused.Page, StringComparison.Ordinal);
        Assert.Contains("aberto em outra campanha", body.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.SeeOther, "1"), (again.Status, Assert.Single(await world.ReadAsync(Count))));
    }

    [DatabaseFact]
    public async Task FormOfAnItemTheOpenCampaignGaveToOthersGivesBackWhatWasMarkedAndReadsNothing()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var page = await world.ScreenAsync(world.Item, leaving: Token);
        await CloseAsync(world);
        await SeededCampaigns.CoverAsync(world.Submissions.Database.AppConnectionString, SubmissionWorld.Domain);
        await world.RemoveAssignmentAsync(world.Item);
        var before = await world.ReadAsync(TextsRead);

        var refused = await world.ScreenAsync(world.Item, Marked(page), leaving: Token);
        var again = await world.ScreenAsync(world.Item, Marked(page), leaving: Token);

        Assert.Equal((HttpStatusCode.Conflict, HttpStatusCode.Conflict), (refused.Status, again.Status));
        Assert.Contains(MarksGivenBackScreen.Explained, refused.Page, StringComparison.Ordinal);
        Assert.Contains(world.Taxonomy.NameOf("zqx-cat-a"), refused.Page, StringComparison.Ordinal);
        Assert.Contains(world.Taxonomy.NameOf("zqx-cat-a"), again.Page, StringComparison.Ordinal);
        Assert.Equal(["0"], await world.ReadAsync(Count));
        Assert.Equal(before, await world.ReadAsync(TextsRead));
    }

    [DatabaseFact]
    public async Task FormThePersonNeverOpenedTellsNothingOfAnItemOfOthers()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var page = await world.ScreenAsync(world.Item, leaving: Token);
        var other = await world.ItemNotAssignedAsync();
        await CloseAsync(world);
        await SeededCampaigns.CoverAsync(world.Submissions.Database.AppConnectionString, SubmissionWorld.Domain);

        var refused = await world.ScreenAsync(other, Marked(page), leaving: Token);

        Assert.Equal(HttpStatusCode.NotFound, refused.Status);
    }

    [DatabaseTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ScreenAndJsonRouteRefuseALabelledSequenceWithoutASpan(bool campaign)
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, item) = await world.MaterialAsync("labeled_sequence", "zqx um");
        if (!campaign)
        {
            await CloseAsync(world);
        }

        var (status, body) = await world.PostAsync(item, LabelOf(world));
        var refused = await world.ScreenAsync(item, Marked(await world.ScreenAsync(item, leaving: Token)), leaving: Token);

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "SpanMissing"), (status, body.GetProperty(MarkingEndpoint.Defect).GetString()));
        Assert.Contains("sequência rotulada se anota por trecho", body.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Contains("este item se anota por trecho", refused.Page, StringComparison.Ordinal);
        Assert.Equal(["0"], await world.ReadAsync(Count));
    }

    private static Task CloseAsync(MarkingWorld world) => SeededCampaigns.CloseAsync(world.Submissions.Database.AppConnectionString, SubmissionWorld.Domain);

    private static string LabelOf(MarkingWorld world) => world.Taxonomy.Label(world.Taxonomy.First);

    private static List<KeyValuePair<string, string>> Marked(Reply page) =>
    [
        new(MarkingForm.OpeningField, Assert.Single(Opening().Matches(page.Page)).Groups[1].Value),
        new(MaterialText.ActKey, MarkingForm.RecordAct),
        new(MarkingForm.ChoiceField, "zqx-cat-a"),
        new(MarkingForm.PrincipalField, "zqx-cat-a"),
        new(MarkingForm.AxisFieldOf("zqx-eixo"), "alto"),
    ];

    [GeneratedRegex("name=\"abertura\" value=\"([0-9a-f]{64})\"")]
    private static partial Regex Opening();
}
