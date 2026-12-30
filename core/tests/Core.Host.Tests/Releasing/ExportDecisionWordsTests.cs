using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using Core.Export;
using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Persistence.Content.Exporting;
using static Core.Host.Tests.Releasing.ReleaseCase;

namespace Core.Host.Tests.Releasing;

/// <summary>What the pages of a request must leave out or say so that nobody decides by something that was not measured, does not hold or was already decided.</summary>
public sealed partial class ExportDecisionWordsTests
{
    [Theory]
    [InlineData("decidir", true)]
    [InlineData("decidir-mudou", false)]
    [InlineData("decidir-impedida", false)]
    [InlineData("aprovado", false)]
    public async Task LimitsAreShownOnlyToWhoDecidesOnTheSetAskedForOnceItWasMeasured(string slug, bool isShown)
    {
        var page = await ScreenPattern.DocumentAsync(typeof(ReleaseDecisionScreen), Decisions[slug]);

        Assert.Equal(isShown, page.Body!.TextContent.Contains("Mínimos do domínio", StringComparison.Ordinal));
    }

    [Fact]
    public async Task LimitsSayWhetherEachIsMetAndNeverWhatWasMeasured()
    {
        var view = View(Standing, floors: new ExportFloors(40, 1, null));
        // The limits are part of the digest, so the request is one made under the same ones.
        var asked = Asked with { Digest = view.Selection.Digest! };

        var page = await ScreenPattern.DocumentAsync(typeof(ReleaseDecisionScreen), Deciding(new ReleaseDecision(asked, view), Opened));

        var limits = page.QuerySelectorAll("table").Single(table => table.TextContent.Contains("Mínimos do domínio", StringComparison.Ordinal));
        Assert.Equal([("40", "Não atende"), ("1", "Atende")], ScreenPattern.RowsOf(limits).Select(row => (row[1], row[2])));
    }

    // Nothing says the set is another, and nothing says it is still good to go.
    [Fact]
    public async Task ApprovalThatIsStoppedNowIsNotShownAsStandingNorAsWithoutValidity()
    {
        foreach (var now in new[] { View(Standing with { OpenReports = 2 }), View(Waiting), null })
        {
            var page = await ScreenPattern.DocumentAsync(typeof(ReleaseDecisionScreen), Deciding(new ReleaseDecision(Approved, now)));

            Assert.Equal("Aprovado, mas impedido agora", ScreenPattern.Read(page.QuerySelector(".mark")!));
            Assert.Equal(now is null, page.Body!.TextContent.Contains("o conjunto não pôde ser selecionado de novo como foi pedido", StringComparison.Ordinal));
            Assert.Equal(now is not null, page.Body.TextContent.Contains("O que impede", StringComparison.Ordinal));
            Assert.Equal(now is null, page.GetElementById("pedir") is not null);
        }
    }

    [Theory]
    [InlineData("aprovado-impedido", "algo impede a saída agora. Resolva o que está abaixo: se o conjunto continuar o mesmo, a aprovação volta a valer até 27/12/2026; se mudar, faça outro pedido.", false)]
    [InlineData("aprovado-sem-saida", "algo impede a saída, e não se resolve neste pedido: a aprovação não volta a valer. Veja abaixo o motivo e faça outro pedido.", true)]
    [InlineData("aprovado-nao-medido", "o conjunto não pôde ser selecionado de novo como foi pedido; fale com a Administração técnica. Enquanto isso, a aprovação não vale. Se não houver como voltar, faça outro pedido.", true)]
    [InlineData("aprovado-mudou", "o conjunto mudou depois da aprovação. Faça outro pedido.", true)]
    public async Task ApprovalThatIsStoppedSaysWhetherToMendItOrToAskAgain(string slug, string told, bool offersAnother)
    {
        var page = await ScreenPattern.DocumentAsync(typeof(ReleaseDecisionScreen), Decisions[slug]);

        var notice = Assert.Single(page.QuerySelectorAll(".notice"));
        Assert.Equal("alert", notice.GetAttribute("role"));
        Assert.EndsWith(told, notice.TextContent.Trim(), StringComparison.Ordinal);
        Assert.Equal(offersAnother, page.GetElementById("pedir") is not null);
    }

