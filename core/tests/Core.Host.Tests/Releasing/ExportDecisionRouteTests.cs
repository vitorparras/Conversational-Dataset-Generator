using System.Globalization;
using System.Net;
using AngleSharp.Html.Parser;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Ingestion.Contracts.Residue;
using Core.Persistence.Content.Exporting;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Releasing;

/// <summary>
/// The decision on a request to export behind the real gate and the parts of the root: another person decides, once, on the set that was asked for, and neither the pages nor the log nor the chain
/// tell more than they must.
/// </summary>
[Trait("Category", "Database")]
public sealed class ExportDecisionRouteTests
{
    private const string Decided = "SELECT COALESCE(string_agg(request_id || ':' || outcome, ',' ORDER BY request_id), '') FROM content.export_decision";
    private const string Opened = "SELECT count(*)::text FROM public.custody_event WHERE step = 'export_request_read'";
    private const string Told = "SELECT string_agg(to_jsonb(e)::text, ' ') FROM public.custody_event e WHERE e.item_kind = 'export_request'";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task OwnRequestIsNotListed()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var (curator, second) = (world.Inner.Curator, world.Inner.Second);
        var request = await AskedAsync(world);

        var own = await world.AnswerAsync(HttpMethod.Get, ScreenPaths.Releases, curator);
        var others = await world.AnswerAsync(HttpMethod.Get, ScreenPaths.Releases, second);
        var page = await world.AnswerAsync(HttpMethod.Get, PageOf(request), curator);

        Assert.DoesNotContain("Para você decidir", own.Page, StringComparison.Ordinal);
        Assert.Contains("Você pediu", own.Page, StringComparison.Ordinal);
        Assert.Contains("Para você decidir", others.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("Você pediu", others.Page, StringComparison.Ordinal);
        Assert.Contains("Você fez este pedido. Outra pessoa da Curadoria aprova.", page.Page, StringComparison.Ordinal);
        await AssertOnlyLedToThePageAsync(world, request, curator);
        Assert.Equal(("", "0"), (await world.Inner.ScalarAsync(Decided), await world.Inner.ScalarAsync(Opened)));
        AssertUntold(world, own.Page, others.Page, page.Page);
    }

    [DatabaseFact]
    public async Task ChainCarriesBothPeopleAndTheSelection()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var (curator, second) = (world.Inner.Curator, world.Inner.Second);
        var request = await AskedAsync(world);

