using System.Globalization;
using System.Net;
using Core.Host.Endpoints;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Tests.Fixtures;
using static Core.Host.Tests.Releasing.ExportDecisionRoutes;

namespace Core.Host.Tests.Releasing;

/// <summary>The production audits the manifest with the files, and what stops it there is listed, opened and released as what stops it elsewhere.</summary>
[Trait("Category", "Database")]
public sealed class ReleaseManifestTests
{
    private const string Address = "zqx@192.0.2.1";
    private const string FilesOfFindings = "SELECT string_agg(file || ':' || kind || ':' || (released_at IS NOT NULL), ',' ORDER BY id) FROM content.export_finding";
    private const string IsOfTheSetAlone =
        "SELECT ((SELECT files_digest FROM content.export_finding) = substring(reference from 'conteudo=([0-9a-f]{64})'))::text FROM public.custody_event WHERE step = 'export_produced'";

    private const string EarlierFiles =
        "ALTER TABLE content.export_finding DISABLE TRIGGER USER; UPDATE content.export_finding SET files_digest = repeat('a', 64); "
        + "ALTER TABLE content.export_finding ENABLE ALWAYS TRIGGER export_finding_is_released_once";

    [DatabaseFact]
    public async Task ModelsTheItemsKeepDoNotStopTheProduction()
    {
        await using var world = await ProductionWorld.SentAsync();
        await ReadByAsync(world, "pt_core_news_md@3.8.0", "pt_core_news_md@3.7.0");

        _ = await world.MakeAsync();

        Assert.Equal("ready:made", await world.StatesAsync());
    }

    [DatabaseFact]
    public async Task WhatOnlyTheManifestSaysStopsTheProductionAndIsReleasedThere()
    {
        await using var world = await ProductionWorld.SentAsync();
        await ReadByAsync(world, "pt_core_news_md@3.8.0", Address);

        _ = await world.MakeAsync();
        var found = await world.Release.Inner.ScalarAsync(FilesOfFindings);
        var (release, second, route) = (world.Release, world.Release.Inner.Second, await RouteAsync(world));
        var listed = await release.AnswerAsync(HttpMethod.Get, ProductionOf(world), second);
        var opened = await release.AnswerAsync(HttpMethod.Get, route, second);
        var sent = await SendAsync(release, route, second, nameof(ExportReleaseReason.Other));
        _ = await world.SendAgainAsync();
        _ = await world.MakeAsync();

        Assert.Equal("manifesto.json:contact:false", found);
        Assert.Contains("No arquivo de descrição (manifesto.json), forma de contato", listed.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(Address, listed.Page, StringComparison.Ordinal);
        Assert.Contains(Address, opened.Page, StringComparison.Ordinal);
        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, sent);
        Assert.Equal("blocked:10,ready:made", await world.StatesAsync());
        Assert.Equal("false", await world.Release.Inner.ScalarAsync(IsOfTheSetAlone));
    }

    /// <summary>A release given before the manifest was audited, or before anything it says changed, waits for who approved to give it again.</summary>
    [DatabaseFact]
    public async Task ReleaseGivenForEarlierFilesIsListedAsPendingAgain()
    {
        await using var world = await ProductionWorld.SentAsync("zqx 000.000.000-01");
        _ = await world.MakeAsync();
        await world.ReleaseEveryFindingAsync();
        await world.Release.Inner.Submissions.Database.ExecuteAsSuperuserAsync(EarlierFiles);

        _ = await world.SendAgainAsync();
        _ = await world.MakeAsync();
        var page = await world.Release.AnswerAsync(HttpMethod.Get, ProductionOf(world), world.Release.Inner.Second);
        var pending = await RouteAsync(world);
        await world.ReleaseEveryFindingAsync();
        _ = await world.SendAgainAsync();
        _ = await world.MakeAsync();

        ReleaseWorld.AssertStatus(HttpStatusCode.OK, page);
        Assert.Contains(pending, page.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("Tudo foi liberado.", page.Page, StringComparison.Ordinal);
        Assert.Equal("blocked:10,blocked:10,ready:made", await world.StatesAsync());
    }

    private static string ProductionOf(ProductionWorld world) => ScreenPaths.ReleaseOf(ScreenPaths.ReleaseProduction, world.Request);

    private static async Task<string> RouteAsync(ProductionWorld world) => ScreenPaths.ReleaseFindingOf(
        world.Request, long.Parse(await world.Release.Inner.ScalarAsync("SELECT max(id)::text FROM content.export_finding WHERE released_at IS NULL"), CultureInfo.InvariantCulture));

    /// <summary>Writes with which model the first item was read, and with which one the others were.</summary>
    private static Task ReadByAsync(ProductionWorld world, string first, string others) => world.Release.Inner.Submissions.Database.ExecuteAsSuperuserAsync(
        "ALTER TABLE content.item_text DISABLE TRIGGER USER; "
        + $"UPDATE content.item_text SET model_version = CASE WHEN id = (SELECT min(item_id) FROM content.campaign_item) THEN '{first}' ELSE '{others}' END; "
        + "ALTER TABLE content.item_text ENABLE TRIGGER USER");
}
