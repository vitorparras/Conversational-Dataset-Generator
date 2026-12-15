using System.Net;
using Core.Annotation;
using Core.Host.Screens;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Core.Host.Tests.Annotation;

/// <summary>
/// The screen of the taxonomy rendered as the server renders it, before any route: it only reads, so nothing on it edits (CA-3 of #613), and a domain whose taxonomy the start did not
/// load says why instead of an empty list.
/// </summary>
public sealed class TaxonomyScreenTests
{
    private static readonly Taxonomy Synthetic = new(
        "ensaio-1",
        [new("zqx-cat-a", "Categoria ZQX A", "Definição sintética.", ["exemplo zqx um"], ["exemplo zqx dois"], "1")],
        [new("zqx-eixo", ["baixo", "alto"])],
        ["contexto-insuficiente"]);

    [Fact]
    public async Task TaxonomyScreenOffersNoEdit()
    {
        var page = await RenderAsync("zqx-dominio-a", Synthetic, new DateTimeOffset(2026, 12, 1, 22, 30, 0, TimeSpan.FromHours(-3)));

        Assert.Contains("<dt>Categoria ZQX A</dt>", page, StringComparison.Ordinal);
        Assert.Contains("vigente desde 02/12/2026 (UTC)", page, StringComparison.Ordinal);
        Assert.All(new[] { "<form", "<input", "<textarea", "<select", "<button", "<a ", "contenteditable" }, edit => Assert.DoesNotContain(edit, page, StringComparison.Ordinal));
    }

    [Fact]
    public async Task DomainWithoutTaxonomyLoadedSaysWhy()
    {
        var page = await RenderAsync("zqx-dominio-b", taxonomy: null, since: null);

        Assert.Contains("<h1>Taxonomia de zqx-dominio-b</h1>", page, StringComparison.Ordinal);
        Assert.Contains("Este domínio ainda não tem taxonomia carregada.", page, StringComparison.Ordinal);
        Assert.DoesNotContain("<dl", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DomainWithoutAxesSaysSo()
    {
        var page = await RenderAsync("zqx-dominio-a", Synthetic with { Axes = [] }, since: null);

        Assert.Contains("<p class=\"status\">Versão ensaio-1</p>", page, StringComparison.Ordinal);
        Assert.Contains("Este domínio não tem dimensões.", page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-eixo", page, StringComparison.Ordinal);
    }

    private static async Task<string> RenderAsync(string domain, Taxonomy? taxonomy, DateTimeOffset? since)
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var given = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(CodebookScreen.Domain)] = domain,
            [nameof(CodebookScreen.Codebook)] = taxonomy,
            [nameof(CodebookScreen.Since)] = since,
        };
        var html = await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<CodebookScreen>(ParameterView.FromDictionary(given))).ToHtmlString());
        return WebUtility.HtmlDecode(html);
    }
}
