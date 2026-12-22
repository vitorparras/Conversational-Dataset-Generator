using System.Net;
using AngleSharp.Html.Dom;
using Core.Annotation;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.Content.Criteria;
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
        [new("zqx-eixo", "Eixo ZQX", [new("baixo", "Valor ZQX baixo"), new("alto", "Valor ZQX alto")])],
        [new("contexto-insuficiente", "Motivo ZQX do contexto")]);

    [Fact]
    public async Task TaxonomyScreenOffersNoEdit()
    {
        var page = await RenderAsync("zqx-dominio-a", Synthetic, new DateTimeOffset(2026, 12, 1, 22, 30, 0, TimeSpan.FromHours(-3)));

        Assert.Contains("<dt>Categoria ZQX A</dt>", page, StringComparison.Ordinal);
        Assert.Matches("<p class=\"status\">Versão ensaio-1, vigente desde <time [^>]+>02/12/2026\u00A0às\u00A001:30\u00A0UTC</time></p>", page);
        Assert.All(page.Split("<a ")[1..], link => Assert.StartsWith("href=\"#", link, StringComparison.Ordinal));
        Assert.All(
            ["method=\"post\"", "data-draft", "<textarea", "<select", "contenteditable"], edit => Assert.DoesNotContain(edit, page, StringComparison.Ordinal));
        Assert.StartsWith(" class=\"filter\" method=\"get\" action=\"/taxonomia\"", Assert.Single(page.Split("<form")[1..]), StringComparison.Ordinal);
        Assert.Contains($" name=\"{CriteriaList.ReplacedKey}\"", Assert.Single(page.Split("<input")[1..]), StringComparison.Ordinal);
        Assert.Contains(">Mostrar</button>", Assert.Single(page.Split("<button")[1..]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task EachCategorySaysItsIdentifierAndTheKeyThatMarksIt()
    {
        var two = Synthetic with { Categories = [.. Synthetic.Categories, new("zqx-cat-b", "Categoria ZQX B", "Outra definição sintética.", [], [], "q")] };

        var page = await RenderAsync("zqx-dominio-a", two, since: null);

        Assert.Matches("<dt>Categoria ZQX A</dt>\\s*<dd>\\s*<p class=\"field__hint\"><code>zqx-cat-a</code> · tecla <kbd>1</kbd></p>", page);
        Assert.Matches("<dt>Categoria ZQX B</dt>\\s*<dd>\\s*<p class=\"field__hint\"><code>zqx-cat-b</code> · tecla <kbd>q</kbd></p>", page);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CategoryWithAnExampleWithheldSaysSoOnlyToTheCuration(bool recordsEntries)
    {
        var shown = Synthetic with { Categories = [Synthetic.Categories[0] with { Includes = [], Excludes = [] }, new("zqx-cat-b", "Categoria ZQX B", "Outra definição sintética.", ["exemplo zqx tres"], [], "q")] };

        var page = await RenderAsync("zqx-dominio-a", shown, since: null, recordsEntries: recordsEntries, withheld: ["zqx-cat-a"]);

        const string told = "Exemplo retirado: aparece no material.";
        var second = page.IndexOf("<dt>Categoria ZQX B</dt>", StringComparison.Ordinal);
        Assert.Equal((recordsEntries, false), (page[..second].Contains(told, StringComparison.Ordinal), page[second..].Contains(told, StringComparison.Ordinal)));
        Assert.Equal(1, page.Split("<dt>Inclui</dt>").Length - 1);
        Assert.Contains("exemplo zqx tres", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EachAxisAndEachOfItsValuesIsShownByItsLabel()
    {
        var page = await DocumentAsync(Synthetic, glossary: null);

        var axis = Assert.Single(page.QuerySelectorAll("section[aria-labelledby='dimensoes-titulo'] > dl > div"));
        Assert.Equal("Eixo ZQX", axis.QuerySelector("dt")!.TextContent);
        Assert.Equal(
            [("baixo", "Valor ZQX baixo"), ("alto", "Valor ZQX alto")],
            axis.QuerySelectorAll("dl > div").Select(value => (value.QuerySelector("dt")!.TextContent, value.QuerySelector("dd")!.TextContent.Trim())));
    }

    [Fact]
    public async Task NavigationLeadsToEachSectionOfTheScreen()
    {
        var page = await DocumentAsync(Synthetic, new GlossaryList.View([], WithReplaced: false, Term: null));

        var links = page.QuerySelectorAll("nav[aria-label='Seções da taxonomia'] a");
        Assert.Equal(["Categorias", "Dimensões", "Critérios", "Glossário"], links.Select(link => link.TextContent));
        Assert.All(links, link => Assert.Equal(link.TextContent, page.QuerySelector("h2" + link.GetAttribute("href"))?.TextContent));
    }

    [Fact]
    public async Task NavigationLeavesOutTheGlossaryTheScreenDoesNotShow()
    {
        var page = await DocumentAsync(Synthetic, glossary: null);

        Assert.Equal(["Categorias", "Dimensões", "Critérios"], page.QuerySelectorAll("nav[aria-label='Seções da taxonomia'] a").Select(link => link.TextContent));
    }

    [Fact]
    public async Task GlossaryOfTheTaxonomyOnlySearchesAndFilters()
    {
        var page = await RenderAsync("zqx-dominio-a", Synthetic, since: null, glossary: new GlossaryList.View([], WithReplaced: false, Term: null));

        var forms = page.Split("<form")[1..];
        Assert.Equal(3, forms.Length);
        Assert.StartsWith(" class=\"filter\" role=\"search\" method=\"post\" action=\"/taxonomia#glossario\"", Assert.Single(forms, form => form.Contains("method=\"post\"", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.Equal(["buscar", "mostrar", "mostrar"], page.Split("<button")[1..].Select(button => button switch
        {
            _ when button.Contains(">Buscar</button>", StringComparison.Ordinal) => "buscar",
            _ when button.Contains(">Mostrar</button>", StringComparison.Ordinal) => "mostrar",
            _ => "outro",
        }).Order(StringComparer.Ordinal));
        Assert.All(page.Split("<a ")[1..], link => Assert.StartsWith("href=\"#", link, StringComparison.Ordinal));
        Assert.All(["data-draft", "<textarea", "<select", "contenteditable"], edit => Assert.DoesNotContain(edit, page, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public async Task ReplacedDecisionIsListedOnlyWhenAskedAndIsMarked(bool withReplaced, int listed)
    {
        var (before, now) = (new DateTimeOffset(2026, 12, 1, 22, 30, 0, TimeSpan.FromHours(-3)), new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));
        IReadOnlyList<CriterionDecision> decisions =
        [
            new(7, now, "zqx-pergunta-7", "zqx-decisao-7", "zqx-razao-7") { Replaces = new(4, before) },
            new(4, before, "zqx-pergunta-4", "zqx-decisao-4", "zqx-razao-4") { ReplacedBy = new(7, now) },
        ];

        var page = await RenderAsync("zqx-dominio-a", taxonomy: null, since: null, new CriteriaList.View(decisions, withReplaced));

        Assert.Equal(listed, page.Split("<li id=\"decisao-").Length - 1);
        Assert.Contains("zqx-razao-7", page, StringComparison.Ordinal);
        Assert.Equal(withReplaced, page.Contains("zqx-razao-4", StringComparison.Ordinal));
        Assert.Equal(withReplaced, page.Contains("<a href=\"#decisao-7\">Decisão 0007</a>", StringComparison.Ordinal));
        Assert.Equal(withReplaced, page.Contains("<a href=\"#decisao-4\">Decisão 0004</a>", StringComparison.Ordinal));
        Assert.Matches("Substitui a (<a [^>]+>)?Decisão 0004(</a>)?, de <time [^>]+>02/12/2026", page);
    }

    [Fact]
    public async Task DecisionsThatCannotBeReadAreNotSaidToBeNone()
    {
        var page = await RenderAsync("zqx-dominio-a", Synthetic, since: null, new CriteriaList.View(null, WithReplaced: false));

        Assert.Contains(CriteriaList.Unread, page, StringComparison.Ordinal);
        Assert.DoesNotContain("Nenhuma decisão de critério registrada.", page, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnlyWhoRecordsEntriesIsLedToTheFormFromTheGlossary(bool records)
    {
        var page = await RenderAsync("zqx-dominio-a", Synthetic, since: null, glossary: new GlossaryList.View([], WithReplaced: false, Term: null), recordsEntries: records);

        Assert.Equal(records, page.Contains($"href=\"{ScreenPaths.Glossary}\">{GlossaryEntryScreen.Title}</a>", StringComparison.Ordinal));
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

    private static Task<IHtmlDocument> DocumentAsync(Taxonomy taxonomy, GlossaryList.View? glossary) => ScreenPattern.DocumentAsync(typeof(CodebookScreen), new Dictionary<string, object?>
    {
        [nameof(CodebookScreen.Domain)] = "zqx-dominio-a",
        [nameof(CodebookScreen.Codebook)] = taxonomy,
        [nameof(CodebookScreen.Criteria)] = new CriteriaList.View([], WithReplaced: false),
        [nameof(CodebookScreen.Glossary)] = glossary,
    });

    private static async Task<string> RenderAsync(string domain, Taxonomy? taxonomy, DateTimeOffset? since, CriteriaList.View? criteria = null, GlossaryList.View? glossary = null, bool recordsEntries = false, IReadOnlyList<string>? withheld = null)
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var given = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(CodebookScreen.Domain)] = domain,
            [nameof(CodebookScreen.Codebook)] = taxonomy,
            [nameof(CodebookScreen.Since)] = since,
            [nameof(CodebookScreen.Criteria)] = criteria ?? new CriteriaList.View([], WithReplaced: false),
            [nameof(CodebookScreen.Glossary)] = glossary,
            [nameof(CodebookScreen.RecordsEntries)] = recordsEntries,
            [nameof(CodebookScreen.Withheld)] = withheld ?? [],
        };
        var html = await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<CodebookScreen>(ParameterView.FromDictionary(given))).ToHtmlString());
        return WebUtility.HtmlDecode(html);
    }
}
