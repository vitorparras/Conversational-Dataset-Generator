using System.Globalization;
using System.Text;
using AngleSharp.Html.Dom;
using Core.Export.Writing;
using Core.Host.Endpoints;
using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Persistence.Content.Exporting;
using static Core.Host.Tests.Releasing.ReleaseCase;

namespace Core.Host.Tests.Releasing;

/// <summary>What the page of a delivery draws, and what the audit of the files with the whole manifest leads to.</summary>
public sealed class ReleaseDeliveryRenderTests
{
    private const string Mark = "BCDFGHJKLMNP";
    private const string Top = "1123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private static readonly DatasetDelivery Its = new(Mark, 41, Top);

    [Theory]
    [InlineData("entrega", "retirar")]
    [InlineData("entrega-feita", "pedir")]
    [InlineData("entrega-de-outra", null)]
    [InlineData("entrega-vencida", "pedir")]
    [InlineData("entrega-mudou", "pedir")]
    [InlineData("entrega-impedida", null)]
    [InlineData("entrega-atualizada", "produzir")]
    [InlineData("entrega-parou", "produzir")]
    [InlineData("entrega-coincidiu", "tentar")]
    [InlineData("entrega-sem-registro", "tentar")]
    [InlineData("entrega-nao-aberta", null)]
    [InlineData("entrega-adulterada", null)]
    public async Task EachStateOffersItsOwnWayOutAndTheRequest(string slug, string? offered)
    {
        var page = await PageAsync(Deliveries[slug]);

        Assert.Equal(offered is null ? ["pedido"] : [offered, "pedido"], page.QuerySelectorAll(".actions button, .actions a").Select(button => button.Id));
        Assert.Equal("Entrega da exportação 12", page.QuerySelector("h1")!.TextContent);
        ScreenPattern.HasNoLead(await ScreenPattern.RenderAsync(typeof(ReleaseDeliveryScreen), Deliveries[slug]));
    }

    [Theory]
    [InlineData("entrega-vencida", "a aprovação venceu em 27/12/2026. Nada foi entregue. Faça outro pedido.")]
    [InlineData("entrega-atualizada", "o sistema ou a configuração mudou depois da produção")]
    [InlineData("entrega-coincidiu", "Os dois mudam a cada tentativa: retire de novo.")]
    [InlineData("entrega-feita", "Se a conexão caiu ou ele não chegou inteiro, faça outro pedido.")]
    [InlineData("entrega-adulterada", "Nada sai deste domínio até a Curadoria decidir.")]
    public async Task WhatKeepsTheFileIsSaidWithWhatToDo(string slug, string said) =>
        Assert.Contains(said, Assert.Single((await PageAsync(Deliveries[slug])).QuerySelectorAll(".notice:not([hidden])")).TextContent, StringComparison.Ordinal);

