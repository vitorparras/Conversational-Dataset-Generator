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
