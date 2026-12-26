using Core.Persistence.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>What the database itself refuses of a campaign, whoever asks: one changed after it opened, one opened or closed by another or without its event, and whoever comes later.</summary>
[Trait("Category", "Database")]
public sealed class CampaignGuardsTests
{
    private const string Immutable = "CE006";
    private const string WithoutEvent = "CE005:";

    private const string Opening =
        "INSERT INTO content.campaign (domain_id, taxonomy_version, form, pair_percent, repeat_percent, repeat_days, counts_categories, counts_principal, counts_axes, suggestion, stop, "
        + "floor_percent, pairable, drawn_by, seed, opened_by) SELECT 1, 'ensaio-1', 'comment', 0, 0, 0, true, false, false, false, 'all_decided', 70, 0, 'code', repeat('0', 64), id FROM public.person WHERE name = ";

    [DatabaseTheory]
    [InlineData("UPDATE content.campaign SET pair_percent = 10")]
    [InlineData("UPDATE content.campaign SET suggestion = true")]
    [InlineData("UPDATE content.campaign SET floor_percent = 0")]
    [InlineData("UPDATE content.campaign SET stop_on = stop_on + 1")]
    [InlineData("UPDATE content.campaign SET seed = repeat('1', 64)")]
    [InlineData("UPDATE content.campaign SET pairable = pairable + 1")]
    [InlineData("UPDATE content.campaign SET drawn_by = 'number'")]
    [InlineData("UPDATE content.campaign SET opened_at = opened_at - interval '1 day'")]
    [InlineData("UPDATE content.campaign SET closed_by = opened_by, pair_percent = 10")]
    [InlineData("UPDATE content.campaign SET closed_by = opened_by, closed_at = opened_at")]
    [InlineData("UPDATE content.campaign SET lacking = 0")]
    [InlineData("DELETE FROM content.campaign")]
    [InlineData("TRUNCATE content.campaign CASCADE")]
    [InlineData("UPDATE content.campaign_person SET person_id = 2")]
    [InlineData("UPDATE content.campaign_person SET label = 'ZQX-222'")]
    [InlineData("DELETE FROM content.campaign_person")]
    [InlineData("TRUNCATE content.campaign_person CASCADE")]
    [InlineData("UPDATE content.campaign_item SET item_id = item_id + 1")]
    [InlineData("DELETE FROM content.campaign_item")]
    [InlineData("TRUNCATE content.campaign_item CASCADE")]
    public async Task OpenCampaignIsNeverEdited(string statement)
    {
        await using var ready = await CampaignCase.CreateAsync();
        _ = await ready.OpenedAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => ready.World.Content.AsSuperuserInDomainAsync(1, statement));

