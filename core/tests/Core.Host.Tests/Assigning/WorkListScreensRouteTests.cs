using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Core.Agreement;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Host.Screens;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Drafting;
using Core.Persistence.Domains;
using Core.Persistence.Ingestion;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Sessions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Host.Tests.Assigning;

/// <summary>
/// The list of what the one who entered has to annotate, the start that counts it and the state of the annotation in the stock, behind the real gates over a database of its own: the list
/// holds only the items assigned to the person, says nothing of anybody else, marks the ones with a draft and is for the annotation alone.
/// </summary>
[Trait("Category", "Database")]
public sealed partial class WorkListScreensRouteTests
{
    private const string Missing = "/zqx-nao-existe-6190";
    private static readonly TimeSpan DraftLifetime = TimeSpan.FromDays(7);
    private static readonly AnnotationDraft Marked = new() { Categories = "zqx-cat-a", Principal = "zqx-cat-a" };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Four items: one of the person, one the person already decided, one of nobody and one of another person alone.
    [DatabaseFact]
    public async Task WorkListShowsOnlyMyAssignedItemsWithState()
    {
        await using var world = await WorldAsync(items: 4);
        await AssignAsync(world, 1, world.Annotator);
        await AssignAsync(world, 2, world.Annotator);
        await AssignAsync(world, 4, world.CuratorOfTheOtherDomain);
        _ = await SeededAnnotations.RecordAsync(world.Source, 1, world.Annotator, 2);
        await using var host = await StartAsync(world);

        var page = await PageAsync(host, ScreenPaths.WorkList, world.Annotator);
        var start = await PageAsync(host, ScreenPaths.Home, world.Annotator);

        Assert.Equal(["1"], Items(page));
        Assert.Contains($"href=\"{ScreenPaths.MarkingItemOf(1)}\"", page, StringComparison.Ordinal);
        Assert.Equal([WorkListScreen.ToDo], States(page));
        Assert.Contains(StatusOf(WorkListScreen.Counted(new WorkTotals(1, 0))), page, StringComparison.Ordinal);
        Assert.Contains(WorkListScreen.Counted(new WorkTotals(1, 0)), start, StringComparison.Ordinal);
        Assert.Contains($"<a class=\"destinations__link\" href=\"{ScreenPaths.WorkList}\">{WorkListScreen.Title}</a>", start, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ListFollowsTheDrawnOrderAndShowsNoDate()
    {
        await using var world = await WorldAsync(items: 3);
        foreach (var item in new[] { 3, 1, 2 })
        {
            await AssignAsync(world, item, world.Annotator);
        }

        await using var host = await StartAsync(world);

        var page = await PageAsync(host, ScreenPaths.WorkList, world.Annotator);

        Assert.Equal(["3", "1", "2"], Items(page));
        Assert.DoesNotContain("<time", page, StringComparison.Ordinal);
        Assert.DoesNotMatch("[0-9]{2}/[0-9]{2}/[0-9]{4}", page);
    }

    [DatabaseFact]
    public async Task DraftIsMarkedAndCountsAsNothing()
    {
        await using var world = await WorldAsync(items: 2);
        await SeededAssignments.EveryoneAsync(world.Database, 1);
        Assert.Equal(DraftOutcome.Kept, await new AnnotationDrafts(world.Source, DraftLifetime).KeepAsync(1, world.Annotator, 2, Marked, Token));
        await using var host = await StartAsync(world);

        var all = await PageAsync(host, ScreenPaths.WorkList, world.Annotator);
        var drafted = await PageAsync(host, $"{ScreenPaths.WorkList}?{WorkListScreen.SituationKey}=rascunho", world.Annotator);
        var toDo = await PageAsync(host, $"{ScreenPaths.WorkList}?{WorkListScreen.SituationKey}=a-fazer", world.Annotator);
        var unknown = await PageAsync(host, $"{ScreenPaths.WorkList}?{WorkListScreen.SituationKey}=zqx", world.Annotator);
        var start = await PageAsync(host, ScreenPaths.Home, world.Annotator);
        var stock = await PageAsync(host, ScreenPaths.Collection, world.Curator);

        var totals = new WorkTotals(2, 1);
        Assert.Equal(["1", "2"], Items(all));
        Assert.Equal([WorkListScreen.ToDo, WorkListScreen.Draft], States(all));
        Assert.Contains(StatusOf(WorkListScreen.Counted(totals)), all, StringComparison.Ordinal);
        Assert.Equal(["2"], Items(drafted));
        Assert.Equal(["1"], Items(toDo));
        Assert.Equal(Items(all), Items(unknown));
        Assert.DoesNotContain(WorkListScreen.FilterInUse, unknown, StringComparison.Ordinal);
        Assert.Contains(StatusOf(WorkListScreen.CountedOnly(totals, drafted: true)), drafted, StringComparison.Ordinal);
        Assert.Contains(StatusOf(WorkListScreen.CountedOnly(totals, drafted: false)), toDo, StringComparison.Ordinal);
        Assert.Contains(WorkListScreen.Counted(totals), start, StringComparison.Ordinal);
        Assert.Equal(Enumerable.Repeat(CollectionMarkingTexts.CaptionOf(CollectionAnnotation.None), 2), States(stock));
    }

    [DatabaseFact]
    public async Task ItemDecidedByTheOtherLooksTheSameAsAnItemOnlyMine()
    {
        await using var world = await WorldAsync(items: 1);
        await AssignAsync(world, 1, world.Annotator);
        await using var host = await StartAsync(world);

        var onlyMine = await SeenAsync(host, world.Annotator);
        await AssignAsync(world, 1, world.CuratorOfTheOtherDomain);
        var ofTheTwo = await SeenAsync(host, world.Annotator);
        _ = await SeededAnnotations.RecordAsync(world.Source, 1, world.CuratorOfTheOtherDomain, 1);
        var decidedByTheOther = await SeenAsync(host, world.Annotator);

        Assert.Equal(["1"], Items(WebUtility.HtmlDecode(Encoding.UTF8.GetString(onlyMine[0]))));
        Assert.Equal(onlyMine, ofTheTwo);
        Assert.Equal(onlyMine, decidedByTheOther);
    }

    [DatabaseFact]
    public async Task EmptyListSaysSo()
    {
        await using var world = await WorldAsync(items: 1);
        await using var host = await StartAsync(world);

        var nothing = await PageAsync(host, ScreenPaths.WorkList, world.Annotator);
        var start = await PageAsync(host, ScreenPaths.Home, world.Annotator);
        await AssignAsync(world, 1, world.Annotator);
        var filtered = await PageAsync(host, $"{ScreenPaths.WorkList}?{WorkListScreen.SituationKey}=rascunho", world.Annotator);

        Assert.Contains($"<p class=\"empty-state__title\">{WorkListScreen.Nothing}</p>", nothing, StringComparison.Ordinal);
        Assert.Contains(WorkListScreen.WhenItemsCome, nothing, StringComparison.Ordinal);
        Assert.DoesNotContain("<form class=\"filter\"", nothing, StringComparison.Ordinal);
        Assert.Contains(WorkListScreen.Nothing, start, StringComparison.Ordinal);
        Assert.Contains(WorkListScreen.NothingFiltered, filtered, StringComparison.Ordinal);
        Assert.Contains(WorkListScreen.FilterInUse, filtered, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task WithoutCampaignTheListIsEmptyAndSaysSo()
    {
        await using var world = await WorldAsync(items: 1);
        await AssignAsync(world, 1, world.Annotator);
        await SeededCampaigns.CloseAsync(world.Database.AppConnectionString, 1);
        await using var host = await StartAsync(world);

        var page = await PageAsync(host, ScreenPaths.WorkList, world.Annotator);

        Assert.Contains(WorkListScreen.NoCampaign, page, StringComparison.Ordinal);
        Assert.Empty(Items(page));
    }

    [DatabaseFact]
    public async Task WithNoDomainGrantedTheListIsEmptyAndSaysWhy()
    {
        await using var world = await WorldAsync(items: 1);
        await AssignAsync(world, 1, world.Annotator);
        await using var host = await StartAsync(world, new CollectionScreensRouteTests.NoGrants());

        var page = await PageAsync(host, ScreenPaths.WorkList, world.Annotator);

        Assert.Contains(WorkListScreen.NoGrant, page, StringComparison.Ordinal);
        Assert.DoesNotContain("<form class=\"filter\"", page, StringComparison.Ordinal);
        Assert.Empty(Items(page));
    }

    [DatabaseFact]
    public async Task OnlyAnnotationReachesTheWorkList()
    {
        await using var world = await WorldAsync(items: 1);
        await using var host = await StartAsync(world);
        var declared = Assert.Single(MappedRoutes.Read(), route => route.Pattern == ScreenPaths.WorkList);

        var curating = await AnswerOfAsync(host, ScreenPaths.WorkList, world.Curator);
        var missing = await AnswerOfAsync(host, Missing, world.Curator);
        var annotating = await AnswerOfAsync(host, ScreenPaths.WorkList, world.Annotator);
        var start = await PageAsync(host, ScreenPaths.Home, world.Curator);

        Assert.Equal((WorkListScreen.Title, 27), (declared.Access?.Caption, declared.Access?.Place ?? 0));
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.OK), (curating.Status, missing.Status, annotating.Status));
        Assert.Equal(WithoutAddress(missing.Body), WithoutAddress(curating.Body));
        Assert.DoesNotContain(WorkListScreen.Title, start, StringComparison.Ordinal);
        Assert.DoesNotContain("inicio-itens", start, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task CollectionFiltersByAnnotationState()
    {
        await using var world = await WorldAsync(items: 3);
        await SeededAssignments.EveryoneAsync(world.Database, 1);
        _ = await SeededAnnotations.RecordAsync(world.Source, 1, world.Annotator, 2);
        _ = await SeededAnnotations.RecordAsync(world.Source, 1, world.Annotator, 3);
        _ = await SeededAnnotations.RecordAsync(world.Source, 1, world.CuratorOfTheOtherDomain, 3);
        await using var host = await StartAsync(world);

        var all = await PageAsync(host, ScreenPaths.Collection, world.Curator);
        var none = await FilteredAsync("sem-anotacao");
        var waiting = await FilteredAsync("aguarda-outra");
        var closed = await FilteredAsync("fechado");
        var unknown = await FilteredAsync("zqx");

        Assert.Equal(
            [
                $"3 {CollectionMarkingTexts.CaptionOf(CollectionAnnotation.Closed)}", $"2 {CollectionMarkingTexts.CaptionOf(CollectionAnnotation.Waiting)}",
                $"1 {CollectionMarkingTexts.CaptionOf(CollectionAnnotation.None)}"
            ],
            Items(all).Zip(States(all), (item, state) => $"{item} {state}"));
        Assert.Equal(["1", "2", "3"], new[] { none, waiting, closed }.Select(page => Assert.Single(Items(page))));
        Assert.Contains("<option value=\"aguarda-outra\" selected", waiting, StringComparison.Ordinal);
        Assert.All(new[] { none, waiting, closed }, page => Assert.Matches("<p class=\"status\">1 [^<0-9]+ 1 [^<0-9]+</p>", page));
        Assert.Equal(Items(all), Items(unknown));

        Task<string> FilteredAsync(string state) => PageAsync(host, $"{ScreenPaths.Collection}?{CollectionScreen.MarkingKey}={state}", world.Curator);
    }

    [Fact]
    public async Task WithNoDatabaseDeclaredTheListSaysItCannot()
    {
        await using var host = await SessionedHost.StartAsync(services => services, WorkListScreensEndpoint.Map, Token);

        using var answer = await host.GetAsync(ScreenPaths.WorkList, host.SeedSession(), encrypted: true, Token);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, answer.StatusCode);
    }

    private static async Task<EmptyingWorld> WorldAsync(int items)
    {
        var world = await EmptyingWorld.CreateAsync();
        if (items > 1)
        {
            await world.AddItemsAsync(items - 1);
        }

        await SeededAnnotations.VersionAsync(world.Source, 1);
        await SeededCampaigns.CoverAsync(world.Database.AppConnectionString, 1);
        return world;
    }

    private static async Task AssignAsync(EmptyingWorld world, long item, long person) =>
        Assert.NotEqual(0, await SeededAssignments.GiveAsync(world.Source, 1, world.Curator, person, item));

    private static Task<SessionedHost> StartAsync(EmptyingWorld world, DomainGrants? grants = null) =>
        SessionedHost.StartAsync(
            services => services
                .AddSingleton(provider => new OperatorAdministration(
                    new PersonRegistry(world.Source), new PersonCredentials(world.Source, new PasswordDerivation(1)), provider.GetRequiredService<SessionStore>(),
                    new PersonNotices(world.Source)))
                .AddSingleton(grants ?? new RegisteredDomainGrants(world.Source))
                .AddSingleton(new ItemListing(world.Source))
                .AddSingleton(new PersonRegistry(world.Source))
                .AddSingleton(new Campaigns(world.Source, TimeProvider.System, new CampaignDrawing(CampaignDraw.Of, CampaignDraw.Pairable, CampaignDraw.LargestShare)))
                .AddSingleton(new WorkList(world.Source, DraftLifetime))
                .AddSingleton(new DomainListing(world.Source)),
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                EntryPageEndpoint.Map(routes);
                CollectionScreensEndpoint.Map(routes);
                WorkListScreensEndpoint.Map(routes);
            },
            Token);

    // What the person is given of the list and of the start, byte for byte.
    private static async Task<byte[][]> SeenAsync(SessionedHost host, long person) =>
        [(await AnswerOfAsync(host, ScreenPaths.WorkList, person)).Body, (await AnswerOfAsync(host, ScreenPaths.Home, person)).Body];

    private static async Task<string> PageAsync(SessionedHost host, string route, long person)
    {
        var (status, body) = await AnswerOfAsync(host, route, person);
        Assert.Equal(HttpStatusCode.OK, status);
        return WebUtility.HtmlDecode(Encoding.UTF8.GetString(body));
    }

    private static async Task<(HttpStatusCode Status, byte[] Body)> AnswerOfAsync(SessionedHost host, string route, long person)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(route, UriKind.Relative));
        request.Headers.Accept.ParseAdd(SampleReviewWorld.Browser);
        using var response = await host.SendAsync(request, host.Sessions.Open(person), encrypted: true, Token);
        return (response.StatusCode, await response.Content.ReadAsByteArrayAsync(Token));
    }

    private static string StatusOf(string counted) => $"<p class=\"status\">{counted}</p>";

    private static string[] Items(string page) => [.. ListedItem().Matches(page).Select(found => found.Groups[1].Value)];

    // The state of each row, in the column of the situation of the list or of the annotation of the stock.
    private static string[] States(string page) => [.. ListedState().Matches(page).Select(found => found.Groups[1].Value)];

    private static string WithoutAddress(byte[] page) => AddressOfTheSelector().Replace(Encoding.UTF8.GetString(page), string.Empty);

    [GeneratedRegex("action=\"[^\"]*\"", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AddressOfTheSelector();

    [GeneratedRegex("rowheader\"><a href=\"[^\"]+\">Item\u00A0([0-9]+)</a>", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ListedItem();

    [GeneratedRegex("data-header=\"(?:Situação|Anotação)\"[^>]*>\\s*<span[^>]*><span[^>]*>[^<]*</span>([^<]+)</span>", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ListedState();
}
