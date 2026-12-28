using System.Globalization;
using System.Net;
using Core.Host.Endpoints;
using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Releasing;

/// <summary>The request to export behind the real gate and the parts of the root: what goes out, what is refused, and what is told to nobody.</summary>
[Trait("Category", "Database")]
public sealed class ExportRouteTests
{
    private const string Kept = "SELECT (SELECT count(*) FROM content.export_request) || '|' || (SELECT count(*) FROM public.custody_event WHERE step = 'export_requested')";

    [DatabaseFact]
    public async Task RequestIsKeptWaitingForAnotherPersonAndNothingTellsWhoReceives()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var curator = world.Inner.Curator;

        var shown = await world.AnswerAsync(HttpMethod.Get, ScreenPaths.ReleaseNew, curator);
        var sent = await world.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseNew, curator, await FormAsync(world));
        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, sent);
        var listed = await world.AnswerAsync(HttpMethod.Get, sent.Location!, curator);

        Assert.Contains("3 itens", shown.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("O que impede", shown.Page, StringComparison.Ordinal);
        Assert.Equal($"{ScreenPaths.Releases}?{ReleaseListScreen.SentKey}", sent.Location);
        Assert.Contains("Falta outra pessoa da Curadoria aprovar.", listed.Page, StringComparison.Ordinal);
        Assert.Contains("À espera de aprovação", listed.Page, StringComparison.Ordinal);
        Assert.Equal("1|1", await world.Inner.ScalarAsync(Kept));
        Assert.Equal(curator.ToString(CultureInfo.InvariantCulture), await world.Inner.ScalarAsync("SELECT requested_by::text FROM content.export_request"));
        AssertUntold(world, listed.Page);
    }

    [DatabaseFact]
    public async Task BlockedSelectionCannotBeAsked()
    {
        await using var world = await ReleaseWorld.StartAsync();
        await world.EmptyOneAsync();

        var shown = await world.AnswerAsync(HttpMethod.Get, ScreenPaths.ReleaseNew, world.Inner.Curator);
        var sent = await world.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseNew, world.Inner.Curator, await FormAsync(world));

        Assert.Contains("Parecer desatualizado", shown.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("<form class=\"form\"", shown.Page, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, sent.Status);
        Assert.Contains("Parecer desatualizado", sent.Page, StringComparison.Ordinal);
        Assert.Contains($"value=\"{ReleaseCase.Recipient}\"", sent.Page, StringComparison.Ordinal);
        Assert.Equal("0|0", await world.Inner.ScalarAsync(Kept));
        AssertUntold(world);
    }

    [DatabaseFact]
    public async Task RecipientIsRequired()
    {
        await using var world = await ReleaseWorld.StartAsync();

        var sent = await world.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseNew, world.Inner.Curator, await FormAsync(world, recipient: "  "));

        Assert.Equal(HttpStatusCode.OK, sent.Status);
        Assert.Contains("Informe quem recebe.", sent.Page, StringComparison.Ordinal);
        Assert.Equal("0|0", await world.Inner.ScalarAsync(Kept));
    }

    // Asked for with another campaign, with a condition the installation does not know, or with one looser than the material: what the page showed is not trusted.
    [DatabaseFact]
    public async Task WhatThePageCouldNotHaveSentIsNotKept()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var form = await FormAsync(world);
        Dictionary<string, string>[] forged =
        [
            new(form) { [ReleaseAsked.CampaignField] = "999" },
            new(form) { [ReleaseAsked.ConditionField] = "zqx_inventada" },
            new(form) { [ReleaseAsked.ConditionField] = TestConditions.Loosest },
        ];

        foreach (var sent in forged)
        {
            Assert.Equal(HttpStatusCode.OK, (await world.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseNew, world.Inner.Curator, sent)).Status);
        }

        Assert.Equal("0|0", await world.Inner.ScalarAsync(Kept));
    }

    [DatabaseFact]
    public async Task DomainWithoutGrantAnswersAsMissing()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var there = SubmissionWorld.NameOf(SubmissionWorld.Domain);
        const string Nowhere = "zqx-dominio-que-nao-existe";
        var elsewhere = await ReleaseWorld.PersonAsync(world.Inner, "zqx-curadora-de-fora", PersonFunctions.Curation, SubmissionWorld.OtherDomain);
        var form = await FormAsync(world);

        foreach (var route in new[] { ScreenPaths.Releases, ScreenPaths.ReleaseNew })
        {
            AssertAlike(
                await world.AnswerAsync(HttpMethod.Get, $"{route}?{DomainPicker.Field}={Nowhere}", elsewhere), await world.AnswerAsync(HttpMethod.Get, $"{route}?{DomainPicker.Field}={there}", elsewhere));
        }

        AssertAlike(
            await world.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseNew, elsewhere, new Dictionary<string, string>(form) { [ActiveDomain.Field] = Nowhere }),
            await world.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseNew, elsewhere, new Dictionary<string, string>(form) { [ActiveDomain.Field] = there }));
        Assert.Equal(HttpStatusCode.NotFound, (await world.AnswerAsync(HttpMethod.Get, ScreenPaths.ReleaseNew, ReversalScreensWorld.Annotator)).Status);
        Assert.Equal("0|0", await world.Inner.ScalarAsync(Kept));

        void AssertAlike(Reply none, Reply reached)
        {
            Assert.Equal((none.Status, none.Location, none.Page), (reached.Status, reached.Location, reached.Page));
            Assert.DoesNotContain(there, reached.Page, StringComparison.Ordinal);
        }
    }

    [DatabaseFact]
    public async Task CampaignClosedGoesOutWithAnotherOpen()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var form = await FormAsync(world);
        await world.OpenAnotherAsync();

        var sent = await world.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseNew, world.Inner.Curator, form);

        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, sent);
        Assert.NotEqual(form[ReleaseAsked.CampaignField], (await world.CampaignAsync()).ToString(CultureInfo.InvariantCulture));
        Assert.Equal(form[ReleaseAsked.CampaignField], await world.Inner.ScalarAsync("SELECT campaign_id::text FROM content.export_request"));
    }

    [DatabaseFact]
    public async Task SetChangedWithAnotherCampaignOpenIsRefusedSayingWhatCanBeDone()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var form = await FormAsync(world);
        await world.OpenAnotherAsync();
        await world.EmptyOneAsync();

        var sent = await world.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseNew, world.Inner.Curator, form);

        Assert.Equal(HttpStatusCode.OK, sent.Status);
        Assert.Contains("Parecer desatualizado", sent.Page, StringComparison.Ordinal);
        Assert.Contains(ReleaseObstacles.Superseded, sent.Page, StringComparison.Ordinal);
        Assert.Equal("0|0", await world.Inner.ScalarAsync(Kept));
    }

    [DatabaseFact]
    public async Task ChainThatRefusesTheEventKeepsNothingAndGivesTheFormBack()
    {
        await using var world = await ReleaseWorld.StartAsync();
        await world.Inner.LoseEveryLinkAsync("export_requested");

        var sent = await world.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseNew, world.Inner.Curator, await FormAsync(world));

        ReleaseWorld.AssertStatus(HttpStatusCode.ServiceUnavailable, sent);
        Assert.Contains("nada foi pedido", sent.Page, StringComparison.Ordinal);
        Assert.Contains($"value=\"{ReleaseCase.Contract}\"", sent.Page, StringComparison.Ordinal);
        Assert.Equal("0|0", await world.Inner.ScalarAsync(Kept));
        AssertUntold(world);
    }

    // Neither a report nor a text held changes the set, so the list does not say that it changed.
    [DatabaseTheory]
    [InlineData("relato", "Algo impede a saída", "Há relato de dado pessoal aberto.")]
    [InlineData("retido", "Algo impede a saída", "Há texto retido, à espera de nova sanitização.")]
    [InlineData("parecer", "O conjunto mudou", "O parecer ficou desatualizado.")]
    public async Task ListTellsWhatStopsARequestThatChangedAndWhereItIsMended(string reason, string mark, string told)
    {
        await using var world = await ReleaseWorld.StartAsync();
        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, await world.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseNew, world.Inner.Curator, await FormAsync(world)));
        await (reason switch
        {
            "relato" => world.ReportOneAsync(),
            "retido" => world.Inner.Submissions.Database.ExecuteAsSuperuserAsync("DELETE FROM content.item_cleared WHERE item_id = (SELECT min(item_id) FROM content.campaign_item)"),
            _ => world.EmptyOneAsync()
        });
        _ = await ReleaseCheckServiceTests.RunUntilIdleAsync(world.Inner.Submissions.DataSource, world.Selections);

        var listed = await world.AnswerAsync(HttpMethod.Get, ScreenPaths.Releases, world.Inner.Curator);

        Assert.Contains(mark, listed.Page, StringComparison.Ordinal);
        Assert.Contains(told, listed.Page, StringComparison.Ordinal);
        AssertUntold(world, listed.Page);
    }

    /// <summary>What a person types to ask for the last campaign whole.</summary>
    internal static async Task<Dictionary<string, string>> FormAsync(ReleaseWorld world, string recipient = ReleaseCase.Recipient) => new()
    {
        [ReleaseAsked.CampaignField] = (await world.CampaignAsync()).ToString(CultureInfo.InvariantCulture),
        [ReleaseAsked.RecipientField] = recipient,
        [ReleaseAsked.ContractField] = ReleaseCase.Contract,
        [ReleaseAsked.ConditionField] = TestConditions.Strictest
    };

    /// <summary>Neither who receives nor the contract is in a line of the log, nor in the pages given.</summary>
    private static void AssertUntold(ReleaseWorld world, params string[] pages)
    {
        Assert.NotEmpty(world.Logged);
        Assert.All([.. world.Logged, .. pages], text => Assert.All([ReleaseCase.Recipient, ReleaseCase.Contract], typed => Assert.DoesNotContain(typed, text, StringComparison.Ordinal)));
    }
}
