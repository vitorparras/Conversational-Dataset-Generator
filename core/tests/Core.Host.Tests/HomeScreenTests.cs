using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Screens;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Domains;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Core.Host.Tests;

/// <summary>
/// The start of the domain of work, as the server renders it inside its frame: with two domains, the domain of work and its function said first and the own grants in force in a table;
/// with one, the end and the purpose of the grant; with none, a page that says nobody granted a domain and to whom to ask; never a grant revoked or expired.
/// </summary>
public sealed class HomeScreenTests
{
    private const string Annotated = "zqx-dominio-a";
    private const string Curated = "zqx-dominio-b";
    private const string Gone = "zqx-dominio-c";
    private const string Curation = "Curadoria do acervo";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(1);
    private static readonly DateTimeOffset Ends = new(2027, 2, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly ScreenNav.Entry[] CurationMenu = [new("Curadoria", "/zqx-curadoria")];

    private static readonly PersonGrant[] TwoInForceAndTwoGone =
    [
        new(Annotated, "Anotação", Ends, null, "zqx-finalidade-a", "ZQX-TERMO-A", Expired: false),
        new(Curated, Curation, Ends.AddMonths(1), null, "zqx-finalidade-b", "ZQX-TERMO-B", Expired: false),
        new(Gone, "Avaliação", Ends, Ends.AddDays(-40), "zqx-finalidade-c", "ZQX-TERMO-C", Expired: false),
        new(Gone, "Avaliação", Ends.AddDays(-50), null, "zqx-finalidade-d", "ZQX-TERMO-D", Expired: true),
    ];

    [Fact]
    public async Task TwoDomainsSayTheDomainOfWorkAndListTheGrantsInForce()
    {
        var page = await RenderAsync(TwoInForceAndTwoGone, Curated, CurationMenu);

        Assert.Contains($"Você trabalha em <strong>{Curated}</strong> como {Curation}.", page, StringComparison.Ordinal);
        Assert.Contains("<caption id=\"inicio-dominios-legenda\">Seus domínios</caption>", page, StringComparison.Ordinal);
        Assert.Equal([Annotated, Curated], Regex.Matches(page, "<th data-header=\"Domínio\"[^>]*>([^<]*)</th>", RegexOptions.None, Patience).Select(row => row.Groups[1].Value));
        Assert.Matches(new Regex($">{Curated}</th>\\s*<td[^>]*>{Curation}</td>\\s*<td[^>]*>28/02/2027</td>", RegexOptions.None, Patience), page);
        Assert.Contains("<summary>Como funciona</summary>", page, StringComparison.Ordinal);
        Assert.DoesNotContain(Gone, page, StringComparison.Ordinal);
        Assert.DoesNotContain("inicio-itens", page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-finalidade", page, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 0, "Nenhum item para você agora.")]
    [InlineData(1, 0, "Você tem 1 item a fazer.")]
    [InlineData(1, 1, "Você tem 1 item a fazer, 1 com rascunho.")]
    [InlineData(1200, 2, "Você tem 1.200 itens a fazer, 2 com rascunho.")]
    public async Task AnnotationIsToldHowManyItemsItHasToDo(long items, long drafted, string said)
    {
        var page = await RenderAsync(TwoInForceAndTwoGone, Annotated, [], new WorkTotals(items, drafted));

        Assert.Contains($"Você trabalha em <strong>{Annotated}</strong> como Anotação.", page, StringComparison.Ordinal);
        Assert.Contains($"<p id=\"inicio-itens\" class=\"status\">{said}</p>", page, StringComparison.Ordinal);
        Assert.Contains("Seus domínios", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Como funciona", page, StringComparison.Ordinal);
        Assert.DoesNotContain("empty-state", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OneDomainSaysTheEndAndThePurposeOfTheGrant()
    {
        var page = await RenderAsync(TwoInForceAndTwoGone[1..], Curated, CurationMenu);

        Assert.Contains($"Você trabalha em <strong>{Curated}</strong> como {Curation}.", page, StringComparison.Ordinal);
        Assert.Matches(new Regex("<dt>Até</dt>\\s*<dd>28/02/2027</dd>", RegexOptions.None, Patience), page);
        Assert.Matches(new Regex("<dt>Finalidade</dt>\\s*<dd>zqx-finalidade-b</dd>", RegexOptions.None, Patience), page);
        Assert.DoesNotContain("Seus domínios", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NoDomainOfWorkNamesNoneAndListsTheGrantsInForce()
    {
        var page = await RenderAsync(TwoInForceAndTwoGone, active: null, CurationMenu);

        Assert.DoesNotContain("Você trabalha em", page, StringComparison.Ordinal);
        Assert.Equal([Annotated, Curated], Regex.Matches(page, "<th data-header=\"Domínio\"[^>]*>([^<]*)</th>", RegexOptions.None, Patience).Select(row => row.Groups[1].Value));
        Assert.DoesNotContain("empty-state", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OneGrantNotTheDomainOfWorkNamesNoneAndShowsNoFactsOfIt()
    {
        var page = await RenderAsync(TwoInForceAndTwoGone[1..], Annotated, CurationMenu);

        Assert.DoesNotContain("Você trabalha em", page, StringComparison.Ordinal);
        Assert.DoesNotContain("<dt>Finalidade</dt>", page, StringComparison.Ordinal);
        Assert.Equal([Curated], Regex.Matches(page, "<th data-header=\"Domínio\"[^>]*>([^<]*)</th>", RegexOptions.None, Patience).Select(row => row.Groups[1].Value));
    }

    [Fact]
    public async Task NoDomainInForceSaysNobodyGrantedOneAndWhomToAsk()
    {
        var page = await RenderAsync(TwoInForceAndTwoGone[2..], active: null, []);

        Assert.Matches(new Regex("class=\"empty-state\"[^>]*>\\s*<p class=\"empty-state__title\">Nenhum domínio concedido a você</p>", RegexOptions.None, Patience), page);
        Assert.Contains("Peça acesso a quem cuida do acervo do domínio em que vai trabalhar.", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Você trabalha em", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FunctionThatHoldsNoDomainSeesItsScreensAndNoEmptyPage()
    {
        var page = await RenderAsync([], active: null, [new("Administração", "/zqx-administracao")]);

        Assert.Contains("<p>Escolha por onde começar.</p>", page, StringComparison.Ordinal);
        Assert.Contains("<a class=\"destinations__link\" href=\"/zqx-administracao\">Administração</a>", page, StringComparison.Ordinal);
        Assert.DoesNotContain("empty-state", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Você trabalha em", page, StringComparison.Ordinal);
    }

    private static async Task<string> RenderAsync(IReadOnlyList<PersonGrant> grants, string? active, IReadOnlyList<ScreenNav.Entry> menu, WorkTotals? work = null)
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var frame = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ScreenFrame.Title)] = "Início",
            [nameof(ScreenFrame.Screen)] = typeof(HomeScreen),
            [nameof(ScreenFrame.ScreenParameters)] = new Dictionary<string, object?>(StringComparer.Ordinal) { [nameof(HomeScreen.Grants)] = grants, [nameof(HomeScreen.Work)] = work },
            [nameof(ScreenFrame.WithSession)] = true,
            [nameof(ScreenFrame.Menu)] = menu,
            [nameof(ScreenFrame.Granted)] = grants.Where(grant => grant is { RevokedAt: null, Expired: false }).Select(grant => grant.Domain).ToList(),
            [nameof(ScreenFrame.Active)] = active,
        };
        var html = await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<ScreenFrame>(ParameterView.FromDictionary(frame))).ToHtmlString());
        return WebUtility.HtmlDecode(html);
    }
}
