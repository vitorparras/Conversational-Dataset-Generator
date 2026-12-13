using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Ingestion.Contracts.Reversal;
using Core.Persistence.Content.Reversal;
using Core.Persistence.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using static Core.Host.Tests.ReversalScreensWorld;

namespace Core.Host.Tests;

/// <summary>
/// The screens of the request to reverse a marker and of its authorization (issues 614 and 615) behind the real gates, over a database of their own: the request is one marker in one item, and
/// what reaches more, or a marker the item does not hold, is refused on the screen and recorded; the request tells who is missing and shows no identity; the others of the curation see it,
/// with why and what for, and decide on a page of its own, which records the reading of the text; whoever asked never decides; whoever is not of the curation of the domain gets the answer
/// of a route that does not exist.
/// </summary>
[Trait("Category", "Database")]
public sealed class ReversalRoutesTests
{
    private const string Missing = "/zqx-nao-existe-9741";
    private const string NotInItem = "PESSOA_00000001";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task MarkerNotInTheItemIsRefusedByScopeWithTheReason()
    {
        await using var world = await StartAsync();
        var (item, _) = await world.ItemAsync();

        var page = await world.PostAsync(ScreenPaths.ReversalAsk, Draft(item, NotInItem));

        Assert.Equal(HttpStatusCode.OK, page.Status);
        Assert.Matches(Error("marcador", "Este marcador não está no item. A recusa foi registrada."), page.Page);
        Assert.Contains($"value=\"{NotInItem}\"", page.Page, StringComparison.Ordinal);
        Assert.Equal(
            ($"item_text|{item}|reversal_request_refused|reversal_scope|{NotInItem}|{world.Curator}|true", "0"),
            (await world.ScalarAsync(LastEvent), await world.ScalarAsync(CountRequests)));
    }

    [DatabaseFact]
    public async Task AnnotatorRequestIsRefusedAndRecordedWithWhoWhenAndScope()
    {
        await using var world = await StartAsync();
        var (item, marker) = await world.ItemAsync();
        var draft = new ReversalRequestDraft { Item = item.ToString(CultureInfo.InvariantCulture), Marker = marker, Term = "30", Reason = "zqx-motivo", Use = "zqx-uso" };

        using var access = await world.Desk.OpenAsync(Token) ?? throw new InvalidOperationException("The key was not read.");
        var asked = await access.Requests.AskAsync(SubmissionWorld.Domain, Annotator, draft, Token);

        Assert.Equal(ReversalOutcome.NotCuration, asked.Outcome);
        Assert.Equal(
            ($"item_text|{item}|reversal_request_refused|reversal_function|{marker}|{Annotator}|true", "0"),
            (await world.ScalarAsync(LastEvent), await world.ScalarAsync(CountRequests)));
    }

    [DatabaseFact]
    public async Task AuthorizingOwnRequestIsRefusedByTheApplicationAndRecorded()
    {
        await using var world = await StartAsync();
        var (request, _) = await world.AskedAsync();

        var page = await world.PostAsync(ScreenPaths.ReversalDecideOf(request), Decision("autorizar", world.Tomorrow));

        Assert.Equal(HttpStatusCode.OK, page.Status);
        Assert.Contains("Você não autoriza o próprio pedido. A tentativa foi registrada.", page.Page, StringComparison.Ordinal);
        Assert.Equal(
            ($"reversal_request|{request}|reversal_authorization_refused|reversal_self||{world.Curator}|true", "0"),
            (await world.ScalarAsync(LastEvent), await world.ScalarAsync(CountAuthorizations)));
    }

    [DatabaseFact]
    public async Task AuthorizationByWhoIsNotCurationOfTheDomainIsRefused()
    {
        await using var world = await StartAsync();
        var (request, _) = await world.AskedAsync();
        var (absentOther, absentAnnotator) = (await world.GetAsync(Missing, world.Other), await world.GetAsync(Missing, Annotator));
        var events = await world.ScalarAsync(CountEvents);

        var theirs = await world.PostAsync(ScreenPaths.ReversalDecideOf(request), Decision("autorizar", world.Tomorrow), world.Other);
        var annotator = await world.PostAsync(ScreenPaths.ReversalDecideOf(request), Decision("autorizar", world.Tomorrow), Annotator);
        var afterTheGate = await world.ScalarAsync(CountEvents);
        using var access = await world.Desk.OpenAsync(Token) ?? throw new InvalidOperationException("The key was not read.");
        var direct = await access.Requests.AuthorizeAsync(new ReversalAct(SubmissionWorld.Domain, request, Annotator), world.Clock.GetUtcNow().AddDays(1), Token);

        Assert.Equal((HttpStatusCode.NotFound, WithoutAddress(absentOther.Page)), (theirs.Status, WithoutAddress(theirs.Page)));
        Assert.Equal((HttpStatusCode.NotFound, WithoutAddress(absentAnnotator.Page)), (annotator.Status, WithoutAddress(annotator.Page)));
        Assert.Equal(events, afterTheGate);
        Assert.Equal(ReversalOutcome.NotCuration, direct.Outcome);
        Assert.Equal(
            ($"reversal_request|{request}|reversal_authorization_refused|reversal_function||{Annotator}|true", "0"),
            (await world.ScalarAsync(LastEvent), await world.ScalarAsync(CountAuthorizations)));
    }

