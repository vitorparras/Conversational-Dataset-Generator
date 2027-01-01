using System.Net;
using System.Text.RegularExpressions;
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
/// batches of the domain and never its items by condition, the notice that there is no campaign or the campaign with its share and its total, and the date of the numbers.
/// </summary>
public sealed partial class ProgressScreenTests
{
    private static readonly SlicedCounts Batches = new([0, 3, 0], 3);

    [Fact]
    public async Task EachCountOfTheBatchesIsARowAndNoCampaignIsSaid()
    {
        var page = await RenderAsync(new SlicedCounts([7, 1234, 2], 1243));

        Assert.Contains("<h1>Andamento de zqx-dominio-a</h1>", page, StringComparison.Ordinal);
        Assert.All([("Aberto", "7"), ("Aceito", "1.234"), ("Rejeitado", "2"), ("Total", "1.243")], row => Assert.Matches(
            $"""<th data-header="Estado" scope="row" role="rowheader" class="data-table__plain">{row.Item1}</th>\s*<td data-header="Lotes" role="cell">{Regex.Escape(row.Item2)}</td>""", page));
        Assert.Contains("Aviso:</span> Nenhuma campanha neste domínio.", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Por que a data não é a de hoje", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProgressTellsTheShareWithItsTotal()
    {
        var campaign = new ProgressScreen.CampaignView(1, true, new SlicedCounts([512, 20, 708], 1240), new SlicedCounts([214, 1026], 1240), 1240);

        var page = await RenderAsync(Batches, campaign);

        Assert.Contains("<caption id=\"campanha-legenda\">Campanha 1</caption>", page, StringComparison.Ordinal);
        Assert.Matches("""<th data-header="O quê" scope="row" role="rowheader" class="data-table__plain">Decididos por todos</th>\s*<td data-header="Itens" role="cell">512</td>""", page);
        Assert.Matches("""<th data-header="O quê" scope="row" role="rowheader" class="data-table__plain">Esperando outra leitura</th>\s*<td data-header="Itens" role="cell">20</td>""", page);
        Assert.Contains("<td data-header=\"Itens\" role=\"cell\">214 de 1.240 (17%)</td>", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Nenhuma campanha", page, StringComparison.Ordinal);

        // With the share declared, the counts say how many items nobody read.
        Assert.DoesNotContain("declarad", page, StringComparison.OrdinalIgnoreCase);
    }

    // Decision 0123: how many they are, beside the decided, would give the others by subtraction.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DecidedByAllSaysThatTheUndecidableAreAmongThem(bool withCampaign)
    {
        var page = await RenderAsync(Batches, withCampaign ? CampaignOf(new ToldCampaign(50, 20, 20, 100)) : null);

        Assert.Equal(withCampaign, page.Contains("<p>“Decididos por todos” inclui os itens não decidíveis.</p>", StringComparison.Ordinal));
    }

    // Decision 0106: the items by condition, subtracted from the ones the agreement measured, gave a few back.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ItemsByConditionAreNotTold(bool withCampaign)
    {
        var page = await RenderAsync(new SlicedCounts([1, 2, 0], 3), withCampaign ? CampaignOf(new ToldCampaign(50, 20, 20, 100)) : null);

        Assert.Equal(withCampaign ? ["campanha-legenda", "lotes-por-estado-legenda"] : ["lotes-por-estado-legenda"], CaptionId().Matches(page).Select(table => table.Groups["id"].Value));
        Assert.All(["Itens por condição", "Com texto", "Esvaziado", "Com pedido de reversão"], said => Assert.DoesNotContain(said, page, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ShareHiddenKeepsItsTotalWithNoPercent()
    {
        var campaign = new ProgressScreen.CampaignView(2, false, new SlicedCounts([0, 0, 40], 40), new SlicedCounts([null, null], 40), 40);

        var page = await RenderAsync(Batches, campaign);

        Assert.Contains($"•••</span>{ProgressScreen.Hidden}</span> de 40</td>", page, StringComparison.Ordinal);
        Assert.Contains("campanha 2 encerrada", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProgressSaysTheDateOfTheNumbers()
    {
        var campaign = new ProgressScreen.CampaignView(1, true, new SlicedCounts([512, 20, 708], 1240), new SlicedCounts([214, 1026], 1240), 1240) { PublishedAt = Day(16) };

        var page = await RenderAsync(Batches, campaign);

        Assert.Contains("<p class=\"status\">Números de 16/12/2026 · campanha 1 aberta</p>", page, StringComparison.Ordinal);
        Assert.Contains("<summary>Por que a data não é a de hoje</summary>", page, StringComparison.Ordinal);
    }

    // Twenty read twice beside the items measured, with the limit of five: the same, or apart by the limit; or none measured.
    [Theory]
    [InlineData(20)]
    [InlineData(15)]
    [InlineData]
    public async Task ReadTwiceShowsBesideTheMeasuredApartByTheLimit(params int[] measured)
    {
        var page = await RenderAsync(Batches, TwentyReadTwiceBeside(measured));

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
        var page = await RenderAsync(Batches, TwentyReadTwiceBeside(measured));

        Assert.Matches($"""Com mais de uma leitura</th>\s*<td data-header="Itens" role="cell"><span class="mark mark--hidden"><span class="mark__shape" aria-hidden="true">•••</span>{ProgressScreen.Hidden}</span> de 100</td>""", page);
    }

    // The notice and the rule that hides the counts start from the same reading: the page says that the total was larger exactly when the rule takes 62 decided after 60 measured as no longer 2 read since.
    [Theory]
    [InlineData(0, false, true, false)]
    [InlineData(100, false, true, false)]
    [InlineData(110, false, false, false)]
    [InlineData(110, false, true, true)]
    [InlineData(110, true, true, true)]
    [InlineData(110, true, false, true)]
    public async Task FallOfTheTotalIsSaidExactlyWhenTheRuleWeighsIt(int highest, bool fallen, bool tellsTheTotal, bool said)
    {
        var told = CampaignNumbers.Decided | CampaignNumbers.Twice | (tellsTheTotal ? CampaignNumbers.Items : CampaignNumbers.None);
        var counts = new ToldCampaign(62, 0, 62, 100, told) { Highest = highest, Fallen = fallen };
        var agreement = new CampaignScreen(new ToldCampaign(60, 0, 60, 100), new MeasuredCounts(60, 0, 0, 0, 0, EveryReplicated: false));

        var page = await RenderAsync(Batches, ProgressDesk.CampaignOf(new ProgressCampaign(1, true, counts, Day(16))));
        var weighed = !new SmallGroups(everyoneTwice: true, 5).GivenBackBy([agreement], new CampaignScreen(counts));

        Assert.Equal((said, said), (page.Contains("Aviso:</span> O total desta campanha já foi maior: itens foram esvaziados.", StringComparison.Ordinal), weighed));
    }

    [Fact]
    public async Task CampaignTotalBelowTheLimitHides()
    {
        var campaign = CampaignOf(new ToldCampaign(0, 0, 0, 3));

        var page = await RenderAsync(Batches, campaign);

        // Three items, below the limit of five: the total the share is of hides like any count too small.
        Assert.Null(campaign.Items);
        Assert.Matches("""Com mais de uma leitura</th>\s*<td data-header="Itens" role="cell">0</td>""", page);
        Assert.DoesNotContain(" de 3", page, StringComparison.Ordinal);
    }

    // Of 100, the agreement's 60 measured and 37 of one reading leave 3 nobody read: only the total and those 3 hide.
    [Fact]
    public async Task TotalTheAgreementWouldTakeAFewFromHidesAndTheOthersShow()
    {
        var counts = new ToldCampaign(97, 0, 60, 100);
        var campaign = CampaignOf(counts, new CampaignScreen(counts, new MeasuredCounts(60, 20, 37, 0, 0, EveryReplicated: false)));

        var page = await RenderAsync(Batches, campaign);

        Assert.Equal<long?>([97, 0, null], campaign.Advance.Parts);
        Assert.Null(campaign.Items);
        Assert.Matches("""Com mais de uma leitura</th>\s*<td data-header="Itens" role="cell">60</td>""", page);
        Assert.DoesNotContain("100", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CampaignIsCutWithItsTotalKnown()
    {
        var campaign = CampaignOf(new ToldCampaign(2, 30, 3, 100));

        var page = await RenderAsync(Batches, campaign);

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

    private static async Task<string> RenderAsync(SlicedCounts batches, ProgressScreen.CampaignView? campaign = null)
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var given = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ProgressScreen.Domain)] = "zqx-dominio-a",
            [nameof(ProgressScreen.Batches)] = batches,
            [nameof(ProgressScreen.Campaign)] = campaign,
        };
        var html = await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<ProgressScreen>(ParameterView.FromDictionary(given))).ToHtmlString());
        return WebUtility.HtmlDecode(html);
    }

    [GeneratedRegex("<caption[^>]* id=\"(?<id>[^\"]+)\"", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CaptionId();
}
