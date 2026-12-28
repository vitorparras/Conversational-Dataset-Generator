using Core.Persistence.Content;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Tests.Content;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>What the piece of production gathers of a campaign of the first domain, everything unless the test chooses.</summary>
internal static class ExportGathered
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    internal static ExportChoice Everything(ExportFacts facts) => new([.. facts.Items.Select(item => item.Code)], []);

    internal static Task<ExportGathering> AskAsync(AssignmentWorld world, long campaign, ExportChoosing? choosing = null) =>
        new ExportContentReader(world.Content.DataSource, world.Content.Reader).GatherAsync(1, campaign, choosing ?? Everything, Token);

    internal static async Task<GatheredContent> ContentAsync(AssignmentWorld world, long campaign, ExportChoosing? choosing = null) =>
        Assert.IsType<GatheredContent>((await AskAsync(world, campaign, choosing)).Content);

    /// <summary>Keeps a text for the version, with the digest that proves it: the one seeded is of no text, and the database refuses another in its place to everyone but the superuser.</summary>
    internal static async Task GiveTheTextAsync(AssignmentWorld world, string document = "{}") => _ = await world.Content.AsSuperuserAsync(
        "ALTER TABLE content.taxonomy_version DISABLE TRIGGER ALL; "
        + "UPDATE content.taxonomy_version SET document = @document, digest = encode(sha256(convert_to(@document, 'UTF8')), 'hex'); "
        + "ALTER TABLE content.taxonomy_version ENABLE TRIGGER ALL",
        ("document", document));

    /// <summary>The one text the statement answers, read by the system, who sees what each person did.</summary>
    internal static async Task<string> ReadAsync(AssignmentWorld world, string statement) =>
        Assert.IsType<string>(await world.AsAsync(ContentActor.Of(SystemWork.Assignment), statement));

    /// <summary>The code of the person in the campaign.</summary>
    internal static Task<string> LabelAsync(AssignmentWorld world, long campaign, long person) =>
        ReadAsync(world, $"SELECT label FROM content.campaign_person WHERE campaign_id = {campaign} AND person_id = {person}");
}