    [DatabaseFact]
    public async Task CurationOfAnotherDomainCannotAskOrAuthorizeTheReversal()
    {
        await using var world = await StartAsync();
        var (request, _) = await world.AskedAsync();
        var (item, marker) = await world.ItemAsync();
        var draft = new ReversalRequestDraft { Item = item.ToString(CultureInfo.InvariantCulture), Marker = marker, Term = "30", Reason = "zqx-motivo", Use = "zqx-uso" };
        using var access = await world.Desk.OpenAsync(Token) ?? throw new InvalidOperationException("The key was not read.");

        var asked = await access.Requests.AskAsync(SubmissionWorld.Domain, world.Other, draft, Token);
        var authorized = await access.Requests.AuthorizeAsync(new ReversalAct(SubmissionWorld.Domain, request, world.Other), world.Clock.GetUtcNow().AddDays(1), Token);

        Assert.Equal((ReversalOutcome.NotCuration, ReversalOutcome.NotCuration), (asked.Outcome, authorized.Outcome));
        Assert.Equal(
            ($"reversal_request|{request}|reversal_authorization_refused|reversal_function||{world.Other}|true", "1", "0"),
            (await world.ScalarAsync(LastEvent), await world.ScalarAsync(CountRequests), await world.ScalarAsync(CountAuthorizations)));
    }

