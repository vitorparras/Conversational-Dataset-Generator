using System.Globalization;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>The campaign of the files is told as it was declared, drawn and arbitrated, and what happens to a person or a material later does not change it.</summary>
[Trait("Category", "Database")]
public sealed class ExportCampaignTests
{
    [DatabaseFact]
    public async Task CampaignIsToldAsItWasDeclared()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;

        var told = (await ExportGathered.ContentAsync(ready.World, campaign)).Campaign;

        Assert.Equal(("comment", 100, 0, 7, 70), (told.Form, told.PairPercent, told.RepeatPercent, told.RepeatDays, told.FloorPercent));
        Assert.Equal((true, false, true, false), (told.CountsCategories, told.CountsPrincipal, told.CountsAxes, told.HasSuggestion));
        Assert.Equal((0, "jaccard", "nominal"), (told.BoundaryTolerance, told.Credit, told.Distance));
        Assert.Equal(("third_person_one_reading_or_undecidable_with_reason", "date"), (told.Arbitration, told.Stop));
        Assert.Equal((await ExportGathered.ReadAsync(ready.World, $"SELECT seed FROM content.campaign WHERE id = {campaign}"), true, "{}"), (told.Seed, told.IsDrawnByCode, told.Taxonomy));
        Assert.True(told is { LaterSeeds: [], Withheld: [] });
    }

    [DatabaseFact]
    public async Task CampaignThatCountsOtherwiseAndWasDrawnByNumberSaysSo()
    {
        await using var ready = await CampaignCase.CreateAsync();
        await ExportGathered.GiveTheTextAsync(ready.World);
        Assert.Equal(CampaignOutcome.Done, (await ready.OpenAsync(ready.Declared with { CountsPrincipal = true, CountsAxes = false })).Outcome);
        _ = await ready.World.Content.AsSuperuserAsync(
            "ALTER TABLE content.campaign DISABLE TRIGGER USER; UPDATE content.campaign SET drawn_by = 'number'; ALTER TABLE content.campaign ENABLE TRIGGER USER");

        var told = (await ExportGathered.ContentAsync(ready.World, (await ready.LatestAsync()).Id)).Campaign;

        Assert.Equal((true, true, false, false, false), (told.CountsCategories, told.CountsPrincipal, told.CountsAxes, told.HasSuggestion, told.IsDrawnByCode));
    }

    [DatabaseFact]
    public async Task CategoryWhoseExampleWasWithheldIsNamed()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        _ = await ready.World.Content.AsSuperuserAsync(
            "ALTER TABLE content.example_withheld DISABLE TRIGGER USER; INSERT INTO content.example_withheld (domain_id, taxonomy_version, category) VALUES (1, @version, @category); "
            + "ALTER TABLE content.example_withheld ENABLE TRIGGER USER",
            ("version", SeededAnnotations.Version),
            ("category", MeasurementCase.CategoryB));

        Assert.Equal([MeasurementCase.CategoryB], (await ExportGathered.ContentAsync(ready.World, campaign)).Campaign.Withheld);
    }

    [DatabaseFact]
    public async Task ShareDrawnAgainBringsItsSeedAndWhoLeft()
    {
        await using var left = await RedistributionCase.CreateAsync();
        await ExportGathered.GiveTheTextAsync(left.Ready.World);
        var campaign = await left.OpenAsync(pairPercent: 50);
        _ = await left.ExpireAsync(left.First);
        Assert.Equal(CampaignOutcome.Done, (await left.RedistributeAsync(campaign)).Outcome);
        Assert.Equal(CampaignOutcome.Done, await left.Ready.CloseAsync(campaign));

        var told = (await ExportGathered.ContentAsync(left.Ready.World, campaign)).Campaign;

        var later = await left.ReadAsync($"SELECT DISTINCT a.seed FROM content.assignment a JOIN content.campaign c ON c.id = a.campaign_id AND c.seed <> a.seed WHERE c.id = {campaign}");
        Assert.Equal(await left.SeedAsync(campaign), told.Seed);
        Assert.Equal([later], told.LaterSeeds);
        Assert.Equal([await left.LabelAsync(campaign, left.First)], told.People.Where(person => person.HasLeft).Select(person => person.Code));
        Assert.Equal(3, told.People.Count);
    }

    [DatabaseFact]
    public async Task WhatHappensToThePersonAfterTheClosingChangesNothing()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.AgreeAsync(0, 1);
        Assert.NotEqual(0, await ready.World.RemoveAsync(ready.Items[2], ready.World.First));
        await ready.CloseAsync(campaign);
        var before = await ExportGathered.ContentAsync(ready.World, campaign);

        await SeededGrants.RevokeAsync(ready.World.Content.Database, ready.World.Second, "zqx-domain-a");
        _ = await ready.World.Content.AsSuperuserAsync(
            "ALTER TABLE content.assignment DISABLE TRIGGER USER; UPDATE content.assignment SET removed_at = now() WHERE person_id = @person; ALTER TABLE content.assignment ENABLE TRIGGER USER",
            ("person", ready.World.Second));
        var after = await ExportGathered.ContentAsync(ready.World, campaign);

        Assert.Equal([await ExportGathered.LabelAsync(ready.World, campaign, ready.World.First)], before.Campaign.People.Where(person => person.HasLeft).Select(person => person.Code));
        Assert.Equal(before.Campaign.People, after.Campaign.People);
        Assert.Equal(before.Readings.Select(reading => (reading.Item, reading.Person)), after.Readings.Select(reading => (reading.Item, reading.Person)));
    }

    [DatabaseFact]
    public async Task DrawnItemSaysOnlyWhatTheDrawFound()
    {
        await using var ready = await CreateAsync();
        var content = ready.World.Content;
        _ = await ready.OpenAsync();
        _ = await ready.ReadAsync(0, ready.World.First);
        _ = await content.AsSuperuserAsync(CampaignCase.ToTrial);
        _ = await content.AsSuperuserAsync(CampaignReturnTests.Replicate, ("item", ready.Items[1]));
        _ = await content.AsSuperuserAsync(CampaignReturnTests.Replicate, ("item", ready.Items[2]));
        var campaign = (await ready.OpenAsync()).Id;
        _ = await content.AsSuperuserAsync(
            "ALTER TABLE content.ingestion_batch DISABLE TRIGGER USER; UPDATE content.ingestion_batch SET closed_at = now() WHERE id = (SELECT batch_id FROM content.item_text WHERE id = @item); "
            + "ALTER TABLE content.ingestion_batch ENABLE TRIGGER USER",
            ("item", ready.Items[2]));
        var reader = await ExportGathered.ReadAsync(ready.World, $"SELECT person_id::text FROM content.assignment WHERE campaign_id = {campaign} AND item_id = {ready.Items[3]} LIMIT 1");
        _ = await ready.ReadAsync(3, long.Parse(reader, CultureInfo.InvariantCulture));

        var gathered = await ExportGathered.ContentAsync(ready.World, campaign);

        var codes = await CampaignCase.ItemCodesAsync(ready.World);
        var first = await ExportGathered.LabelAsync(ready.World, campaign, ready.World.First);
        Assert.Equal(
            [(codes[ready.Items[0]], first, false), (codes[ready.Items[1]], string.Empty, true), (codes[ready.Items[2]], string.Empty, false), (codes[ready.Items[3]], string.Empty, false)],
            gathered.Campaign.Drawn.Select(item => (item.Code, string.Join(',', item.ReadBefore), item.IsRepeated)));
        Assert.Equal([null, ready.Items[1], ready.Items[2], null], gathered.Items.Select(item => item.RepeatedContent));
    }

    [DatabaseFact]
    public async Task ArbitrationIsToldByTheCodeOfWhoWasChosenAndItsMotive()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.DivergeAsync(0, 1);
        await ready.ResolveAsync(2);
        var code = (await CampaignCase.ItemCodesAsync(ready.World))[ready.Items[0]];
        var chosen = await ExportGathered.ReadAsync(
            ready.World,
            "SELECT p.label FROM content.resolution r JOIN content.annotation a ON a.id = r.chosen_annotation_id "
            + $"JOIN content.campaign_person p ON p.campaign_id = a.campaign_id AND p.person_id = a.author_id WHERE a.item_id = {ready.Items[0]}");

        var gathered = await ExportGathered.ContentAsync(ready.World, campaign, _ => new ExportChoice([code], []));

        Assert.Equal([new GatheredResolution(code, chosen, "other", null)], gathered.Resolutions);
    }

    [DatabaseFact]
    public async Task ItemArbitratedAsUndecidableHasNobodyChosenAndSaysWhy()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.DivergeAsync(0);
        await ready.ResolveAsync(1);
        await PlantAsync(ready, "chosen_annotation_id = NULL, refused_annotation_id = NULL, motive = 'taxonomy_reason', undecided_reason = 'contexto-insuficiente'");

        var resolution = Assert.Single((await ExportGathered.ContentAsync(ready.World, campaign)).Resolutions);

        Assert.Equal((null, "taxonomy_reason", "contexto-insuficiente"), (resolution.Chosen, resolution.Motive, resolution.UndecidedReason));
    }

    [DatabaseFact]
    public async Task MotiveOutOfTheListIsRefusedWithoutBeingRepeated()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.DivergeAsync(0);
        await ready.ResolveAsync(1);
        _ = await ready.World.Content.AsSuperuserAsync("ALTER TABLE content.resolution DROP CONSTRAINT resolution_motive_listed");
        await PlantAsync(ready, "motive = 'zqx motivo escrito'");

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => ExportGathered.AskAsync(ready.World, campaign));

        Assert.DoesNotContain("zqx", refused.Message, StringComparison.Ordinal);
    }

    private static async Task PlantAsync(MeasurementCase ready, string values) => Assert.Equal(1, await ready.World.Content.AsSuperuserAsync(
        $"ALTER TABLE content.resolution DISABLE TRIGGER USER; UPDATE content.resolution SET {values}; ALTER TABLE content.resolution ENABLE TRIGGER USER"));

    private static async Task<MeasurementCase> CreateAsync()
    {
        var ready = await MeasurementCase.CreateAsync();
        await ExportGathered.GiveTheTextAsync(ready.World);
        return ready;
    }
}