    // What the server mends keeps the request, so the table cannot send whoever reads to ask again beside a notice that says to wait.
    [Theory]
    [InlineData(ShiftStanding.Unread)]
    [InlineData(ShiftStanding.NotDrawn)]
    public async Task ApprovalStoppedByTheServerIsNotToldToAskAgain(ShiftStanding shift)
    {
        var page = await ScreenPattern.DocumentAsync(typeof(ReleaseDecisionScreen), Deciding(new ReleaseDecision(Approved, View(Standing with { Shift = shift })), isOwn: true));

        Assert.Contains("a aprovação volta a valer até 27/12/2026", page.QuerySelector(".notice")!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("peça de novo", page.Body!.TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Null(page.GetElementById("pedir"));
    }

    [Fact]
    public async Task ApprovalThatHoldsAndARequestStillToDecideAreNotToldToMendAnything()
    {
        foreach (var slug in new[] { "aprovado", "decidir-impedida" })
        {
            var page = await ScreenPattern.DocumentAsync(typeof(ReleaseDecisionScreen), Decisions[slug]);

            Assert.DoesNotContain("algo impede a saída", page.Body!.TextContent, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void SetNotMeasuredIsNeitherAnotherNorTheOneAskedFor()
    {
        var unmeasured = new ReleaseDecision(Asked, View(Waiting));

        Assert.Equal((false, false, false), (unmeasured.IsChanged, unmeasured.IsTheSame, unmeasured.CanBeApproved));
        Assert.True(new ReleaseDecision(Asked, View(Standing)).IsTheSame);
        Assert.False(new ReleaseDecision(Asked, null).IsTheSame);
    }

    [Theory]
    [InlineData("decidir", false)]
    [InlineData("aprovado", true)]
    [InlineData("vencido", true)]
    public async Task StandingIsToldOnlyOfARequestAlreadyDecided(string slug, bool isTold)
    {
        var page = await ScreenPattern.DocumentAsync(typeof(ReleaseDecisionScreen), Decisions[slug]);

        Assert.Equal(isTold, TermsOf(page).Contains("Situação"));
        Assert.DoesNotContain("À espera de aprovação", page.Body!.TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public async Task ItemsWithoutContentAreToldOnlyWhenThereAreAny(int emptied, bool isTold)
    {
        var asked = Asked with { Totals = new ExportTotals(5, 1, emptied) };

        var page = await ScreenPattern.DocumentAsync(typeof(ReleaseDecisionScreen), Deciding(new ReleaseDecision(asked, View(Standing)), Opened));

        Assert.Equal(isTold, TermsOf(page).Contains("Sem conteúdo disponível"));
    }

    [Fact]
    public async Task ConfirmingSaysWhatWillBeDoneAndPromisesNoDate()
    {
        var (approving, refusing) = (await ConfirmAsync(Opened), await ConfirmAsync(null));

        Assert.Equal(("Aprovar esta exportação?", "Aprovar exportação"), HeadingAndButton(approving));
        Assert.Contains("O arquivo entregue não volta.", approving.Body!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotMatch(Date(), approving.Body.TextContent);
        Assert.Equal(("Recusar o pedido 12", "Recusar pedido"), HeadingAndButton(refusing));
        Assert.Contains("Quem pediu vê o motivo. A recusa não se desfaz.", refusing.Body!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("vale por 7 dias", refusing.Body.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhatWaitsForThePersonTellsItsItemsAndItsDay()
    {
        var page = await ScreenPattern.DocumentAsync(typeof(ReleaseListScreen), Listing(new ExportPage([], 0), new ExportPage([Asked], 1)));

        Assert.Equal([["Exportação 12", "Nada que a produção barre", "5", "20/12/2026"]], ScreenPattern.RowsOf(page));
    }

    [GeneratedRegex(@"\d{2}/\d{2}/\d{4}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Date();

    private static Task<IHtmlDocument> ConfirmAsync(ExportParties? parties) => ScreenPattern.DocumentAsync(
        typeof(ReleaseConfirmScreen),
        new Dictionary<string, object?> { [nameof(ReleaseConfirmScreen.Request)] = Asked, [nameof(ReleaseConfirmScreen.Parties)] = parties });

    private static (string Heading, string Button) HeadingAndButton(IDocument page) =>
        (page.QuerySelector("h1")!.TextContent.Trim(), page.GetElementById("confirmar")!.TextContent.Trim());

    private static IEnumerable<string> TermsOf(IDocument page) => page.QuerySelectorAll("dt").Select(term => term.TextContent.Trim());
}