    [DatabaseFact]
    public async Task IncompleteRequestFormReturnsWithTheErrorsAndAsksNothing()
    {
        await using var world = await StartAsync();
        var (item, marker) = await world.ItemAsync();
        var events = await world.ScalarAsync(CountEvents);
        var partial = Draft(item, marker);
        (partial["prazo"], partial["motivo"]) = (string.Empty, " ");

        var some = await world.PostAsync(ScreenPaths.ReversalAsk, partial);
        var none = await world.PostAsync(ScreenPaths.ReversalAsk, new Dictionary<string, string>(StringComparer.Ordinal));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (some.Status, none.Status));
        Assert.Matches(Error("prazo", "Diga quantos dias, de 1 a 365."), some.Page);
        Assert.Matches(Error("motivo", "Diga por que precisa da identidade."), some.Page);
        Assert.Equal(2, Regex.Count(some.Page, "aria-invalid=\"true\"", RegexOptions.None, TimeSpan.FromSeconds(1)));
        Assert.Contains($"value=\"{marker}\"", some.Page, StringComparison.Ordinal);
        Assert.Contains(">zqx-uso-sintetico</textarea>", some.Page, StringComparison.Ordinal);
        Assert.Matches(Error("item", "Diga o número do item."), none.Page);
        Assert.Matches(Error("marcador", "Diga o marcador, como PESSOA_00000000."), none.Page);
        Assert.Matches(Error("uso", "Diga o que fará com ela."), none.Page);
        Assert.Equal(5, Regex.Count(none.Page, "aria-invalid=\"true\"", RegexOptions.None, TimeSpan.FromSeconds(1)));
        Assert.Equal(("prazo", "item"), (Focused(some.Page), Focused(none.Page)));
        Assert.Equal(("0", events), (await world.ScalarAsync(CountRequests), await world.ScalarAsync(CountEvents)));
    }

    [DatabaseFact]
    public async Task RequestFormAbove365DaysReturnsWithTheTermErrorAndAsksNothing()
    {
        await using var world = await StartAsync();
        var (item, marker) = await world.ItemAsync();
        var longer = Draft(item, marker);
        longer["prazo"] = "366";

        var form = await world.GetAsync(ScreenPaths.ReversalAsk);
        var sent = await world.PostAsync(ScreenPaths.ReversalAsk, longer);

        Assert.Matches(new Regex("<input id=\"prazo\"[^>]*\\bmax=\"365\"", RegexOptions.None, TimeSpan.FromSeconds(1)), form.Page);
        Assert.Equal(HttpStatusCode.OK, sent.Status);
        Assert.Matches(Error("prazo", "Diga quantos dias, de 1 a 365."), sent.Page);
        Assert.Equal(("prazo", "0"), (Focused(sent.Page), await world.ScalarAsync(CountRequests)));
    }

    [DatabaseFact]
    public async Task DomainWideRequestIsRefusedOnTheScreenAndRecorded()
    {
        await using var world = await StartAsync();
        var (item, marker) = await world.ItemAsync();
        var many = Draft(item, marker);
        many["item"] = $"{item}, 204";
        var markerless = Draft(item, marker);
        markerless["marcador"] = string.Empty;
        var markers = Draft(item, marker);
        markers["marcador"] = $"{marker}, PESSOA_00000002";
        var itemless = Draft(item, marker);
        itemless["item"] = string.Empty;

        var manyPage = await world.PostAsync(ScreenPaths.ReversalAsk, many);
        var manyEvent = await world.ScalarAsync(LastEvent);
        var domainPage = await world.PostAsync(ScreenPaths.ReversalAsk, markerless);
        var domainEvent = await world.ScalarAsync(LastEvent);
        var markersPage = await world.PostAsync(ScreenPaths.ReversalAsk, markers);
        var markersEvent = await world.ScalarAsync(LastEvent);
        var itemlessPage = await world.PostAsync(ScreenPaths.ReversalAsk, itemless);

        Assert.Matches(Error("item", "Um item só. A recusa foi registrada."), manyPage.Page);
        Assert.Matches(Error("marcador", "Sem marcador, o pedido alcança o domínio inteiro. A recusa foi registrada."), domainPage.Page);
        Assert.Matches(Error("marcador", "Um marcador só. A recusa foi registrada."), markersPage.Page);
        Assert.Matches(Error("item", "Sem item, o pedido alcança o domínio inteiro. A recusa foi registrada."), itemlessPage.Page);
        Assert.Equal(
            (Refused("varios-itens"), Refused("dominio"), Refused("varios-marcadores"), Refused("dominio"), "0"),
            (manyEvent, domainEvent, markersEvent, await world.ScalarAsync(LastEvent), await world.ScalarAsync(CountRequests)));

        string Refused(string reach) => $"domain|1|reversal_request_refused|reversal_scope|{reach}|{world.Curator}|true";
    }

    [DatabaseFact]
    public async Task RequestTheChainDidNotTakeComesBackOnTheFormAndAsksNothing()
    {
        await using var world = await StartAsync();
        var (item, marker) = await world.ItemAsync();
        await world.RefuseInTheChainAsync("reversal_requested");

        var refused = await world.PostAsync(ScreenPaths.ReversalAsk, Draft(item, marker));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.Status);
        Assert.Contains("a cadeia de custódia não aceitou o registro, e nada foi pedido; tente de novo em instantes.", refused.Page, StringComparison.Ordinal);
        Assert.Contains($"value=\"{marker}\"", refused.Page, StringComparison.Ordinal);
        Assert.Equal("0", await world.ScalarAsync(CountRequests));
    }

    [DatabaseFact]
    public async Task ReadingTheChainDidNotTakeShowsNoTextAndSaysWhy()
    {
        await using var world = await StartAsync();
        var (request, _) = await world.AskedAsync();
        await world.RefuseInTheChainAsync("reversal_request_read");

        var page = await world.GetAsync(ScreenPaths.ReversalDecideOf(request), world.Second);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, page.Status);
        Assert.Contains("a cadeia de custódia não aceitou o registro, e o pedido segue pendente até ela voltar.", page.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-motivo-sintetico", page.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("Autorizar este pedido até", page.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task DecisionTheChainDidNotTakeRecordsNothingAndSaysWhy()
    {
        await using var world = await StartAsync();
        var (request, _) = await world.AskedAsync();
        await world.RefuseInTheChainAsync("reversal_authorized", "reversal_declined");

        var authorizing = await world.PostAsync(ScreenPaths.ReversalDecideOf(request), Decision("autorizar", world.Tomorrow), world.Second);
        var declining = await world.PostAsync(ScreenPaths.ReversalDecideOf(request), Decision("recusar", string.Empty), world.Second);

        Assert.All([authorizing, declining], refused =>
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.Status);
            Assert.Contains("a cadeia de custódia não aceitou o registro, e o pedido segue pendente até ela voltar.", refused.Page, StringComparison.Ordinal);
            Assert.DoesNotContain("zqx-motivo-sintetico", refused.Page, StringComparison.Ordinal);
        });
        Assert.Contains("Aguarda autorização", (await world.GetAsync(ScreenPaths.ReversalMineOf(request))).Page, StringComparison.Ordinal);
        Assert.Equal(
            ("0", "0"),
            (await world.ScalarAsync(CountAuthorizations), await world.ScalarAsync("SELECT count(*)::text FROM public.custody_event WHERE step IN ('reversal_authorized', 'reversal_declined')")));
    }

    [DatabaseFact]
    public async Task SecondDecisionOnADecidedRequestShowsItAsItStandsAndRecordsNothing()
    {
        await using var world = await StartAsync();
        var (request, _) = await world.AskedAsync();
        _ = await world.PostAsync(ScreenPaths.ReversalDecideOf(request), Decision("autorizar", world.Tomorrow), world.Second);
        var events = await world.ScalarAsync(CountEvents);

        var again = await world.PostAsync(ScreenPaths.ReversalDecideOf(request), Decision("recusar", string.Empty), world.Second);
        var unmarked = await world.GetAsync(ScreenPaths.ReversalDecideOf(request), world.Second);

        Assert.All([again, unmarked], decided =>
        {
            Assert.Equal(HttpStatusCode.OK, decided.Status);
            Assert.Contains($"<h1>Pedido {request}</h1>", decided.Page, StringComparison.Ordinal);
            Assert.Contains($"Autorizado até {world.TomorrowShown}", decided.Page, StringComparison.Ordinal);
            Assert.DoesNotContain("Autorizar este pedido até", decided.Page, StringComparison.Ordinal);
            Assert.DoesNotContain("zqx-motivo-sintetico", decided.Page, StringComparison.Ordinal);
        });
        Assert.Equal(("1", events), (await world.ScalarAsync(CountAuthorizations), await world.ScalarAsync(CountEvents)));
    }

    [DatabaseFact]
    public async Task UnknownDecisionComesBackOnTheFormAndRecordsNothing()
    {
        await using var world = await StartAsync();
        var (request, _) = await world.AskedAsync();

        var unknown = await world.PostAsync(ScreenPaths.ReversalDecideOf(request), Decision("zqx-outra", world.Tomorrow), world.Second);

        Assert.Equal(HttpStatusCode.OK, unknown.Status);
        Assert.Contains("Autorizar este pedido até", unknown.Page, StringComparison.Ordinal);
        Assert.Contains("Aguarda autorização", (await world.GetAsync(ScreenPaths.ReversalMineOf(request))).Page, StringComparison.Ordinal);
        Assert.Equal(
            ("0", "0"),
            (await world.ScalarAsync(CountAuthorizations),
                await world.ScalarAsync("SELECT count(*)::text FROM public.custody_event WHERE step IN ('reversal_authorized', 'reversal_declined', 'reversal_authorization_refused')")));
    }

    [DatabaseFact]
    public async Task UnreadableKeyLeavesEveryPageUnavailableAndAsksNothing()
    {
        await using var world = await StartAsync();
        var (item, marker) = await world.ItemAsync();
        var (request, _) = await world.AskedAsync();
        var events = await world.ScalarAsync(CountEvents);
        world.LoseTheKey();

        var asked = await world.PostAsync(ScreenPaths.ReversalAsk, Draft(item, marker));
        var deciding = await world.GetAsync(ScreenPaths.ReversalDecideOf(request), world.Second);
        var mine = await world.GetAsync(ScreenPaths.ReversalMine);

        Assert.All([asked, deciding, mine], unavailable =>
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.Status);
            Assert.DoesNotContain("zqx-motivo-sintetico", unavailable.Page, StringComparison.Ordinal);
        });
        Assert.Equal(("1", events), (await world.ScalarAsync(CountRequests), await world.ScalarAsync(CountEvents)));
    }

    [DatabaseFact]
    public async Task AnnotatorOpeningTheRequestPageGetsNotFound()
    {
        await using var world = await StartAsync();
        var (request, _) = await world.AskedAsync();
        var absent = await world.GetAsync(Missing, Annotator);

        var answers = new[]
        {
            await world.GetAsync(ScreenPaths.ReversalAsk, Annotator), await world.GetAsync(ScreenPaths.ReversalMine, Annotator),
            await world.GetAsync(ScreenPaths.ReversalMineOf(request), Annotator), await world.GetAsync(ScreenPaths.ReversalAuthorize, Annotator),
            await world.GetAsync(ScreenPaths.ReversalDecideOf(request), Annotator),
        };

        Assert.Equal(HttpStatusCode.NotFound, absent.Status);
        Assert.All(answers, answer => Assert.Equal((HttpStatusCode.NotFound, WithoutAddress(absent.Page)), (answer.Status, WithoutAddress(answer.Page))));
    }

    [DatabaseFact]
    public async Task AnnotatorPostingTheRequestIsDeniedByThePolicy()
    {
        await using var world = await StartAsync();
        var (item, marker) = await world.ItemAsync();
        var events = await world.ScalarAsync(CountEvents);
        var absent = await world.GetAsync(Missing, Annotator);

        var posted = await world.PostAsync(ScreenPaths.ReversalAsk, Draft(item, marker), Annotator);

        Assert.Equal((HttpStatusCode.NotFound, WithoutAddress(absent.Page)), (posted.Status, WithoutAddress(posted.Page)));
        Assert.Equal(("0", events), (await world.ScalarAsync(CountRequests), await world.ScalarAsync(CountEvents)));
    }

    [DatabaseFact]
    public async Task SentRequestShowsWhoIsMissingAndNoIdentity()
    {
        await using var world = await StartAsync();
        var (item, marker) = await world.ItemAsync();

        var sent = await world.PostAsync(ScreenPaths.ReversalAsk, Draft(item, marker));
        var page = await world.GetAsync(sent.Location ?? throw new InvalidOperationException("The answer leads nowhere."));
        var request = long.Parse(await world.ScalarAsync("SELECT max(id)::text FROM content.reversal_request"), CultureInfo.InvariantCulture);
        var later = await world.GetAsync(ScreenPaths.ReversalMineOf(request));

        Assert.Equal((HttpStatusCode.SeeOther, $"{ScreenPaths.ReversalMineOf(request)}?enviado"), (sent.Status, sent.Location));
        Assert.Contains($"<h1>Pedido {request} enviado</h1>", page.Page, StringComparison.Ordinal);
        Assert.Contains($"<h1>Pedido {request}</h1>", later.Page, StringComparison.Ordinal);
        Assert.Contains($"Aguarda autorização</span> Falta outra pessoa da Curadoria de {SubmissionWorld.NameOf(SubmissionWorld.Domain)}.", page.Page, StringComparison.Ordinal);
        Assert.Matches(Fact("Marcador", $"<code>{marker}</code>"), page.Page);
        Assert.Matches(Fact("Item", $"{item}"), page.Page);
        Assert.Matches(Fact("Prazo pedido", "30 dias"), page.Page);
        Assert.DoesNotContain("zqx-original-sintetico", page.Page, StringComparison.Ordinal);
        var recorded = await world.ScalarAsync(
            "SELECT string_agg(item_kind || '|' || item_id || '|' || coalesce(reference, ''), ',') FROM public.custody_event WHERE step = 'reversal_requested'");
        Assert.Equal($"reversal_request|{request}|{marker}", recorded);
    }

    [DatabaseFact]
    public async Task OwnRequestIsNotListedForApproval()
    {
        await using var world = await StartAsync();
        var (request, _) = await world.AskedAsync();

        var mine = await world.GetAsync(ScreenPaths.ReversalAuthorize);
        var theirs = await world.GetAsync(ScreenPaths.ReversalAuthorize, world.Second);
        var opened = await world.GetAsync(ScreenPaths.ReversalDecideOf(request));

        Assert.Contains("Nenhum pedido aguarda você.", mine.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(ScreenPaths.ReversalDecideOf(request), mine.Page, StringComparison.Ordinal);
        Assert.Contains("1 pedido de outra pessoa da Curadoria aguarda você.", theirs.Page, StringComparison.Ordinal);
        Assert.Contains($"href=\"{ScreenPaths.ReversalDecideOf(request)}\"", theirs.Page, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.ReversalMineOf(request)), (opened.Status, opened.Location));
    }

    [DatabaseFact]
    public async Task DirectPostOnOwnRequestIsRefused()
    {
        await using var world = await StartAsync();
        var (request, _) = await world.AskedAsync();

        var authorized = await world.PostAsync(ScreenPaths.ReversalDecideOf(request), Decision("autorizar", world.Tomorrow));
        var declined = await world.PostAsync(ScreenPaths.ReversalDecideOf(request), Decision("recusar", string.Empty));
        var page = await world.GetAsync(ScreenPaths.ReversalMineOf(request));

        Assert.All([authorized, declined], answer => Assert.Contains("Você não autoriza o próprio pedido.", answer.Page, StringComparison.Ordinal));
        Assert.Contains("Aguarda autorização", page.Page, StringComparison.Ordinal);
        Assert.Equal(
            ("0", "2", "0"),
            (await world.ScalarAsync(CountAuthorizations), await world.ScalarAsync("SELECT count(*)::text FROM public.custody_event WHERE reason = 'reversal_self'"),
                await world.ScalarAsync("SELECT count(*)::text FROM public.custody_event WHERE step = 'reversal_declined'")));
    }

    [DatabaseFact]
    public async Task DirectPostOnOwnRequestWithoutADayIsRefused()
    {
        await using var world = await StartAsync();
        var (request, _) = await world.AskedAsync();

        var blank = await world.PostAsync(ScreenPaths.ReversalDecideOf(request), Decision("autorizar", string.Empty));
        var unknown = await world.PostAsync(ScreenPaths.ReversalDecideOf(request), Decision("zqx-outra", world.Tomorrow));

        Assert.All([blank, unknown], answer =>
        {
            Assert.Contains("Você não autoriza o próprio pedido.", answer.Page, StringComparison.Ordinal);
            Assert.DoesNotContain("zqx-motivo-sintetico", answer.Page, StringComparison.Ordinal);
        });
        Assert.Equal(
            ("0", "2", "0"),
            (await world.ScalarAsync(CountAuthorizations), await world.ScalarAsync("SELECT count(*)::text FROM public.custody_event WHERE reason = 'reversal_self'"),
                await world.ScalarAsync("SELECT count(*)::text FROM public.custody_event WHERE step = 'reversal_request_read'")));
    }

    [DatabaseFact]
    public async Task PendingRequestShowsReasonUseAndTermAndNoIdentity()
    {
        await using var world = await StartAsync();
        var (request, item) = await world.AskedAsync();

        var page = await world.GetAsync(ScreenPaths.ReversalDecideOf(request), world.Second);

        Assert.Equal(HttpStatusCode.OK, page.Status);
        Assert.Contains($"<h1>Pedido {request}</h1>", page.Page, StringComparison.Ordinal);
        Assert.Contains($"</code> no item {item}</p>", page.Page, StringComparison.Ordinal);
        Assert.Matches(Fact("Por que precisa", "zqx-motivo-sintetico"), page.Page);
        Assert.Matches(Fact("O que fará", "zqx-uso-sintetico"), page.Page);
        Assert.Matches(Fact("Prazo pedido", "30 dias"), page.Page);
        Assert.Contains("zqx-curadora, em ", page.Page, StringComparison.Ordinal);
        var offered = DateOnly.FromDateTime(world.Clock.GetUtcNow().UtcDateTime).AddDays(30).ToString("O", CultureInfo.InvariantCulture);
        Assert.Contains($"value=\"{offered}\"", page.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-original-sintetico", page.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ReadingTheRequestTextIsRecordedBeforeOpening()
    {
        await using var world = await StartAsync();
        var (request, _) = await world.AskedAsync();
        var before = await world.ScalarAsync("SELECT count(*)::text FROM public.custody_event WHERE step = 'reversal_request_read'");

        var page = await world.GetAsync(ScreenPaths.ReversalDecideOf(request), world.Second);

        Assert.Contains("zqx-motivo-sintetico", page.Page, StringComparison.Ordinal);
        Assert.Equal(
            ("0", $"reversal_request|{request}|reversal_request_read|administrative_act||{world.Second}|true"),
            (before, await world.ScalarAsync(LastEvent)));
    }

    [DatabaseFact]
    public async Task AuthorizationIsConfirmedOnItsOwnPageForThatRequestOnly()
    {
        await using var world = await StartAsync();
        var (request, _) = await world.AskedAsync();
        var (other, _) = await world.AskedAsync();
        var unconfirmed = await world.GetAsync($"{ScreenPaths.ReversalDecideOf(request)}?autorizado", world.Second);
        var undeclined = await world.GetAsync($"{ScreenPaths.ReversalDecideOf(request)}?recusado", world.Second);

        var past = await world.PostAsync(ScreenPaths.ReversalDecideOf(request), Decision("autorizar", "2020-01-01"), world.Second);
        var sent = await world.PostAsync(ScreenPaths.ReversalDecideOf(request), Decision("autorizar", world.Tomorrow), world.Second);
        var page = await world.GetAsync(sent.Location ?? throw new InvalidOperationException("The answer leads nowhere."), world.Second);

        Assert.All([unconfirmed, undeclined], open =>
        {
            Assert.Contains($"<h1>Pedido {request}</h1>", open.Page, StringComparison.Ordinal);
            Assert.Contains("Autorizar este pedido até (opcional)", open.Page, StringComparison.Ordinal);
        });
        Assert.Matches(Error("validade", "Nada foi autorizado: escolha uma data futura."), past.Page);
        Assert.Contains("value=\"2020-01-01\"", past.Page, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.SeeOther, $"{ScreenPaths.ReversalDecideOf(request)}?autorizado"), (sent.Status, sent.Location));
        Assert.Contains($"<h1>Pedido {request} autorizado</h1>", page.Page, StringComparison.Ordinal);
        Assert.Contains($"quem pediu pode revelar uma vez, até {world.TomorrowShown}.", page.Page, StringComparison.Ordinal);
        Assert.Contains($"Autorizado até {world.TomorrowShown}", (await world.GetAsync(ScreenPaths.ReversalMineOf(request))).Page, StringComparison.Ordinal);
        Assert.Contains("Aguarda autorização", (await world.GetAsync(ScreenPaths.ReversalMineOf(other))).Page, StringComparison.Ordinal);
        var sentAgain = await world.GetAsync($"{ScreenPaths.ReversalMineOf(request)}?{ReversalScreensEndpoint.Sent}");
        Assert.Contains($"<h1>Pedido {request}</h1>", sentAgain.Page, StringComparison.Ordinal);
        Assert.Equal(
            $"{request}|{world.Second}|{world.Tomorrow} 23:59:59",
            await world.ScalarAsync(
                "SELECT string_agg(request_id || '|' || authorized_by || '|' || to_char(valid_until AT TIME ZONE 'UTC', 'YYYY-MM-DD HH24:MI:SS'), ',') FROM content.reversal_authorization"));
    }

    [DatabaseFact]
    public async Task AuthorizationPastItsTermIsShownExpired()
    {
        await using var world = await StartAsync();
        var (request, _) = await world.AskedAsync();
        _ = await world.PostAsync(ScreenPaths.ReversalDecideOf(request), Decision("autorizar", world.Tomorrow), world.Second);
        await world.ExpireInTheDatabaseAsync();
        var shown = await world.LastTermShownAsync();

        var page = await world.GetAsync(ScreenPaths.ReversalMineOf(request));
        var list = await world.GetAsync(ScreenPaths.ReversalMine);
        var again = await world.GetAsync(ScreenPaths.ReversalAuthorize, world.Second);

        Assert.Contains($"a autorização venceu em {shown}.", page.Page, StringComparison.Ordinal);
        Assert.Matches(new Regex($"href=\"{ScreenPaths.ReversalMineOf(request)}\".*?Vencido", RegexOptions.Singleline, TimeSpan.FromSeconds(1)), list.Page);
        Assert.Contains($"href=\"{ScreenPaths.ReversalDecideOf(request)}\"", again.Page, StringComparison.Ordinal);

        var expired = await world.GetAsync(ScreenPaths.ReversalDecideOf(request), world.Second);
        var renewed = await world.PostAsync(ScreenPaths.ReversalDecideOf(request), Decision("autorizar", world.Tomorrow), world.Second);

        Assert.Equal(HttpStatusCode.OK, expired.Status);
        Assert.Contains("Autorizar este pedido até", expired.Page, StringComparison.Ordinal);
        Assert.Contains("zqx-motivo-sintetico", expired.Page, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.SeeOther, $"{ScreenPaths.ReversalDecideOf(request)}?autorizado"), (renewed.Status, renewed.Location));
        Assert.Equal("2", await world.ScalarAsync(CountAuthorizations));
        Assert.Contains($"Autorizado até {world.TomorrowShown}", (await world.GetAsync(ScreenPaths.ReversalMineOf(request))).Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task DecisionFieldOffersTheTermAskedAsItsLimit()
    {
        await using var world = await StartAsync();
        var (request, _) = await world.AskedAsync();

        var page = await world.GetAsync(ScreenPaths.ReversalDecideOf(request), world.Second);

        var field = Regex.Match(page.Page, "<input id=\"validade\"[^>]*>", RegexOptions.None, TimeSpan.FromSeconds(1)).Value;
        Assert.Contains($"value=\"{world.DayAfter(30)}\"", field, StringComparison.Ordinal);
        Assert.Contains($"min=\"{world.DayAfter(0)}\"", field, StringComparison.Ordinal);
        Assert.Contains($"max=\"{world.DayAfter(30)}\"", field, StringComparison.Ordinal);
        Assert.Contains($"aria-describedby=\"validade-dica\"", field, StringComparison.Ordinal);
        Assert.Contains(
            $"<p id=\"validade-dica\" class=\"field__hint\">Vai até {world.DayAfterShown(30)}, o prazo pedido. Para encurtar, escolha um dia antes.</p>", page.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task DecisionFieldStartsAtTheDayInUniversalTimeWhileTheLocalDayIsTheOneBefore()
    {
        await using var world = await StartAsync();
        var (request, _) = await world.AskedAsync();
        world.Clock.Now = new DateTimeOffset(2026, 11, 26, 0, 30, 0, TimeSpan.Zero);

        var page = await world.GetAsync(ScreenPaths.ReversalDecideOf(request), world.Second);

        var field = Regex.Match(page.Page, "<input id=\"validade\"[^>]*>", RegexOptions.None, TimeSpan.FromSeconds(1)).Value;
        Assert.Contains("min=\"2026-11-26\"", field, StringComparison.Ordinal);
        Assert.Contains("max=\"2026-12-26\"", field, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithNoDatabaseDeclaredTheHostSaysItCannot()
    {
        await using var host = await SessionedHost.StartAsync(services => services.AddSingleton(_ => new ServiceCollection().BuildServiceProvider()), ReversalScreensEndpoint.Map, Token);

        using var listed = await host.GetAsync(ScreenPaths.ReversalMine, host.Sessions.Open(7), encrypted: true, Token);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, listed.StatusCode);
    }

    [DatabaseFact]
    public async Task AuthorizationLongerThanTheTermAskedReturnsWithTheErrorAndAuthorizesNothing()
    {
        await using var world = await StartAsync();
        var (request, _) = await world.AskedAsync();
        var events = await world.ScalarAsync(CountEvents);

        var longer = await world.PostAsync(ScreenPaths.ReversalDecideOf(request), Decision("autorizar", world.DayAfter(31)), world.Second);
        var last = await world.ScalarAsync(LastEvent);

        Assert.Equal(HttpStatusCode.OK, longer.Status);
        Assert.Matches(Error("validade", $"Nada foi autorizado: o prazo pedido vai até {world.DayAfterShown(30)}."), longer.Page);
        Assert.Contains($"value=\"{world.DayAfter(31)}\"", longer.Page, StringComparison.Ordinal);
        Assert.Contains("zqx-motivo-sintetico", longer.Page, StringComparison.Ordinal);
        Assert.Equal(("validade", "0"), (Focused(longer.Page), await world.ScalarAsync(CountAuthorizations)));

        // The page given back opens the text again, and that reading is the only event the refusal leaves: no authorization and no refusal of one.
        Assert.Equal(
            (int.Parse(events, CultureInfo.InvariantCulture) + 1, $"reversal_request|{request}|reversal_request_read|administrative_act||{world.Second}|true"),
            (int.Parse(await world.ScalarAsync(CountEvents), CultureInfo.InvariantCulture), last));
    }

    [DatabaseFact]
    public async Task AuthorizationUntilTheLastDayOfTheTermAskedIsRecorded()
    {
        await using var world = await StartAsync();
        var (request, _) = await world.AskedAsync();

        var sent = await world.PostAsync(ScreenPaths.ReversalDecideOf(request), Decision("autorizar", world.DayAfter(30)), world.Second);

        Assert.Equal((HttpStatusCode.SeeOther, $"{ScreenPaths.ReversalDecideOf(request)}?autorizado"), (sent.Status, sent.Location));
        Assert.Equal(
            $"{world.DayAfter(30)} 23:59:59",
            await world.ScalarAsync("SELECT to_char(valid_until AT TIME ZONE 'UTC', 'YYYY-MM-DD HH24:MI:SS') FROM content.reversal_authorization"));
    }

    [DatabaseFact]
    public async Task ExpiredRequestIsListedForApprovalWithTheDayItExpired()
    {
        await using var world = await StartAsync();
        var (expired, _) = await world.AskedAsync();
        var (pending, _) = await world.AskedAsync();
        _ = await world.PostAsync(ScreenPaths.ReversalDecideOf(expired), Decision("autorizar", world.Tomorrow), world.Second);
        await world.ExpireInTheDatabaseAsync();
        var lapsed = (await world.LastTermShownAsync())[..5];

        var list = await world.GetAsync(ScreenPaths.ReversalAuthorize, world.Second);

        Assert.Contains("2 pedidos de outras pessoas da Curadoria aguardam você.", list.Page, StringComparison.Ordinal);
        var expiredRow = $"href=\"{ScreenPaths.ReversalDecideOf(expired)}\">((?!</a>).)*Item [0-9]+ · 30 dias((?!</a>).)*Venceu em {Regex.Escape(lapsed)}<";
        Assert.Matches(new Regex(expiredRow, RegexOptions.Singleline, TimeSpan.FromSeconds(1)), list.Page);
        Assert.Matches(new Regex($"href=\"{ScreenPaths.ReversalDecideOf(pending)}\">((?!Venceu)(?!</a>).)*</a>", RegexOptions.Singleline, TimeSpan.FromSeconds(1)), list.Page);
        Assert.Equal(1, Regex.Count(list.Page, "Venceu em", RegexOptions.None, TimeSpan.FromSeconds(1)));
    }

    [DatabaseFact]
    public async Task DeclineIsRecordedWithWhoWhenAndScope()
    {
        await using var world = await StartAsync();
        var (request, item) = await world.AskedAsync();

        var sent = await world.PostAsync(ScreenPaths.ReversalDecideOf(request), Decision("recusar", string.Empty), world.Second);
        var recorded = await world.ScalarAsync(LastEvent);
        var page = await world.GetAsync(sent.Location ?? throw new InvalidOperationException("The answer leads nowhere."), world.Second);
        var mine = await world.GetAsync(ScreenPaths.ReversalMineOf(request));

        Assert.Equal((HttpStatusCode.SeeOther, $"{ScreenPaths.ReversalDecideOf(request)}?recusado"), (sent.Status, sent.Location));
        Assert.Equal($"reversal_request|{request}|reversal_declined|administrative_act||{world.Second}|true", recorded);
        Assert.Contains($"<h1>Pedido {request} recusado</h1>", page.Page, StringComparison.Ordinal);
        Assert.Contains("a recusa ficou na cadeia de custódia.", page.Page, StringComparison.Ordinal);
        Assert.Contains($"Recusado</span> <code>", mine.Page, StringComparison.Ordinal);
        Assert.Contains($"</code> no item {item}</p>", mine.Page, StringComparison.Ordinal);
        Assert.Equal("0", await world.ScalarAsync(CountAuthorizations));
    }

    [DatabaseFact]
    public async Task ReversalWorksInTheDomainChosenAndNotInTheFirstGranted()
    {
        await using var world = await StartAsync();
        var (request, _) = await world.AskedAsync();
        var other = SubmissionWorld.NameOf(SubmissionWorld.OtherDomain);

        var asking = await world.GetAsync($"{ScreenPaths.ReversalAsk}?{DomainPicker.Field}={other}");
        var first = await world.GetAsync(ScreenPaths.ReversalMine);
        var chosen = await world.GetAsync($"{ScreenPaths.ReversalMine}?{DomainPicker.Field}={other}");
        var followed = await world.GetAsync($"{ScreenPaths.ReversalMineOf(request)}?{DomainPicker.Field}={other}");
        var deciding = await world.GetAsync(ScreenPaths.ReversalDecideOf(request), world.Second);

        Assert.Contains($"id=\"{ActiveDomain.Field}\" name=\"{ActiveDomain.Field}\" value=\"{SubmissionWorld.NameOf(SubmissionWorld.Domain)}\"", deciding.Page, StringComparison.Ordinal);
        Assert.Contains($"id=\"{ActiveDomain.Field}\" name=\"{ActiveDomain.Field}\" value=\"{other}\"", asking.Page, StringComparison.Ordinal);
        Assert.Contains(ScreenPaths.ReversalMineOf(request), first.Page, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.NotFound), (chosen.Status, followed.Status));
        Assert.DoesNotContain(ScreenPaths.ReversalMineOf(request), chosen.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task MissingOrOtherDomainRequestAnswersNotFound()
    {
        await using var world = await StartAsync();
        var (request, _) = await world.AskedAsync();
        var (absent, absentSecond, absentOther) = (await world.GetAsync(Missing), await world.GetAsync(Missing, world.Second), await world.GetAsync(Missing, world.Other));

        var answers = new[]
        {
            (await world.GetAsync(ScreenPaths.ReversalMineOf(request + 100)), absent), (await world.GetAsync(ScreenPaths.ReversalDecideOf(request + 100), world.Second), absentSecond),
            (await world.GetAsync(ScreenPaths.ReversalMineOf(request), world.Second), absentSecond),
        };
        var theirs = new[] { await world.GetAsync(ScreenPaths.ReversalMineOf(request), world.Other), await world.GetAsync(ScreenPaths.ReversalDecideOf(request), world.Other) };

        Assert.All(answers, pair => Assert.Equal((HttpStatusCode.NotFound, WithoutAddress(pair.Item2.Page)), (pair.Item1.Status, WithoutAddress(pair.Item1.Page))));
        Assert.All(theirs, answer => Assert.Equal((HttpStatusCode.NotFound, WithoutAddress(absentOther.Page)), (answer.Status, WithoutAddress(answer.Page))));
    }

    [DatabaseFact]
    public async Task ListFilterAndPageStayInTheAddress()
    {
        await using var world = await StartAsync();
        var asked = new List<(long Id, long Item)>();
        for (var made = 0; made <= ReversalPage.Size; made++)
        {
            asked.Add(await world.AskedAsync());
        }

        var first = await world.GetAsync(ScreenPaths.ReversalAuthorize, world.Second);
        var second = await world.GetAsync($"{ScreenPaths.ReversalAuthorize}?pagina=2", world.Second);
        var filtered = await world.GetAsync($"{ScreenPaths.ReversalAuthorize}?item={asked[3].Item}", world.Second);
        var pending = await world.GetAsync($"{ScreenPaths.ReversalMine}?situacao=pendente&pagina=2");
        var declined = await world.GetAsync($"{ScreenPaths.ReversalMine}?situacao=recusado");

        Assert.Contains($"{ReversalPage.Size + 1} pedidos de outras pessoas da Curadoria aguardam você.", first.Page, StringComparison.Ordinal);
        Assert.Contains($"href=\"{ScreenPaths.ReversalAuthorize}?pagina=2\"", first.Page, StringComparison.Ordinal);
        Assert.Equal(ReversalPage.Size, Links(first.Page, ScreenPaths.ReversalAuthorize));
        Assert.Equal(1, Links(second.Page, ScreenPaths.ReversalAuthorize));
        Assert.Contains($"href=\"{ScreenPaths.ReversalDecideOf(asked[0].Id)}\"", second.Page, StringComparison.Ordinal);
        Assert.Equal(1, Links(filtered.Page, ScreenPaths.ReversalAuthorize));
        Assert.Contains($"href=\"{ScreenPaths.ReversalDecideOf(asked[3].Id)}\"", filtered.Page, StringComparison.Ordinal);
        Assert.Contains($"value=\"{asked[3].Item}\"", filtered.Page, StringComparison.Ordinal);
        Assert.Equal(1, Links(pending.Page, ScreenPaths.ReversalMine));
        Assert.Contains($"href=\"{ScreenPaths.ReversalMine}?situacao=pendente&pagina=1\"", pending.Page, StringComparison.Ordinal);
        Assert.Contains("<option value=\"pendente\" selected", pending.Page, StringComparison.Ordinal);
        Assert.Equal(0, Links(declined.Page, ScreenPaths.ReversalMine));
    }

    private static Dictionary<string, string> Decision(string chosen, string until) =>
        new(StringComparer.Ordinal) { ["decisao"] = chosen, ["validade"] = until };

    /// <summary>The field the page puts the focus on.</summary>
    private static string Focused(string page) =>
        Regex.Match(page, "<(?:input|textarea) id=\"([a-z]+)\"[^>]*\\bautofocus\\b", RegexOptions.None, TimeSpan.FromSeconds(1)).Groups[1].Value;

    private static int Links(string page, string under) =>
        Regex.Count(page, $"href=\"{Regex.Escape(under)}/[0-9]+\"", RegexOptions.None, TimeSpan.FromSeconds(1));

    /// <summary>The page without the addresses its forms send to, which name the route asked; the rest of a page that is not there is the same for every route.</summary>
    private static string WithoutAddress(string page) => Regex.Replace(page, "action=\"[^\"]*\"", string.Empty, RegexOptions.None, TimeSpan.FromSeconds(1));

    private static Regex Error(string field, string words) =>
        new($"id=\"{field}\"[^>]*aria-invalid=\"true\"[\\s\\S]*?<p id=\"{field}-erro\" class=\"field__error\" role=\"alert\">{Regex.Escape(words)}</p>", RegexOptions.None, TimeSpan.FromSeconds(1));

    private static Regex Fact(string term, string value) =>
        new($"<dt>{Regex.Escape(term)}</dt>\\s*<dd>{Regex.Escape(value)}</dd>", RegexOptions.None, TimeSpan.FromSeconds(1));
}