    [Fact]
    public async Task WhoReceivesItIsOnlyInTheConfirmation()
    {
        var confirming = await PageAsync(Deliveries["entrega"]);

        Assert.Contains(Recipient, confirming.Body!.TextContent, StringComparison.Ordinal);
        foreach (var slug in Deliveries.Keys.Where(slug => slug != "entrega"))
        {
            Assert.DoesNotContain(Recipient, (await PageAsync(Deliveries[slug])).Body!.TextContent, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ConfirmationWaitsInWordsAndDeliveryShowsItsMark()
    {
        var form = (await PageAsync(Deliveries["entrega"])).QuerySelector<IHtmlFormElement>("form")!;
        var delivered = await PageAsync(Deliveries["entrega-feita"]);

        Assert.Equal(ScreenPaths.ReleaseOf(ScreenPaths.ReleaseRetrieve, 12), form.GetAttribute("action"));
        Assert.NotNull(form.QuerySelector($"#{form.GetAttribute("data-wait")}"));
        Assert.Equal([Delivered.Mark, Delivered.Content, Delivered.Archive], delivered.QuerySelectorAll("dd code").Select(said => said.TextContent));
    }

    [Theory]
    [InlineData(true, false, "Retirar o arquivo")]
    [InlineData(false, false, "Ver a entrega")]
    [InlineData(true, true, "Ver a entrega")]
    public async Task ProductionThatEndedLeadsToTheDelivery(bool isOwn, bool isDelivered, string said)
    {
        var given = Producing(MadeRun, isOwn: isOwn);
        given[nameof(ReleaseProductionScreen.IsDelivered)] = isDelivered;

        var page = await ScreenPattern.DocumentAsync(typeof(ReleaseProductionScreen), given);

        var button = page.GetElementById("entrega")!;
        Assert.Equal((said, ScreenPaths.ReleaseOf(ScreenPaths.ReleaseDelivery, 12)), (button.TextContent.Trim(), button.GetAttribute("href")));
        Assert.Null(page.GetElementById("produzir"));
    }

    [Fact]
    public async Task TamperingToDecideOnIsToldInTheRequestAndInItsConfirmation()
    {
        var deciding = Deciding(new ReleaseDecision(Asked, View(Standing)));
        var confirming = new Dictionary<string, object?> { [nameof(ReleaseConfirmScreen.Request)] = Asked, [nameof(ReleaseConfirmScreen.Parties)] = Opened };

        foreach (var (screen, given) in new[] { (typeof(ReleaseDecisionScreen), deciding), (typeof(ReleaseConfirmScreen), confirming) })
        {
            var before = await ScreenPattern.DocumentAsync(screen, given);
            var after = await ScreenPattern.DocumentAsync(screen, new Dictionary<string, object?>(given) { ["IsTampered"] = true });

            Assert.Null(before.QuerySelector($"[role=alert] a[href='{ScreenPaths.TamperingDecision}']"));
            Assert.NotNull(after.QuerySelector($"[role=alert] a[href='{ScreenPaths.TamperingDecision}']"));
        }
    }

    /// <summary>What only this delivery has is drawn again; anything else the audit finds, there or elsewhere, ends the retrieval.</summary>
    [Theory]
    [InlineData("zqx-nenhum", null)]
    [InlineData(Mark, ReleaseHandoverOutcome.Coincided)]
    [InlineData("zqx-nome-inventado", ReleaseHandoverOutcome.Stopped)]
    public void NameThatIsTheMarkIsDrawnAgainAndAnyOtherStops(string name, ReleaseHandoverOutcome? expected) => Assert.Equal(expected, StopOf(Its, name));

    /// <summary>A digest with a letter is taken for no name; one of digits alone may be, and the next event of the chain gives another.</summary>
    [Theory]
    [InlineData("0123456789012345678901234567890123456789012345678901234567890123", ReleaseHandoverOutcome.Coincided)]
    [InlineData(Top, null)]
    public void TopOfTheChainThatIsANameIsToldApartFromTheRestOfTheFiles(string digest, ReleaseHandoverOutcome? expected) =>
        Assert.Equal(expected, StopOf(Its with { ChainDigest = digest }, digest));

    [Fact]
    public void MarkAndAnotherTextFoundTogetherStop() => Assert.Equal(ReleaseHandoverOutcome.Stopped, StopOf(Its, Mark, "zqx-nome-inventado"));

    private static ReleaseHandoverOutcome? StopOf(DatasetDelivery its, params string[] names)
    {
        DatasetFile[] files =
        [
            new(DatasetWriter.ItemsName, Encoding.UTF8.GetBytes("{\"codigo\":\"ZQX1\",\"texto\":\"zqx-nome-inventado\"}\n")),
            new(DatasetManifest.Name, Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $$$"""{"marca":"{{{its.Mark}}}","topo_da_cadeia":{"sequencia":{{{its.ChainSequence}}},"resumo":"{{{its.ChainDigest}}}"}}""")))
        ];
        var known = new Dictionary<string, IReadOnlyCollection<string>> { ["ZQX1"] = names };
        return ReleaseHandover.StopOf(files, ReleaseAudit.Of(files, known, []), its);
    }

    private static Task<IHtmlDocument> PageAsync(IDictionary<string, object?> given) => ScreenPattern.DocumentAsync(typeof(ReleaseDeliveryScreen), given);
}