        var opened = await world.AnswerAsync(HttpMethod.Get, PageOf(request), second);
        var confirming = await world.AnswerAsync(HttpMethod.Get, ApproveOf(request), second);
        var sent = await SendAsync(world, ApproveOf(request), second);
        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, sent);
        var approved = await world.AnswerAsync(HttpMethod.Get, sent.Location!, second);

        Assert.All([opened, confirming], page => Assert.Contains(ReleaseCase.Recipient, page.Page, StringComparison.Ordinal));
        Assert.Equal("2", await world.Inner.ScalarAsync(Opened));
        Assert.Equal($"{PageOf(request)}?{ReleaseDecisionEndpoint.Decided}", sent.Location);
        Assert.Contains("a aprovação foi gravada", approved.Page, StringComparison.Ordinal);
        Assert.Contains("Aprovado até", approved.Page, StringComparison.Ordinal);
        Assert.Equal($"{request}:approved", await world.Inner.ScalarAsync(Decided));
        var kept = await world.Inner.ScalarAsync("SELECT campaign_id || '|' || selection_digest FROM content.export_request");
        var recorded = await world.Inner.ScalarAsync("SELECT actor_person_id || '|' || item_id || '|' || reference FROM public.custody_event WHERE step = 'export_approved'");
        Assert.StartsWith($"{second}|{request}|campanha={kept.Split('|')[0]};itens=3;fora=0;conjunto={kept.Split('|')[1]};pediu={curator};ate=", recorded, StringComparison.Ordinal);

        await world.EmptyOneAsync();
        var changed = await world.AnswerAsync(HttpMethod.Get, PageOf(request), curator);
        Assert.Contains("o conjunto mudou depois do pedido", changed.Page, StringComparison.Ordinal);
        Assert.Contains("Faça outro pedido", changed.Page, StringComparison.Ordinal);
        AssertUntold(world, approved.Page, changed.Page, await world.Inner.ScalarAsync(Told));
    }

    [DatabaseFact]
    public async Task PageShowsNoTextOfTheMaterial()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var second = world.Inner.Second;
        var request = await AskedAsync(world, check: null);
        var code = await world.Inner.ScalarAsync("SELECT code FROM content.item_text ORDER BY id DESC LIMIT 1");
        await CloseAsync(world, request, new ExportCheck(ExportCheckOutcome.Blocked) { Findings = [new ExportFinding(code, ResidueKind.MapName)] });

        string[] pages =
        [
            (await world.AnswerAsync(HttpMethod.Get, ScreenPaths.Releases, second)).Page, (await world.AnswerAsync(HttpMethod.Get, PageOf(request), second)).Page,
            (await world.AnswerAsync(HttpMethod.Get, ApproveOf(request), second)).Page, (await world.AnswerAsync(HttpMethod.Get, RefuseOf(request), second)).Page
        ];

        Assert.Contains("a produção vai parar nesses itens", pages[1], StringComparison.Ordinal);
        Assert.Contains("Aprovar esta exportação?", pages[2], StringComparison.Ordinal);
        Assert.All(pages, page => Assert.All(["zqx um", "zqx dois", "zqx tres", "zqx-bruto", ReversalScreensWorld.Original], text => Assert.DoesNotContain(text, page, StringComparison.Ordinal)));
    }

    [DatabaseFact]
    public async Task RequestWhoseCheckDidNotEndWellIsNeverApprovedAndIsRefusedForAReasonOfTheList()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var second = world.Inner.Second;
        foreach (var check in new ExportCheckOutcome?[] { null, ExportCheckOutcome.Changed, ExportCheckOutcome.Unread })
        {
            var request = await AskedAsync(world, check);
            var page = await world.AnswerAsync(HttpMethod.Get, PageOf(request), second);
            var confirming = await world.AnswerAsync(HttpMethod.Get, ApproveOf(request), second);
            var approving = await SendAsync(world, ApproveOf(request), second);
            var unsaid = await SendAsync(world, RefuseOf(request), second, "0");
            var before = await world.Inner.ScalarAsync($"SELECT count(*)::text FROM content.export_decision WHERE request_id = {request}");
            var refused = await SendAsync(world, RefuseOf(request), second, nameof(ExportRefusalReason.WrongCondition));

            Assert.Null(new HtmlParser().ParseDocument(page.Page).GetElementById("aprovar"));
            Assert.All([confirming, approving], answer => Assert.Equal((HttpStatusCode.SeeOther, PageOf(request)), (answer.Status, answer.Location)));
            Assert.Contains("Escolha o motivo.", unsaid.Page, StringComparison.Ordinal);
            Assert.Equal(("0", $"{PageOf(request)}?{ReleaseDecisionEndpoint.Decided}"), (before, refused.Location));
            Assert.Contains("Recusado: Condição de uso errada", (await world.AnswerAsync(HttpMethod.Get, PageOf(request), world.Inner.Curator)).Page, StringComparison.Ordinal);
        }
    }

    [DatabaseFact]
    public async Task SetThatChangedAfterTheRequestIsNotApproved()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var request = await AskedAsync(world);
        await world.EmptyOneAsync();

        var page = await world.AnswerAsync(HttpMethod.Get, PageOf(request), world.Inner.Second);
        var sent = await SendAsync(world, ApproveOf(request), world.Inner.Second);

        Assert.Contains("o conjunto mudou depois do pedido", page.Page, StringComparison.Ordinal);
        Assert.Null(new HtmlParser().ParseDocument(page.Page).GetElementById("aprovar"));
        Assert.Equal((HttpStatusCode.SeeOther, PageOf(request), ""), (sent.Status, sent.Location, await world.Inner.ScalarAsync(Decided)));
    }

    // One approves and another refuses at once: whoever comes second is led to the decision that is there, and so is whoever sends theirs again.
    [DatabaseFact]
    public async Task TwoDecisionsAtOnceLeaveOneAndTheOtherSeesIt()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var third = await ReleaseWorld.PersonAsync(world.Inner, "zqx-curadora-3", PersonFunctions.Curation, SubmissionWorld.Domain);
        var request = await AskedAsync(world);

        var both = await Task.WhenAll(SendAsync(world, ApproveOf(request), world.Inner.Second), SendAsync(world, RefuseOf(request), third, nameof(ExportRefusalReason.Other)));
        var again = await SendAsync(world, ApproveOf(request), world.Inner.Second);

        Assert.All([.. both, again], answer => ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, answer));
        Assert.Single(both, answer => answer.Location!.EndsWith(ReleaseDecisionEndpoint.Decided, StringComparison.Ordinal));
        Assert.Equal((PageOf(request), "1"), (again.Location, await world.Inner.ScalarAsync("SELECT count(*)::text FROM content.export_decision")));
    }

    [DatabaseFact]
    public async Task FunctionTakenAfterThePageOpenedAndAnotherDomainAnswerAsMissing()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var second = world.Inner.Second;
        var request = await AskedAsync(world);
        var elsewhere = await ReleaseWorld.PersonAsync(world.Inner, "zqx-curadora-de-fora", PersonFunctions.Curation, SubmissionWorld.OtherDomain);
        ReleaseWorld.AssertStatus(HttpStatusCode.OK, await world.AnswerAsync(HttpMethod.Get, ApproveOf(request), second));
        await SeededGrants.RevokeAsync(world.Inner.Submissions.Database, second, SubmissionWorld.NameOf(SubmissionWorld.Domain));

        foreach (var person in new[] { second, elsewhere })
        {
            foreach (var route in new[] { PageOf(request), ApproveOf(request), RefuseOf(request) })
            {
                ReleaseWorld.AssertStatus(HttpStatusCode.NotFound, await world.AnswerAsync(HttpMethod.Get, route, person));
            }

            ReleaseWorld.AssertStatus(HttpStatusCode.NotFound, await SendAsync(world, ApproveOf(request), person));
        }

        ReleaseWorld.AssertStatus(HttpStatusCode.NotFound, await world.AnswerAsync(HttpMethod.Get, PageOf(request + 1), world.Inner.Curator));
        Assert.Equal("", await world.Inner.ScalarAsync(Decided));
    }

    [DatabaseFact]
    public async Task ChainThatRefusesTheDecisionLeavesTheRequestWaiting()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var request = await AskedAsync(world);
        await world.Inner.LoseEveryLinkAsync("export_approved");

        var sent = await SendAsync(world, ApproveOf(request), world.Inner.Second);

        ReleaseWorld.AssertStatus(HttpStatusCode.ServiceUnavailable, sent);
        Assert.Contains("nada foi aberto nem decidido", sent.Page, StringComparison.Ordinal);
        Assert.Equal("", await world.Inner.ScalarAsync(Decided));
        AssertUntold(world, sent.Page);
    }

    [DatabaseFact]
    public async Task ChainThatRefusesTheOpeningShowsNobodyWhoReceives()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var request = await AskedAsync(world);
        await world.Inner.LoseEveryLinkAsync("export_request_read");

        var (page, confirming) = (await world.AnswerAsync(HttpMethod.Get, PageOf(request), world.Inner.Second), await world.AnswerAsync(HttpMethod.Get, ApproveOf(request), world.Inner.Second));

        Assert.All([page, confirming], answer => ReleaseWorld.AssertStatus(HttpStatusCode.ServiceUnavailable, answer));
        Assert.All([page, confirming], answer => Assert.Null(new HtmlParser().ParseDocument(answer.Page).GetElementById("aprovar")));
        Assert.All([page, confirming], answer => Assert.Null(new HtmlParser().ParseDocument(answer.Page).GetElementById("confirmar")));
        AssertUntold(world, page.Page, confirming.Page);
    }

    private static string PageOf(long request) => ScreenPaths.ReleaseOf(ScreenPaths.ReleaseDecision, request);

    private static string ApproveOf(long request) => ScreenPaths.ReleaseOf(ScreenPaths.ReleaseApprove, request);

    private static string RefuseOf(long request) => ScreenPaths.ReleaseOf(ScreenPaths.ReleaseRefuse, request);

    /// <summary>The curator of the first domain asks for the export, and its check ends as given.</summary>
    private static async Task<long> AskedAsync(ReleaseWorld world, ExportCheckOutcome? check = ExportCheckOutcome.Clear)
    {
        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, await world.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseNew, world.Inner.Curator, await ExportRouteTests.FormAsync(world)));
        var request = long.Parse(await world.Inner.ScalarAsync("SELECT max(id)::text FROM content.export_request"), CultureInfo.InvariantCulture);
        if (check is { } ended)
        {
            await CloseAsync(world, request, new ExportCheck(ended));
        }

        return request;
    }

    private static Task CloseAsync(ReleaseWorld world, long request, ExportCheck check) =>
        ExportChecks.CloseAsync(world.Inner.Submissions.DataSource, SubmissionWorld.Domain, request, check, Token);

    private static Task<Reply> SendAsync(ReleaseWorld world, string route, long person, string reason = "") =>
        world.AnswerAsync(HttpMethod.Post, route, person, new Dictionary<string, string> { [ReleaseDecisionEndpoint.ReasonField] = reason });

    private static async Task AssertOnlyLedToThePageAsync(ReleaseWorld world, long request, long person)
    {
        Reply[] answers =
        [
            await world.AnswerAsync(HttpMethod.Get, ApproveOf(request), person), await world.AnswerAsync(HttpMethod.Get, RefuseOf(request), person),
            await SendAsync(world, ApproveOf(request), person), await SendAsync(world, RefuseOf(request), person, nameof(ExportRefusalReason.Other))
        ];
        Assert.All(answers, answer => Assert.Equal((HttpStatusCode.SeeOther, PageOf(request)), (answer.Status, answer.Location)));
    }

    /// <summary>Neither who receives nor the contract is in a line of the log, nor in what is given.</summary>
    private static void AssertUntold(ReleaseWorld world, params string[] given)
    {
        Assert.NotEmpty(world.Logged);
        Assert.All([.. world.Logged, .. given], text => Assert.All([ReleaseCase.Recipient, ReleaseCase.Contract], typed => Assert.DoesNotContain(typed, text, StringComparison.Ordinal)));
    }
}
