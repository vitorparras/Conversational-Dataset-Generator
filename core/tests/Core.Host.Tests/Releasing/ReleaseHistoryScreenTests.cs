using AngleSharp.Html.Dom;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Reading;
using static Core.Host.Tests.Releasing.ReleaseCase;

namespace Core.Host.Tests.Releasing;

/// <summary>What the history of an export draws: what was withheld, each act in its order, the manifest and the delivery, and who receives it only when that was opened.</summary>
public sealed class ReleaseHistoryScreenTests
{
    private const string Withheld = "Retidos, sem conteúdo disponível";

    [Fact]
    public async Task DetailSaysWhatWasRetained()
    {
        var told = FactsOf(await PageAsync(Told, Opened));
        var none = FactsOf(await PageAsync(Told with { Totals = Told.Totals with { Emptied = 0 } }, Opened));

        Assert.Equal(("2 itens", "40 itens", "1.186 itens"), (told[Withheld], told["Ficaram fora"], told["Itens"]));
        Assert.DoesNotContain(Withheld, none.Keys);
    }

    [Fact]
    public async Task ActsAreToldInTheOrderOfTheChainWithWhoDidThem()
    {
        var rows = ScreenPattern.RowsOf(await PageAsync(Told, Opened));

        Assert.Equal(
            [
                ("Pediu", "zqx-pessoa-a"), ("Aprovou", "zqx-pessoa-b"), ("Mandou produzir", "zqx-pessoa-a"), ("Produção parada", "Sistema"), ("Mandou produzir", "zqx-pessoa-a"),
                ("Produção pronta", "Sistema"), ("Retirou o arquivo", "zqx-pessoa-a")
            ],
            rows.Select(row => (row[0], row[1])));
        Assert.Equal("21/12/2026 às 12:00 UTC", rows[^1][2]);
    }

    [Fact]
    public async Task ManifestAndDeliveryAreToldOnlyWhenTheyExist()
    {
        var delivered = FactsOf(await PageAsync(Told, Opened));
        var approved = FactsOf(await PageAsync(Approved, Opened));

        Assert.Equal((Told.Run!.Content, Mark, Told.Handover!.Archive), (delivered["Resumo do conteúdo"], delivered["Marca da entrega"], delivered["Resumo do arquivo"]));
        Assert.Equal("Entregue em 21/12/2026", delivered["Situação"]);
        Assert.Equal("Ainda não produzido", approved["Manifesto"]);
        Assert.Empty(approved.Keys.Intersect(["Resumo do conteúdo", "Marca da entrega", "Resumo do arquivo"]));
    }

    [Theory]
    [InlineData(ContentReadOutcome.NotRecorded, "a cadeia não aceitou o registro; quem recebe não foi aberto, tente em instantes.")]
    [InlineData(ContentReadOutcome.LabelMissing, "quem recebe e o contrato não puderam ser abertos; fale com a Administração técnica.")]
    public async Task ReceiverThatWasNotOpenedIsMissingAndSaidSo(ContentReadOutcome outcome, string told)
    {
        var page = await PageAsync(Told, new ExportParties(outcome));

        Assert.EndsWith(told, ScreenPattern.Read(Assert.Single(page.QuerySelectorAll(".notice"))), StringComparison.Ordinal);
        Assert.Empty(FactsOf(page).Keys.Intersect(["Quem recebe", "Contrato"]));
        Assert.Equal(Told.Acts.Count, ScreenPattern.RowsOf(page).Length);
        ScreenPattern.NoticesSayOneSentence(page.DocumentElement.OuterHtml);
        ScreenPattern.SentencesAreShort(page.DocumentElement.OuterHtml);
    }

    [Fact]
    public async Task EachRequestOfTheListLeadsToItsHistory()
    {
        var page = await ScreenPattern.DocumentAsync(typeof(ReleaseListScreen), Listing(new ExportPage([Delivered with { Id = 10 }, Asked with { Id = 11 }], 2)));

        Assert.Equal(
            [ScreenPaths.ReleaseOf(ScreenPaths.ReleaseHistory, 10), ScreenPaths.ReleaseOf(ScreenPaths.ReleaseHistory, 11)],
            page.QuerySelectorAll("[aria-labelledby='pedidos-legenda'] tbody tr td:last-child a").Select(link => link.GetAttribute("href")));
    }

    private static Task<IHtmlDocument> PageAsync(AskedExport request, ExportParties parties) => ScreenPattern.DocumentAsync(typeof(ReleaseHistoryScreen), History(request, parties));

    private static Dictionary<string, string> FactsOf(IHtmlDocument page) => page.QuerySelectorAll("dt").ToDictionary(term => ScreenPattern.Read(term), term => ScreenPattern.Read(term.NextElementSibling!));
}
