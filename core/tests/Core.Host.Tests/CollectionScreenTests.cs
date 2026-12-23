using Core.Host.Screens;
using Core.Persistence.Ingestion;

namespace Core.Host.Tests;

/// <summary>
/// The screen of the stock rendered with no database (issue 1281): the total of items and batches the filter leaves, the pager that counts the pages and is reached by a link that skips
/// the rows, the filter by form, and the batch field that the browser does not fill by itself.
/// </summary>
public sealed class CollectionScreenTests
{
    private static readonly CollectionEntry Row = new(7, 2, new DateTimeOffset(2026, 12, 11, 9, 41, 0, TimeSpan.Zero), "conversation", CollectionCondition.Held);

    [Theory]
    [InlineData(583, 14, "583 itens em 14 lotes")]
    [InlineData(1, 1, "1 item em 1 lote")]
    [InlineData(1234, 2, "1.234 itens em 2 lotes")]
    public async Task TotalIsSaidInItemsAndBatches(long items, long batches, string said)
    {
        var page = await RenderAsync(items, batches, page: 1);

        Assert.Equal(said, page.QuerySelector("p.status")?.TextContent);
    }

    [Fact]
    public async Task PagerCountsThePagesAndASkipLinkBeforeTheRowsLeadsToIt()
    {
        var page = await RenderAsync(120, 3, page: 2);

        var skip = page.QuerySelector("a.skip-link[href='#paginas']");
        Assert.Equal("Ir para as páginas", skip?.TextContent);
        Assert.True(skip!.CompareDocumentPosition(page.QuerySelector("table")!).HasFlag(AngleSharp.Dom.DocumentPositions.Following));
        Assert.Equal("Página 2 de 3, 50 por página", page.QuerySelector("#paginas nav.pager [aria-current=page]")?.TextContent);
    }

    [Fact]
    public async Task OnePageHasNoPagerAndNoSkipLink()
    {
        var page = await RenderAsync(3, 1, page: 1);

        Assert.Null(page.QuerySelector("a.skip-link[href='#paginas']"));
        Assert.Null(page.QuerySelector("nav.pager"));
    }

    [Fact]
    public async Task FilterOffersTheFormsAndTheBatchIsNotFilledByTheBrowser()
    {
        var page = await RenderAsync(3, 1, page: 1);

        Assert.Equal("Filtrar", page.QuerySelector("#filtro summary")?.TextContent);
        Assert.Equal(
            ["Todas", "Conversa", "Comentário", "Documento", "Sequência anotada"],
            page.QuerySelectorAll("#filtro-forma option").Select(option => option.TextContent));
        Assert.Equal("off", page.QuerySelector("#filtro-lote")?.GetAttribute("autocomplete"));
    }

    [Theory]
    [InlineData(0L, 1)]
    [InlineData(50L, 1)]
    [InlineData(51L, 2)]
    [InlineData(500_000L, CollectionScreen.LastPage)]
    [InlineData(500_001L, CollectionScreen.LastPage)]
    public void PagesAreAtLeastOneAndAtMostTheLast(long items, int pages) => Assert.Equal(pages, CollectionScreen.PagesOf(items));

    [Theory]
    [InlineData("conversa", "conversation")]
    [InlineData("comentario", "comment")]
    [InlineData("documento", "document")]
    [InlineData("sequencia-anotada", "labeled_sequence")]
    [InlineData("zqx", null)]
    [InlineData(null, null)]
    public void FormOfTheAddressIsTheCodeOfTheForm(string? key, string? code) => Assert.Equal(code, CollectionScreen.FormOf(key));

    [Fact]
    public async Task FilterOffersEachStateOfTheAnnotationByItsAddress()
    {
        var page = await RenderAsync(3, 1, page: 1);

        Assert.Equal(
            [
                "=Todas", "sem-anotacao=Sem anotação", "aguarda-outra=Aguarda outra decisão", "fechado=Fechado", "em-divergencia=Em divergência", "resolvido=Resolvido",
                "nao-decidivel=Não decidível",
            ],
            page.QuerySelectorAll("#filtro-anotacao option").Select(option => $"{option.GetAttribute("value")}={option.TextContent}"));
    }

    [Theory]
    [InlineData("sem-anotacao", CollectionAnnotation.None)]
    [InlineData("aguarda-outra", CollectionAnnotation.Waiting)]
    [InlineData("fechado", CollectionAnnotation.Closed)]
    [InlineData("em-divergencia", CollectionAnnotation.InDivergence)]
    [InlineData("resolvido", CollectionAnnotation.Resolved)]
    [InlineData("nao-decidivel", CollectionAnnotation.Undecidable)]
    [InlineData("zqx", null)]
    [InlineData(null, null)]
    public void StateOfTheAddressIsTheStateOfTheAnnotation(string? key, CollectionAnnotation? state) => Assert.Equal(state, CollectionMarkingTexts.Of(key));

    [Theory]
    [InlineData(CollectionAnnotation.InDivergence, "Em divergência", "waiting")]
    [InlineData(CollectionAnnotation.Resolved, "Resolvido", "good")]
    [InlineData(CollectionAnnotation.Undecidable, "Não decidível", "bad")]
    public async Task RowSaysTheStateOfTheAnnotation(CollectionAnnotation state, string said, string tone)
    {
        var page = await RenderAsync(1, 1, page: 1, Row with { Annotation = state });

        var mark = page.QuerySelector("tbody td[data-header='Anotação'] > span");
        Assert.EndsWith(said, mark?.TextContent, StringComparison.Ordinal);
        Assert.Contains(tone, mark?.ClassName, StringComparison.Ordinal);
    }

    private static Task<AngleSharp.Html.Dom.IHtmlDocument> RenderAsync(long items, long batches, int page, CollectionEntry? row = null) =>
        ScreenPattern.DocumentAsync(typeof(CollectionScreen), new Dictionary<string, object?>
        {
            [nameof(CollectionScreen.Domain)] = "zqx-dominio",
            [nameof(CollectionScreen.Rows)] = new[] { row ?? Row },
            [nameof(CollectionScreen.Total)] = items,
            [nameof(CollectionScreen.Batches)] = batches,
            [nameof(CollectionScreen.Page)] = page,
        });
}
