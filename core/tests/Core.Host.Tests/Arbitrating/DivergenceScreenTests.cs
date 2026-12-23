using System.Net;
using AngleSharp.Dom;
using Core.Annotation;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Annotation;
using Core.Persistence.Content;
using Core.Persistence.Content.Arbitrating;
using Core.Persistence.Content.Reading;
using Core.Tests.Support.Annotation;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Host.Tests.Arbitrating;

/// <summary>The queue of the divergences and the page of one, rendered as the server renders them, with no database: the words of every state they have.</summary>
public sealed class DivergenceScreenTests
{
    private const string Words = "zqx-um zqx-dois";

    private static readonly DateTimeOffset At = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    private static readonly Taxonomy InForce = new RehearsalTaxonomy(RehearsalFolders.First).Loaded;

    private static readonly BlindReading Decided = new(["zqx-cat-a"], "zqx-cat-a", false, new Dictionary<string, string> { ["zqx-eixo"] = "alto" }, [new(0, 6, Stale: false)]);

    private static readonly BlindReading Undecided = new([], null, false, new Dictionary<string, string>(), []) { UndecidedReason = "contexto-insuficiente" };

    [Fact]
    public async Task QueueWithNothingOpenSaysSo()
    {
        var page = await ListAsync([]);

        Assert.Equal(DivergencesScreen.Nothing, page.QuerySelector(".empty-state__title")?.TextContent);
        Assert.Null(page.QuerySelector("table"));
        Assert.Null(page.QuerySelector("#nao-decidiveis"));
    }

    [Fact]
    public async Task QueueOfTwoCampaignsTellsTheSizeAndTheAgeOfEach()
    {
        var page = await ListAsync([Open(1, campaign: 1, days: 9), Open(2, campaign: 2, days: 1), Open(3, campaign: 2, days: 0)]);

        Assert.Equal("3 abertas, a mais antiga há 9 dias", page.QuerySelector("h1 + .status")?.TextContent);
        Assert.Equal([("Campanha 1", "1 aberta, há 9 dias"), ("Campanha 2", "2 abertas, a mais antiga há 1 dia")], Facts(page));
        Assert.Equal(["9 dias", "1 dia", "menos de 1 dia"], ScreenPattern.RowsOf(page).Select(row => row[2]));
    }

    [Fact]
    public async Task QueueShowsThePageGivenAndTheTotalOfAll()
    {
        var waiting = new WaitingDivergences([new(1, DivergencesScreen.Size + 1, At.AddDays(-9))], [Open(51, days: 2)], []) { Page = 2, PageCount = 2 };

        var page = await ListAsync(waiting);

        Assert.Equal([("Item 51", "2 dias")], ScreenPattern.RowsOf(page).Select(row => (row[0], row[2])));
        Assert.Equal("51 abertas, a mais antiga há 9 dias", page.QuerySelector("h1 + .status")?.TextContent);
        Assert.Contains($"?{DivergencesScreen.PageKey}=1", page.QuerySelectorAll("a").Select(link => link.GetAttribute("href")));
    }

    [Theory]
    [InlineData("Categorias, Principal, Eixo ZQX", "As leituras diferem nas categorias, na principal e em Eixo ZQX", "categories", "principal", "axis/zqx-eixo")]
    [InlineData("Principal", "As leituras diferem na principal", "principal")]
    [InlineData("Uma leitura não decidiu", "Uma leitura decidiu, a outra não", "outcome")]
    [InlineData("zqx-outro", "As leituras diferem em zqx-outro", "axis/zqx-outro")]
    public async Task WhatTheReadingsDifferInIsSaidByItsLabels(string inTheQueue, string onThePage, params string[] differs)
    {
        var open = Open(1) with { Differs = differs };

        var queue = await ListAsync([open]);
        var page = await PageAsync(new() { [nameof(DivergenceScreen.Read)] = new BlindDivergence(open, [Decided, Undecided], []) });

        Assert.Equal(inTheQueue, ScreenPattern.RowsOf(queue)[0][1]);
        Assert.Equal(onThePage, page.QuerySelector("h1 + .status")?.TextContent);
    }