        Assert.Equal(Immutable, refused.SqlState);
    }

    [DatabaseTheory]
    [InlineData("UPDATE content.campaign SET closed_by = NULL, closed_at = NULL")]
    [InlineData("UPDATE content.campaign SET closed_by = closed_by")]
    [InlineData("UPDATE content.campaign SET lacking = 9")]
    public async Task ClosedCampaignIsNeverReopened(string statement)
    {
        await using var ready = await CampaignCase.CreateAsync();
        _ = await ready.CloseAsync((await ready.OpenedAsync()).Id);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => ready.World.Content.AsSuperuserInDomainAsync(1, statement));

        Assert.Equal(Immutable, refused.SqlState);
    }

    [DatabaseFact]
    public async Task CampaignIsOpenedOnlyByTheCurationInItsOwnNameAndWithItsEvent()
    {
        await using var ready = await CampaignCase.CreateAsync();
        var (annotator, curator) = (ContentActor.Person(ready.World.First), ContentActor.Person(ready.World.Curator));

        Assert.Equal("CE007:campaign_opened_by_the_curation", await ready.World.RefusalAsync(annotator, Opening + "'zqx-active'"));
        Assert.Equal("CE007:campaign_opened_by_the_curation", await ready.World.RefusalAsync(curator, Opening + "'zqx-active'"));
        Assert.Equal(WithoutEvent, await ready.World.RefusalAsync(curator, Opening + "'zqx-curator'"));
    }

    [DatabaseFact]
    public async Task CampaignIsClosedOnlyByTheCurationInItsOwnNameAndWithItsEvent()
    {
        await using var ready = await CampaignCase.CreateAsync();
        _ = await ready.OpenedAsync();
        var (annotator, curator) = (ContentActor.Person(ready.World.First), ContentActor.Person(ready.World.Curator));

        Assert.Equal("CE007:campaign_closed_by_the_curation", await ready.World.RefusalAsync(annotator, $"UPDATE content.campaign SET closed_by = {ready.World.First}"));
        Assert.Equal("CE007:campaign_closed_by_the_curation", await ready.World.RefusalAsync(curator, $"UPDATE content.campaign SET closed_by = {ready.World.First}"));
        Assert.Equal(WithoutEvent, await ready.World.RefusalAsync(curator, $"UPDATE content.campaign SET closed_by = {ready.World.Curator}, lacking = 0"));
    }

    [DatabaseFact]
    public async Task NobodyAndNothingEntersAnOpenCampaign()
    {
        await using var ready = await CampaignCase.CreateAsync();
        var opened = await ready.OpenedAsync();
        var curator = ContentActor.Person(ready.World.Curator);

        Assert.Equal(
            $"{Immutable}:",
            await ready.World.RefusalAsync(curator, $"INSERT INTO content.campaign_person (domain_id, campaign_id, person_id, label) VALUES (1, {opened.Id}, {ready.World.Arbiter}, 'ZQX-222')"));
        Assert.Equal(
            $"{Immutable}:", await ready.World.RefusalAsync(curator, $"INSERT INTO content.campaign_item (domain_id, campaign_id, item_id) VALUES (1, {opened.Id}, {ready.Document})"));
    }

    [DatabaseFact]
    public async Task PersonWhoDoesNotAnnotateIsOfNoCampaign()
    {
        await using var ready = await CampaignCase.CreateAsync();

        var refused = await ready.World.RefusalAsync(
            ContentActor.Person(ready.World.Curator),
            $"INSERT INTO content.campaign_person (domain_id, campaign_id, person_id, label) SELECT 1, id, {ready.World.Arbiter}, 'ZQX-222' FROM content.campaign",
            Opening + "'zqx-curator'");

        Assert.Equal("CE007:campaign_person_annotates", refused);
    }

    [DatabaseTheory]
    [InlineData("credit")]
    [InlineData("distance")]
    [InlineData("arbitration")]
    [InlineData("boundary_tolerance")]
    public async Task WhoOpensDoesNotWriteWhatIsFixed(string column)
    {
        await using var ready = await CampaignCase.CreateAsync();

        var refused = await ready.World.RefusalAsync(ContentActor.Person(ready.World.Curator), $"INSERT INTO content.campaign (domain_id, {column}) VALUES (1, DEFAULT)");

        Assert.Equal($"{PostgresErrorCodes.InsufficientPrivilege}:", refused);
    }

    [DatabaseTheory]
    [InlineData("opened_at")]
    [InlineData("closed_at")]
    [InlineData("credit")]
    [InlineData("distance")]
    [InlineData("arbitration")]
    [InlineData("boundary_tolerance")]
    [InlineData("form")]
    [InlineData("taxonomy_version")]
    public async Task ApplicationWritesNeitherTheMomentsNorWhatIsDeclared(string column)
    {
        await using var ready = await CampaignCase.CreateAsync();

        var refused = await ready.World.RefusalAsync(ContentActor.Person(ready.World.Curator), $"UPDATE content.campaign SET {column} = {column}");

        Assert.Equal($"{PostgresErrorCodes.InsufficientPrivilege}:", refused);
    }
}
