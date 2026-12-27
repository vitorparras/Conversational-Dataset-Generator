using System.Net;
using AngleSharp.Html.Parser;
using Core.Host.Endpoints;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content.Exporting;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using static Core.Host.Tests.Releasing.ExportDecisionRoutes;

namespace Core.Host.Tests.Releasing;

/// <summary>What opens who receives an export and what decides on it, when the request, the person or the key is no longer as it was a moment before.</summary>
[Trait("Category", "Database")]
public sealed class ExportDecisionCustodyRouteTests
{
    private const string Changed = "o conjunto mudou depois do pedido";

    [DatabaseFact]
    public async Task RefusingOpensNothingAndTakesOnlyAReasonByItsName()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var second = world.Inner.Second;
        var request = await AskedAsync(world);

        var confirming = await world.AnswerAsync(HttpMethod.Get, RefuseOf(request), second);
        ReleaseWorld.AssertStatus(HttpStatusCode.OK, confirming);
        Assert.Contains("Quem pediu vê o motivo. A recusa não se desfaz.", confirming.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("Escolha o motivo.", confirming.Page, StringComparison.Ordinal);
        foreach (var typed in new[] { "", "0", "1", "99", "wrongset", " WrongSet", "WrongSet,Other" })
        {
            var sent = await SendAsync(world, RefuseOf(request), second, typed);
            ReleaseWorld.AssertStatus(HttpStatusCode.BadRequest, sent);
            Assert.Contains("Escolha o motivo.", sent.Page, StringComparison.Ordinal);
        }

        Assert.Equal(("", "0"), (await world.Inner.ScalarAsync(Decided), await world.Inner.ScalarAsync(Opened)));
        AssertUntold(world, confirming.Page);
    }

    // The key is read after the request was found and before the decision is written or who receives it is opened, which is when the function is taken.
    [DatabaseFact]
    public async Task FunctionTakenDuringTheRequestDecidesNothingAndOpensNothing()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var (database, second, domain) = (world.Inner.Submissions.Database, world.Inner.Second, SubmissionWorld.NameOf(SubmissionWorld.Domain));
        var request = await AskedAsync(world);

        world.Key.BeforeNextReading = () => SeededGrants.RevokeAsync(database, second, domain);
        var approving = await SendAsync(world, ApproveOf(request), second);
        await SeededGrants.GrantAsync(database, second, domain, PersonFunctions.Curation);
        world.Key.BeforeNextReading = () => SeededGrants.RevokeAsync(database, second, domain);
        var opening = await world.AnswerAsync(HttpMethod.Get, PageOf(request), second);

