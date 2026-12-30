using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Persistence.Content.Exporting;
using Microsoft.AspNetCore.Http;
using static Core.Host.Tests.Releasing.ReleaseCase;

namespace Core.Host.Tests.Releasing;

/// <summary>What the filter of the list of the exports reads of the address, and what the list draws of it and of each request it keeps.</summary>
public sealed class ReleaseFilterTests
{
    private const string Table = "[aria-labelledby='pedidos-legenda']";

    public static TheoryData<string> EveryStanding() => [.. Enum.GetNames<ExportRequestStanding>()];

    [Fact]
    public void EachDayBoundsOnlyItsSide()
    {
        var from = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

        Assert.Equal(new ExportFilter { Start = from }, Read("?de=2026-12-01").Kept);
        Assert.Equal(new ExportFilter { End = from.AddDays(1) }, Read("?ate=2026-12-01").Kept);
        Assert.Equal(new ExportFilter { Start = from, End = from.AddDays(20) }, Read("?de=2026-12-01&ate=2026-12-20").Kept);
    }

    [Theory]
    [MemberData(nameof(EveryStanding))]
    public void EachStandingIsKeptByItsName(string name) =>
        Assert.Equal(new ExportFilter { Standing = Enum.Parse<ExportRequestStanding>(name) }, Read($"?situacao={name}").Kept);

    [Fact]
    public void DeliveredIsKeptApartFromTheStandings() => Assert.Equal(new ExportFilter { IsDelivered = true }, Read("?situacao=Delivered").Kept);

    [Theory]
    [InlineData("")]
    [InlineData("?situacao=zqx")]
    [InlineData("?situacao=1")]
    [InlineData("?situacao=waiting")]
    [InlineData("?de=&ate=&situacao=&marca=%20")]
    public void WhatIsNotAFilterKeepsEveryRequest(string address)
    {
        var filter = Read(address);

        Assert.Equal((new ExportFilter(), false, EventsScreen.Problem.None), (filter.Kept, filter.IsInUse, filter.Problem));
    }

    [Theory]
    [InlineData(Mark)]
    [InlineData("bcdfghjklmnp")]
    [InlineData("%20BCDF-GHJK%20LMNP.%20")]
    public void MarkIsReadAsItIsCopied(string typed) => Assert.Equal(new ExportFilter { Mark = Mark }, Read($"?marca={typed}").Kept);

    [Theory]
    [InlineData("?de=zqx", "pedidos-de")]
    [InlineData("?ate=zqx", "pedidos-ate")]
    [InlineData("?de=2026-12-02&ate=2026-12-01", "pedidos-ate")]
    public async Task PeriodThatCannotBeReadIsToldInItsFieldWithNoList(string address, string field)
    {
        var page = await ListAsync(new ExportPage([], 0), address);

        Assert.Equal([field], page.QuerySelectorAll("[aria-invalid=true]").Select(invalid => invalid.Id));
        Assert.Null(page.QuerySelector(Table));
        Assert.DoesNotContain("Nenhum", page.Body!.TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("?de=2026-12-01")]
    [InlineData("?ate=2026-12-01")]
    [InlineData("?situacao=Refused")]
    [InlineData("?marca=ZXWVTSRQPNML")]
    [InlineData("?de=zqx")]
    public void EachPartAlonePutsTheFilterInUse(string address) => Assert.True(Read(address).IsInUse);

    [Fact]
    public async Task ListSaysItsDaysAreInUniversalTime()
    {
        var page = await ListAsync(new ExportPage([Delivered], 1));

        Assert.Contains("UTC", page.QuerySelector("#pedidos-legenda")!.TextContent, StringComparison.Ordinal);
        Assert.Contains("UTC", page.QuerySelector("#pedidos-de-dica")!.TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("?marca=ZXWVTSRQPNML", "Nenhuma exportação com esta marca.")]
    [InlineData("?situacao=Refused", "Nenhum pedido com este filtro.")]
    [InlineData("", "Nenhum pedido de exportação.")]
    public async Task EmptyListSaysWhetherItIsOfTheFilter(string address, string told)
    {
        var page = await ListAsync(new ExportPage([], 0), address);

        Assert.Contains(told, page.Body!.TextContent, StringComparison.Ordinal);
        Assert.Equal(address.Length > 0, page.QuerySelector("#filtro")!.HasAttribute("open"));
    }

    [Fact]
    public async Task FieldsAndPagesKeepTheFilter()
    {
        var page = await ListAsync(new ExportPage([Delivered], 21), "?de=2026-12-01&ate=2026-12-31&situacao=Delivered&marca=bcdf%20ghjk");

        string[] fields = ["pedidos-de", "pedidos-ate", "pedidos-marca"];
        Assert.Equal(["2026-12-01", "2026-12-31", "bcdf ghjk"], fields.Select(id => page.QuerySelector<IHtmlInputElement>($"#{id}")!.Value));
        Assert.Equal("Delivered", page.QuerySelector<IHtmlSelectElement>("#pedidos-situacao")!.Value);
        var next = Assert.Single(page.QuerySelectorAll("a"), link => link.GetAttribute("href")!.Contains("pagina=2", StringComparison.Ordinal)).GetAttribute("href")!;
        Assert.Equal(Read("?de=2026-12-01&ate=2026-12-31&situacao=Delivered&marca=bcdf%20ghjk"), Read(next[next.IndexOf('?', StringComparison.Ordinal)..]));
    }

    [Fact]
    public async Task EveryStandingCanBeChosen()
    {
        var page = await ListAsync(new ExportPage([], 0));

        Assert.Equal(
            ["", .. Enum.GetNames<ExportRequestStanding>().Append("Delivered").Order(StringComparer.Ordinal)],
            page.QuerySelector<IHtmlSelectElement>("#pedidos-situacao")!.Options.Select(option => option.Value).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task EachRequestTellsItsManifestAndItsDelivery()
    {
        AskedExport[] requests = [Approved, Approved with { Run = OpenRun }, Approved with { Run = StoppedAt(ExportRunCheck.Seal) }, Approved with { Run = Delivered.Run }, Delivered];
        var page = await ListAsync(new ExportPage([.. requests.Select((request, place) => request with { Id = place + 1 })], requests.Length));

        var rows = ScreenPattern.RowsOf(page.QuerySelector(Table)!);

        Assert.Equal(["Ainda não produzido", "Em produção", "Produção parada", "Conteúdo abcdef012345", "Conteúdo abcdef012345"], rows.Select(row => row[5]));
        Assert.All(rows[..4], row => Assert.StartsWith("Aprovado", row[1], StringComparison.Ordinal));
        Assert.Equal("Entregue em 21/12/2026", rows[4][1]);
    }

    private static ReleaseFilter Read(string address) => ReleaseFilter.Of(new QueryCollection(Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(address)));

    private static Task<IHtmlDocument> ListAsync(ExportPage found, string address = "") =>
        ScreenPattern.DocumentAsync(typeof(ReleaseListScreen), new Dictionary<string, object?>(Listing(found)) { [nameof(ReleaseListScreen.Filter)] = Read(address) });
}
