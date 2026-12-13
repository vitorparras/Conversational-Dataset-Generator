using System.Net;
using Core.Host.Screens;
using Core.Ingestion.Measuring;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Core.Host.Tests;

/// <summary>
/// The screen of the progress rendered as the server renders it, before any route: each count in its row under the header of its column, a count hidden as too small in words, the
/// batches only for the domain whole, and the notice that there is no campaign.
/// </summary>
public sealed class ProgressScreenTests
{
    [Fact]
    public async Task EachCountIsARowAndAHiddenOneIsSaidTooSmall()
    {
        var page = await RenderAsync(new SlicedCounts([1234, null, 0], null), new SlicedCounts([0, 3, 0], 3), batch: null);

        Assert.Contains("<h1>Andamento de zqx-dominio-a</h1>", page, StringComparison.Ordinal);
        Assert.Contains("<th data-header=\"Condição\" scope=\"row\" role=\"rowheader\">Com texto</th>", page, StringComparison.Ordinal);
        Assert.Contains("<td data-header=\"Itens\" role=\"cell\">1.234</td>", page, StringComparison.Ordinal);
        Assert.Contains($"•••</span>{ProgressScreen.TooSmall}</span>", page, StringComparison.Ordinal);
        Assert.Contains("<td data-header=\"Lotes\" role=\"cell\">3</td>", page, StringComparison.Ordinal);
        Assert.Contains("Aviso:</span> nenhuma campanha neste domínio.", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OneBatchShowsItsItemsAndNoBatches()
    {
        var page = await RenderAsync(new SlicedCounts([7, 0, 0], 7), null, batch: 4);

        Assert.Contains("<h1>Andamento de zqx-dominio-a, lote 4</h1>", page, StringComparison.Ordinal);
        Assert.Contains("Itens por condição no lote 4, só números", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Lotes por estado", page, StringComparison.Ordinal);
    }

    private static async Task<string> RenderAsync(SlicedCounts items, SlicedCounts? batches, long? batch)
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var given = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ProgressScreen.Domain)] = "zqx-dominio-a",
            [nameof(ProgressScreen.Batch)] = batch,
            [nameof(ProgressScreen.Items)] = items,
            [nameof(ProgressScreen.Batches)] = batches,
        };
        var html = await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<ProgressScreen>(ParameterView.FromDictionary(given))).ToHtmlString());
        return WebUtility.HtmlDecode(html);
    }
}