    [Fact]
    public async Task ReadingsStandSideBySideInLabelsAndTheSupportWaitsForTheText()
    {
        var closed = await PageAsync(new());
        var opened = await PageAsync(new() { [nameof(DivergenceScreen.Texts)] = Read(Words) });

        Assert.Equal(["Leitura 1", "Leitura 2"], closed.QuerySelectorAll(".leitura > h2").Select(head => head.TextContent));
        Assert.Equal(
            [("Categorias", "Categoria ZQX A"), ("Principal", "Categoria ZQX A"), ("Eixo ZQX", "Valor ZQX alto"), ("Apoio", DivergenceScreen.Closed)], Facts(closed.QuerySelectorAll(".leitura")[0]));
        Assert.Equal(
            [("Categorias", "Não foi possível decidir: Motivo ZQX do contexto"), ("Principal", "—"), ("Eixo ZQX", "—"), ("Apoio", "—")], Facts(closed.QuerySelectorAll(".leitura")[1]));
        Assert.Equal(("Apoio", "zqx-um"), Facts(opened.QuerySelectorAll(".leitura")[0])[^1]);
        Assert.Equal((Words, "zqx-um"), (opened.QuerySelector(".sample__text")?.TextContent, opened.QuerySelector("mark")?.TextContent));
        Assert.Null(closed.QuerySelector(".sample__text"));
    }

    [Fact]
    public async Task OnlyTheItemInDecisionStandsOutInTheText()
    {
        var parts = new MaterialPart[] { new(1, null, null, Emptied: false), new(2, null, null, Emptied: false) };

        var page = await PageAsync(new() { [nameof(DivergenceScreen.Read)] = new BlindDivergence(Open(1), [Decided, Undecided], []), [nameof(DivergenceScreen.Parts)] = parts });

        Assert.Equal([true, false], page.QuerySelectorAll(".paged-list > li").Select(item => item.ClassList.Contains("paged-list__alvo")));
    }

    [Fact]
    public async Task CategoriesOfAReadingAreSeparatedAsTheOtherListsAre()
    {
        var several = Decided with { Categories = ["zqx-cat-a", "zqx-cat-b"] };

        var page = await PageAsync(new() { [nameof(DivergenceScreen.Read)] = new BlindDivergence(Open(1), [several, Decided], []) });

        Assert.Equal(("Categorias", "Categoria ZQX A, Categoria ZQX B"), Facts(page.QuerySelectorAll(".leitura")[0])[0]);
    }

    [Theory]
    [InlineData(false, DivergenceScreen.AlreadyDecided)]
    [InlineData(true, DivergenceScreen.DecidedMeanwhile)]
    public async Task DecidedOneShowsNoReadingAndNoForm(bool meanwhile, string told)
    {
        var page = await PageAsync(new() { [nameof(DivergenceScreen.Read)] = new BlindDivergence(Open(1), [], []), [nameof(DivergenceScreen.Meanwhile)] = meanwhile });

        Assert.Contains(told, page.QuerySelector(".notice")?.TextContent, StringComparison.Ordinal);
        Assert.Null(page.QuerySelector("form"));
        Assert.Null(page.QuerySelector(".leitura"));
    }

    [Fact]
    public async Task PrincipalThatCameFromATieIsToldAsOne()
    {
        var tied = Decided with { Categories = ["zqx-cat-a", "zqx-cat-b"], PrincipalDerived = true };

        var page = await PageAsync(new() { [nameof(DivergenceScreen.Read)] = new BlindDivergence(Open(1), [tied, Decided], []) });

        Assert.Equal(
            ["Empate entre as marcadas, com Categoria ZQX A como principal", "Categoria ZQX A"],
            page.QuerySelectorAll(".leitura").Select(reading => Facts(reading).Single(fact => fact.Term == "Principal").Told));
    }

