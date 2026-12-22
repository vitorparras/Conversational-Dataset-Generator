using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Host.Screens;
using Core.Host.Tests.Annotation;
using Core.Persistence.Domains;
using Core.Persistence.Ingestion;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Sessions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Host.Tests.Arbitrating;

/// <summary>The state of the divergence of an item in the list of the stock and on the page of the item, behind the real gate: the state alone, and nothing of the readings nor of whose they are.</summary>
[Trait("Category", "Database")]
public sealed class CollectionStateRouteTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task CollectionShowsTheStateAndNeverTheReadings()
    {
        await using var world = await DivergenceWorld.CreateAsync();
        var curator = await world.Marking.SecondPersonAsync(PersonFunctions.Curation);
        var (waiting, _) = await world.DivergeAsync();
        var (resolved, first) = await world.DivergeAsync();
        var (undecidable, second) = await world.DivergeAsync();
        var decided = new[]
        {
            await world.DecideAsync(first, DivergenceTexts.First, "outro"), await world.DecideAsync(second, DivergenceTexts.Neither, DivergenceTexts.NeitherValue),
        };
        Assert.All(decided, reply => Assert.Equal(HttpStatusCode.SeeOther, reply.Status));
        await using var host = await StartAsync(world.Marking);

        foreach (var (item, key, said) in new[] { (waiting, "em-divergencia", "Em divergência"), (resolved, "resolvido", "Resolvido"), (undecidable, "nao-decidivel", "Não decidível") })
        {
            var list = await MainOfAsync(host, $"{ScreenPaths.Collection}?{CollectionScreen.MarkingKey}={key}", curator);
            var page = await MainOfAsync(host, ScreenPaths.CollectionItemOf(item), curator);

            var row = Assert.Single(ScreenPattern.RowsOf(list));
            Assert.Equal(($"Item {item}", said), (row[0], row[^1]));
            Assert.Equal(key, list.QuerySelector("#filtro-anotacao option[selected]")?.GetAttribute("value"));
            var fact = page.QuerySelectorAll("section[aria-labelledby='item-fatos-titulo'] dt").Single(term => term.TextContent == "Anotação").NextElementSibling;
            Assert.EndsWith(said, fact?.TextContent.Trim(), StringComparison.Ordinal);
            Assert.All([list, page], AssertTellsNoReading);
        }
    }

    // The codes and the names of the categories, the spans, the names and the labels of who annotated and arbitrated, and the motive.
    private static void AssertTellsNoReading(IElement main) => Assert.All(
        [DivergenceWorld.CategoryA, DivergenceWorld.CategoryB, "Categoria ZQX", "zqx-um", "zqx-dois", "zqx-active-", "ZQX-", "Leitura 1", DivergenceTexts.NeitherFits],
        told => Assert.DoesNotContain(told, main.OuterHtml, StringComparison.Ordinal));

    private static async Task<IElement> MainOfAsync(SessionedHost host, string address, long person)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(address, UriKind.Relative));
        request.Headers.Accept.ParseAdd(SampleReviewWorld.Browser);
        using var response = await host.SendAsync(request, host.Sessions.Open(person), encrypted: true, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await new HtmlParser().ParseDocumentAsync(await response.Content.ReadAsStringAsync(Token), Token);
        return page.QuerySelector("main")!;
    }

    private static Task<SessionedHost> StartAsync(MarkingWorld marking)
    {
        var source = marking.Submissions.DataSource;
        return SessionedHost.StartAsync(
            services => services
                .AddSingleton(new ServiceCollection().AddSingleton(source).BuildServiceProvider())
                .AddSingleton(provider => new OperatorAdministration(
                    new PersonRegistry(source), new PersonCredentials(source, new PasswordDerivation(1)), provider.GetRequiredService<SessionStore>(), new PersonNotices(source)))
                .AddSingleton<DomainGrants>(new RegisteredDomainGrants(source))
                .AddSingleton(new ItemListing(source)).AddSingleton(new PersonRegistry(source)).AddSingleton(new DomainListing(source))
                .AddSingleton(ItemDesk.Of),
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                CollectionScreensEndpoint.Map(routes);
            },
            Token);
    }
}
