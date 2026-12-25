using System.Net;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Ingestion.Contracts.Measuring;
using Core.Ingestion.Measuring;
using Core.Persistence.Ingestion;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using CampaignScreen = Core.Ingestion.Contracts.Measuring.CampaignScreen;

namespace Core.Host.Tests;

/// <summary>
/// The screen of the progress rendered as the server renders it, before any route: each count in its row under the header of its column, a count hidden in words, the same for every one, the
/// batches only for the domain whole, the notice that there is no campaign or the campaign with its share and its total, and the date of the numbers.
/// </summary>
public sealed class ProgressScreenTests
{
    [Fact]
    public async Task EachCountIsARowAndAHiddenOneIsSaidHidden()
    {
        var page = await RenderAsync(new SlicedCounts([1234, null, 0], null), new SlicedCounts([0, 3, 0], 3), batch: null);

        Assert.Contains("<h1>Andamento de zqx-dominio-a</h1>", page, StringComparison.Ordinal);
        Assert.Contains("<th data-header=\"Condição\" scope=\"row\" role=\"rowheader\" class=\"data-table__plain\">Com texto</th>", page, StringComparison.Ordinal);
        Assert.Contains("<td data-header=\"Itens\" role=\"cell\">1.234</td>", page, StringComparison.Ordinal);
        Assert.Contains($"•••</span>{ProgressScreen.Hidden}</span>", page, StringComparison.Ordinal);
        Assert.Contains("<td data-header=\"Lotes\" role=\"cell\">3</td>", page, StringComparison.Ordinal);
        Assert.Contains("Aviso:</span> Nenhuma campanha neste domínio.", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OneBatchShowsItsItemsAndNoBatches()
    {
        var page = await RenderAsync(new SlicedCounts([7, 0, 0], 7), null, batch: 4);

        Assert.Contains("<h1>Andamento de zqx-dominio-a, lote 4</h1>", page, StringComparison.Ordinal);
        Assert.Contains("Itens por condição no lote 4, só números", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Lotes por estado", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProgressTellsTheShareWithItsTotal()
    {
        var campaign = new ProgressScreen.CampaignView(1, true, SmallSliceRule.WithTotalKnown([512, 20, 708], 5), SmallSliceRule.WithTotalKnown([214, 1026], 5), 1240);

        var page = await RenderAsync(new SlicedCounts([1240, 0, 0], 1240), null, batch: null, campaign: campaign);

        Assert.Contains("<caption id=\"campanha-legenda\">Campanha 1</caption>", page, StringComparison.Ordinal);
        Assert.Matches("""<th data-header="O quê" scope="row" role="rowheader" class="data-table__plain">Decididos por todos</th>\s*<td data-header="Itens" role="cell">512</td>""", page);
        Assert.Matches("""<th data-header="O quê" scope="row" role="rowheader" class="data-table__plain">Esperando outra leitura</th>\s*<td data-header="Itens" role="cell">20</td>""", page);
        Assert.Contains("<td data-header=\"Itens\" role=\"cell\">214 de 1.240 (17%)</td>", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Nenhuma campanha", page, StringComparison.Ordinal);

        // With the share declared, the counts say how many items nobody read.
        Assert.DoesNotContain("declarad", page, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ShareHiddenKeepsItsTotalWithNoPercent()
    {
        var campaign = new ProgressScreen.CampaignView(2, false, SmallSliceRule.WithTotalKnown([0, 0, 40], 5), SmallSliceRule.WithTotalKnown([3, 37], 5), 40);

        var page = await RenderAsync(new SlicedCounts([40, 0, 0], 40), null, batch: null, campaign: campaign);

        Assert.Contains($"•••</span>{ProgressScreen.Hidden}</span> de 40</td>", page, StringComparison.Ordinal);
        Assert.Contains("campanha 2 encerrada", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HiddenCountsDoNotTellWhichOneIsSmall()
    {
        var page = await RenderAsync(SmallSliceRule.WithTotalKnown([29, 5, 1], 5), null, batch: 4);
        var swapped = await RenderAsync(SmallSliceRule.WithTotalKnown([29, 1, 5], 5), null, batch: 4);

        // Thirty-five in all, known from another screen, and twenty-nine shown: the two hidden add up to six, one and five in either order, and the page is the same in both.
        Assert.Matches("""Com texto</th>\s*<td data-header="Itens" role="cell">29</td>""", page);
        Assert.Matches($"""Esvaziado</th>\s*<td data-header="Itens" role="cell"><span class="mark mark--hidden"><span class="mark__shape" aria-hidden="true">•••</span>{ProgressScreen.Hidden}</span></td>""", page);
        Assert.Equal(page, swapped);
    }

    [Fact]
    public async Task ProgressSaysTheDateOfTheNumbers()
    {
        var campaign = new ProgressScreen.CampaignView(1, true, SmallSliceRule.WithTotalKnown([512, 20, 708], 5), SmallSliceRule.WithTotalKnown([214, 1026], 5), 1240);

        var page = await RenderAsync(new SlicedCounts([1240, 0, 0], 1240), null, batch: null, campaign: campaign, publishedAt: new DateTimeOffset(2026, 12, 16, 9, 30, 0, TimeSpan.Zero));

        Assert.Contains("<p class=\"status\">Números de 16/12/2026 · campanha 1 aberta</p>", page, StringComparison.Ordinal);
        Assert.Contains("<summary>Por que a data não é a de hoje</summary>", page, StringComparison.Ordinal);
    }

    // Each batch and the campaign publish on their own: the line says from when to when the counts by condition are, and the day of the campaign when it is another.
    [Theory]
    [InlineData(10, 16, 16, "Itens por condição: números de 10/12/2026 a 16/12/2026 · campanha 1 aberta: números de 16/12/2026")]
    [InlineData(16, 16, 10, "Itens por condição: números de 16/12/2026 · campanha 1 aberta: números de 10/12/2026")]
    [InlineData(16, 16, 16, "Números de 16/12/2026 · campanha 1 aberta")]
    public async Task EachNumberSaysOfWhenItIs(int since, int at, int ofTheCampaign, string said)
    {
        var campaign = CampaignOf(new ToldCampaign(512, 20, 214, 1240)) with { PublishedAt = Day(ofTheCampaign) };

        var page = await RenderAsync(new SlicedCounts([1240, 0, 0], 1240), null, batch: null, campaign: campaign, publishedAt: Day(at), publishedSince: Day(since));

        Assert.Contains($"<p class=\"status\">{said}</p>", page, StringComparison.Ordinal);
    }

    // Twenty read twice beside the items measured, with the limit of five: the same, or apart by the limit; or none measured.
    [Theory]
    [InlineData(20)]
    [InlineData(15)]
    [InlineData]
    public async Task ReadTwiceShowsBesideTheMeasuredApartByTheLimit(params int[] measured)
    {
        var page = await RenderAsync(new SlicedCounts([100, 0, 0], 100), null, batch: null, campaign: TwentyReadTwiceBeside(measured));

        Assert.Contains("<td data-header=\"Itens\" role=\"cell\">20 de 100 (20%)</td>", page, StringComparison.Ordinal);
    }

    // Apart by one, or by the limit less one, from any count measured: subtracting the agreement screen from this one would give back the few between, so the count hides along, with its
    // percent, and the total stays.
    [Theory]
    [InlineData(19)]
    [InlineData(16)]
    [InlineData(10, 16)]
    public async Task ReadTwiceCloserThanTheLimitToTheMeasuredHidesAlong(params int[] measured)
    {
        var page = await RenderAsync(new SlicedCounts([100, 0, 0], 100), null, batch: null, campaign: TwentyReadTwiceBeside(measured));

        Assert.Matches($"""Com mais de uma leitura</th>\s*<td data-header="Itens" role="cell"><span class="mark mark--hidden"><span class="mark__shape" aria-hidden="true">•••</span>{ProgressScreen.Hidden}</span> de 100</td>""", page);
    }

    [Fact]
    public async Task CampaignTotalBelowTheLimitHides()
    {
        var campaign = CampaignOf(new ToldCampaign(0, 0, 0, 3));

        var page = await RenderAsync(new SlicedCounts([3, 0, 0], 3), null, batch: null, campaign: campaign);

        // Three items, below the limit of five: the total the share is of hides like any count too small.
        Assert.Null(campaign.Items);
        Assert.Matches("""Com mais de uma leitura</th>\s*<td data-header="Itens" role="cell">0</td>""", page);
        Assert.DoesNotContain(" de 3", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CampaignIsCutWithItsTotalKnown()
    {
        var campaign = CampaignOf(new ToldCampaign(2, 30, 3, 100));

        var page = await RenderAsync(new SlicedCounts([100, 0, 0], 100), null, batch: null, campaign: campaign);

        // The total of the campaign shows, so the two decided hidden take the thirty waiting along, and the three read twice take the rest.
        Assert.Equal<long?>([null, null, 68L], campaign.Advance.Parts);
        Assert.Equal<long?>([null, null], campaign.Twice.Parts);
        Assert.Matches($"""Decididos por todos</th>\s*<td data-header="Itens" role="cell"><span class="mark mark--hidden"><span class="mark__shape" aria-hidden="true">•••</span>{ProgressScreen.Hidden}</span></td>""", page);
        Assert.Matches($"""Esperando outra leitura</th>\s*<td data-header="Itens" role="cell"><span class="mark mark--hidden"><span class="mark__shape" aria-hidden="true">•••</span>{ProgressScreen.Hidden}</span></td>""", page);
    }

    private static DateTimeOffset Day(int day) => new(2026, 12, day, 9, 30, 0, TimeSpan.Zero);

    // Measured when that many had been read twice, with nobody undecided told and no reading apart.
    private static ProgressScreen.CampaignView TwentyReadTwiceBeside(params int[] measured) =>
        CampaignOf(new ToldCampaign(50, 0, 20, 100), [.. measured.Select(items => new CampaignScreen(new ToldCampaign(30 + items, 0, items, 100), new MeasuredCounts(items, 0, null, null, null, EveryReplicated: false)))]);

    private static ProgressScreen.CampaignView CampaignOf(ToldCampaign counts, params CampaignScreen[] measured) =>
        ProgressDesk.CampaignOf(new ProgressCampaign(1, true, counts with { Told = ProgressCut.Of(counts, null, measured, new SmallGroups(everyoneTwice: false, 5)) }, Day(16)));

    private static async Task<string> RenderAsync(SlicedCounts items, SlicedCounts? batches, long? batch, ProgressScreen.CampaignView? campaign = null, DateTimeOffset? publishedAt = null, DateTimeOffset? publishedSince = null)
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var given = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ProgressScreen.Domain)] = "zqx-dominio-a",
            [nameof(ProgressScreen.Batch)] = batch,
            [nameof(ProgressScreen.Items)] = items,
            [nameof(ProgressScreen.Batches)] = batches,
            [nameof(ProgressScreen.Campaign)] = campaign,
            [nameof(ProgressScreen.PublishedAt)] = publishedAt,
            [nameof(ProgressScreen.PublishedSince)] = publishedSince,
        };
        var html = await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<ProgressScreen>(ParameterView.FromDictionary(given))).ToHtmlString());
        return WebUtility.HtmlDecode(html);
    }
}