    [Fact]
    public async Task FormSentBackKeepsWhatWasGivenAndSaysTheErrorAtItsField()
    {
        var page = await PageAsync(new()
        {
            [nameof(DivergenceScreen.Sent)] = new DivergenceScreen.Given(DivergenceTexts.First, "nenhuma") { MotiveError = DivergenceScreen.MotiveOfTheOther },
        });

        Assert.Equal(DivergenceTexts.First, page.QuerySelector($"input[name='{DivergenceScreen.DecisionField}'][checked]")?.GetAttribute("value"));
        Assert.Equal("nenhuma", page.QuerySelector($"select[name='{DivergenceScreen.MotiveField}'] option[selected]")?.GetAttribute("value"));
        Assert.Equal(DivergenceScreen.MotiveOfTheOther, page.QuerySelector("[role='alert']")?.TextContent.Trim());
    }

    [Fact]
    public async Task MotivesComeInTwoGroupsAndEndWithTheReasonsOfTheTaxonomy()
    {
        var page = await PageAsync(new());

        Assert.Equal(["Ao escolher uma leitura", "Ao não decidir"], page.QuerySelectorAll("optgroup").Select(group => group.GetAttribute("label")));
        Assert.Equal(
            ["A outra não cabe na definição", "A definição é ambígua", "Faltou contexto à outra", "Outro", DivergenceTexts.NeitherFits, "Motivo ZQX do contexto"],
            page.QuerySelectorAll("optgroup option").Select(option => option.TextContent.Trim()));
    }

    [Fact]
    public async Task WithNoDatabaseDeclaredTheQueueSaysItCannot()
    {
        var token = TestContext.Current.CancellationToken;
        await using var host = await SessionedHost.StartAsync(
            services => services.AddSingleton(_ => new ServiceCollection().BuildServiceProvider()), DivergenceScreensEndpoint.Map, token);
        var session = host.SeedSession();

        using var list = await host.GetAsync(ScreenPaths.Divergences, session, encrypted: true, token);
        using var page = await host.GetAsync(ScreenPaths.DivergenceOf(1), session, encrypted: true, token);

        Assert.Equal((HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable), (list.StatusCode, page.StatusCode));
    }

    private static OpenDivergence Open(long id, int campaign = 1, int days = 3) => new(id, id, campaign, ["categories"], At.AddDays(-days));

    private static Dictionary<long, ContentReadResult> Read(string text) => new() { [1] = new ContentReadResult { Outcome = ContentReadOutcome.Read, RowId = 1, Text = text } };

    private static Task<IDocument> ListAsync(IReadOnlyList<OpenDivergence> open) => ListAsync(new WaitingDivergences(
        [.. open.GroupBy(one => one.Campaign).Select(campaign => new CampaignDivergences(campaign.Key, campaign.Count(), campaign.Min(one => one.OpenedAt)))], open, []));

    private static async Task<IDocument> ListAsync(WaitingDivergences waiting) => await ScreenPattern.DocumentAsync(typeof(DivergencesScreen), new Dictionary<string, object?>
    {
        [nameof(DivergencesScreen.Waiting)] = waiting,
        [nameof(DivergencesScreen.InForce)] = InForce,
        [nameof(DivergencesScreen.At)] = At,
    });

    private static async Task<IDocument> PageAsync(Dictionary<string, object?> over)
    {
        var given = new Dictionary<string, object?>
        {
            [nameof(DivergenceScreen.Read)] = new BlindDivergence(Open(1), [Decided, Undecided], ["contexto-insuficiente"]),
            [nameof(DivergenceScreen.Parts)] = (IReadOnlyList<MaterialPart>)[new(1, "comment", null, Emptied: false)],
            [nameof(DivergenceScreen.InForce)] = InForce,
            [nameof(DivergenceScreen.Block)] = 1,
        };
        foreach (var (name, value) in over)
        {
            given[name] = value;
        }

        return await ScreenPattern.DocumentAsync(typeof(DivergenceScreen), given);
    }

    private static List<(string Term, string Told)> Facts(IParentNode within) =>
        [.. within.QuerySelectorAll(".facts__item").Select(fact => (fact.QuerySelector("dt")!.TextContent.Trim(), fact.QuerySelector("dd")!.TextContent.Trim()))];
}