        Assert.All([approving, opening], answer => ReleaseWorld.AssertStatus(HttpStatusCode.NotFound, answer));
        Assert.Null(world.Key.BeforeNextReading);
        Assert.Equal(("", "0"), (await world.Inner.ScalarAsync(Decided), await world.Inner.ScalarAsync(Opened)));
        AssertUntold(world, approving.Page, opening.Page);
    }

    [DatabaseFact]
    public async Task KeyThatCannotBeReadOpensNothingAndApprovesNothing()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var request = await AskedAsync(world);
        world.Key.IsLost = true;

        var page = await world.AnswerAsync(HttpMethod.Get, PageOf(request), world.Inner.Second);
        var sent = await SendAsync(world, ApproveOf(request), world.Inner.Second);

        ReleaseWorld.AssertStatus(HttpStatusCode.ServiceUnavailable, page);
        Assert.Contains("quem recebe e o contrato não puderam ser abertos", page.Page, StringComparison.Ordinal);
        Assert.False(OffersToApprove(page));
        Assert.Equal((HttpStatusCode.SeeOther, PageOf(request)), (sent.Status, sent.Location));
        Assert.Equal(("", "0"), (await world.Inner.ScalarAsync(Decided), await world.Inner.ScalarAsync(Opened)));
        AssertUntold(world, page.Page);
    }

    [DatabaseFact]
    public async Task ChainThatRefusesTheRefusalLeavesTheRequestWaiting()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var request = await AskedAsync(world);
        await world.Inner.LoseEveryLinkAsync("export_refused");

        var sent = await SendAsync(world, RefuseOf(request), world.Inner.Second, nameof(ExportRefusalReason.Other));

        ReleaseWorld.AssertStatus(HttpStatusCode.ServiceUnavailable, sent);
        Assert.Contains("nada foi aberto nem decidido", sent.Page, StringComparison.Ordinal);
        Assert.Equal(("", "0"), (await world.Inner.ScalarAsync(Decided), await world.Inner.ScalarAsync(Opened)));
        AssertUntold(world, sent.Page);
    }

    [DatabaseFact]
    public async Task RefusedAndExpiredRequestsAreNotHeldAgainstTheSetOfNow()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var (curator, second) = (world.Inner.Curator, world.Inner.Second);
        var (refused, expired) = (await AskedAsync(world), await AskedAsync(world));
        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, await SendAsync(world, RefuseOf(refused), second, nameof(ExportRefusalReason.WrongSet)));
        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, await SendAsync(world, ApproveOf(expired), second));
        await world.Inner.Submissions.Database.ExecuteAsSuperuserAsync(
            $"ALTER TABLE content.export_decision DISABLE TRIGGER USER; UPDATE content.export_decision SET valid_until = clock_timestamp() WHERE request_id = {expired}");
        await world.EmptyOneAsync();

        var name = await world.Inner.ScalarAsync($"SELECT name FROM public.person WHERE id = {curator}");
        var listed = await world.AnswerAsync(HttpMethod.Get, ScreenPaths.Releases, curator);
        foreach (var (request, standing) in new[] { (refused, "Recusado: Conjunto errado"), (expired, "Aprovação vencida em") })
        {
            var page = await world.AnswerAsync(HttpMethod.Get, PageOf(request), second);
            Assert.All([page, listed], answer => Assert.Contains(standing, answer.Page, StringComparison.Ordinal));
            Assert.Contains($"Pedido por {name} em", page.Page, StringComparison.Ordinal);
            Assert.DoesNotContain(Changed, page.Page, StringComparison.Ordinal);
        }

        Assert.Equal("0", await world.Inner.ScalarAsync(Opened));
    }

    [DatabaseFact]
    public async Task SetIsSelectedAgainAsItWasAskedAndOfItsOwnCampaign()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var (database, second) = (world.Inner.Submissions.Database, world.Inner.Second);
        var request = await AskedAsync(world);

        await world.OpenAnotherAsync();
        await SeededCampaigns.CloseAsync(database.AppConnectionString, SubmissionWorld.Domain);
        var whole = await world.AnswerAsync(HttpMethod.Get, PageOf(request), second);
        await database.ExecuteAsSuperuserAsync(
            $"ALTER TABLE content.export_request DISABLE TRIGGER USER; UPDATE content.export_request SET condition = '{TestConditions.Middle}', leaves_out = true");
        var leavingOut = await world.AnswerAsync(HttpMethod.Get, PageOf(request), second);
        await database.ExecuteAsSuperuserAsync("UPDATE content.export_request SET condition = 'zqx_retirada', leaves_out = false");
        var undeclared = await world.AnswerAsync(HttpMethod.Get, PageOf(request), second);
        var sent = await SendAsync(world, ApproveOf(request), second);

        Assert.True(OffersToApprove(whole));
        Assert.Contains(Changed, leavingOut.Page, StringComparison.Ordinal);
        Assert.Equal([["Saem", "3", "0"], ["Ficam fora", "0", "3"], ["Sem conteúdo disponível", "0", "0"]], ScreenPattern.RowsOf(await new HtmlParser().ParseDocumentAsync(leavingOut.Page, TestContext.Current.CancellationToken)));
        Assert.Contains("o conjunto não pôde ser selecionado de novo como foi pedido", undeclared.Page, StringComparison.Ordinal);
        Assert.All([leavingOut, undeclared], page => Assert.False(OffersToApprove(page)));
        Assert.Equal((HttpStatusCode.SeeOther, PageOf(request), ""), (sent.Status, sent.Location, await world.Inner.ScalarAsync(Decided)));
    }

    private static bool OffersToApprove(Reply page) => new HtmlParser().ParseDocument(page.Page).GetElementById("aprovar") is not null;
}
