using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using Core.Host.Campaigning;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.Content.Opinions;
using static Core.Host.Tests.Campaigning.OpinionCase;

namespace Core.Host.Tests.Campaigning;

/// <summary>What the screen of the opinion draws of each answer, and what it keeps from who evaluates and from anyone when the number is small.</summary>
public sealed class OpinionScreenRenderTests
{
    private const string Checks = "conferencias";
    private const string Preventing = "itens-que-impedem";
    private const string Excluded = "itens-fora";

    /// <summary>Forty items decided, six open, seven with no reading and five with a reading of the two.</summary>
    private static IEnumerable<StandingItem> Unfinished => [.. Settled(1, 40), .. Open(41, 6), .. Unread(47, 7), .. Items(54, 5, new StandingItem(0, 2, 1))];

    [Fact]
    public async Task EvaluationGetsCountsAndCurationGetsItems()
    {
        var evaluation = await PageAsync(View(byTheEvaluation: true, Unfinished));
        var curation = await PageAsync(View(byTheEvaluation: false, Unfinished));

        string[][] checks =
        [
            ["Campanha encerrada", "Sim", OpinionScreen.NoItems],
            ["Leituras que a campanha pediu", "Não", "12"],
            ["Nenhuma divergência aberta", "Não", "6"],
            ["Excluídos contados por motivo", "Sim", "0"],
            ["Medição da base atual", "Sim", OpinionScreen.NoItems],
        ];
        Assert.Equal(checks, RowsOf(evaluation, Checks));
        Assert.Equal(checks, RowsOf(curation, Checks));
        Assert.Empty(RowsOf(evaluation, Preventing));
        Assert.DoesNotContain(evaluation.QuerySelectorAll("a"), link => link.GetAttribute("href")!.StartsWith("/acervo/", StringComparison.Ordinal));

        var items = RowsOf(curation, Preventing);
        Assert.Equal(18, items.Length);
        Assert.Equal(["Item 41", "Divergência aberta"], items[0]);
        Assert.Equal(["Item 47", "Faltam 2 leituras"], items[6]);
        Assert.Equal(["Item 58", "Falta uma leitura"], items[^1]);
        Assert.Equal(ScreenPaths.CollectionItemOf(41), TableOf(curation, Preventing)!.QuerySelector("tbody a")!.GetAttribute("href"));
    }

    [Fact]
    public async Task OneItemHalfReadHidesEveryCountOfThePending()
    {
        var page = await PageAsync(View(byTheEvaluation: true, [.. Settled(1, 40), .. Open(41, 6), .. Unread(47, 7), new StandingItem(54, 2, 1)]));

        Assert.Equal([ProgressScreen.Hidden, ProgressScreen.Hidden], RowsOf(page, Checks)[1..3].Select(row => row[2]));
    }

    [Fact]
    public async Task OnlyTheEvaluationMayAskForAnother()
    {
        Assert.Equal(ScreenPaths.OpinionNew, (await PageAsync(View(byTheEvaluation: true, Unfinished))).QuerySelector("form")!.GetAttribute("action"));
        Assert.Null((await PageAsync(View(byTheEvaluation: false, Unfinished))).QuerySelector("form"));
    }

    [Fact]
    public async Task RequestThatCameTooSoonSaysHowLongToWaitAndKeepsTheOpinion()
    {
        var page = await ScreenPattern.DocumentAsync(
            typeof(OpinionScreen), new Dictionary<string, object?> { [nameof(OpinionScreen.View)] = View(byTheEvaluation: true, Unfinished), [nameof(OpinionScreen.Wait)] = 40 });

        var notice = Assert.Single(page.QuerySelectorAll(".notice"));
        Assert.EndsWith(
            "Você emitiu um parecer há 20 segundos. Tente de novo em 40 segundos. O pedido anterior conta mesmo se a página dele não chegou a abrir.", notice.TextContent.TrimEnd(), StringComparison.Ordinal);
        Assert.Equal("status", notice.GetAttribute("role"));
        Assert.NotEmpty(RowsOf(page, Checks));
    }

    [Fact]
    public async Task ExcludedAreGroupedByReason()
    {
        IEnumerable<StandingItem> items =
        [
            .. Settled(1, 40), .. Undecided(41, 6), .. Emptied(47, 5), .. NeitherFits(52, 7),
            .. Items(59, 8, new StandingItem(0, 2, 2) { Reasons = [Context, "zqx-outro"] }), .. Items(67, 9, new StandingItem(0, 2, 2)),
        ];
        var page = await PageAsync(View(byTheEvaluation: true, items));

        Assert.Equal(
            [
                ["Não decidível: Zqx falta contexto", "6"], ["Não decidível: motivos diferentes", "8"], ["Não decidível: nenhuma das duas serve", "7"], ["Sem motivo registrado", "9"],
            ],
            RowsOf(page, Excluded).OrderBy(row => row[0], StringComparer.Ordinal));
        Assert.Contains(["Excluídos contados por motivo", "Não", "30"], RowsOf(page, Checks));
    }

    [Fact]
    public async Task ItemLeftOutWithNoReasonIsNamedToTheCuration()
    {
        var page = await PageAsync(View(byTheEvaluation: false, [.. Settled(1, 40), .. Undecided(41, 6), new StandingItem(47, 2, 2)]));

        Assert.Equal(["Item 47", "Sem motivo registrado"], Assert.Single(RowsOf(page, Preventing)));
    }

    [Theory]
    [InlineData(true, 3)]
    [InlineData(true, 20)]
    [InlineData(false, 3)]
    [InlineData(false, 20)]
    public async Task EmptiedItemsChangeNothingTheOpinionTells(bool byTheEvaluation, int emptied)
    {
        IEnumerable<StandingItem> ready = [.. Settled(1, 40), .. Undecided(41, 6)];

        foreach (var items in new[] { ready, [.. ready, .. Open(47, 6)] })
        {
            var without = await PageAsync(View(byTheEvaluation, items));
            var with = await PageAsync(View(byTheEvaluation, [.. items, .. Emptied(60, emptied)]));

            Assert.Equal(without.DocumentElement.TextContent, with.DocumentElement.TextContent);
        }
    }

    [Theory]
    [InlineData(true, false, "6")]
    [InlineData(false, false, "6")]
    [InlineData(true, true, ProgressScreen.Hidden)]
    [InlineData(false, true, ProgressScreen.Hidden)]
    public async Task ItemsEmptiedAfterTheLastProgressHideTheItemsAndAreNotTold(bool byTheEvaluation, bool diverged, string reason)
    {
        // The progress told 3 items more. With none settled, which no screen tells, the reason stays hidden too, or the sum would give the 3 back.
        IEnumerable<StandingItem> withText = [.. diverged ? Items(1, 40, new StandingItem(0, 2, 2) { Diverged = true, Chosen = true, Decided = true }) : Settled(1, 40), .. Undecided(41, 6)];
        var without = await PageAsync(View(byTheEvaluation, withText, emptiedSince: 3));
        var with = await PageAsync(View(byTheEvaluation, [.. withText, .. Emptied(47, 3)], emptiedSince: 3));

        Assert.Equal(ProgressScreen.Hidden, FactOf(with, "Itens"));
        Assert.Equal([["Não decidível: Zqx falta contexto", reason]], RowsOf(with, Excluded));
        Assert.Equal(without.DocumentElement.TextContent, with.DocumentElement.TextContent);
    }

    [Fact]
    public async Task SmallReasonHidesAnotherWithIt()
    {
        var page = await PageAsync(View(byTheEvaluation: true, [.. Settled(1, 40), .. Undecided(41, 3), .. NeitherFits(44, 6)]));

        Assert.Equal([ProgressScreen.Hidden, ProgressScreen.Hidden], RowsOf(page, Excluded).Select(row => row[1]));
        Assert.Equal(ProgressScreen.Hidden, FactOf(page, "Itens"));
        Assert.DoesNotContain("%", FactOf(page, "Em dupla"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task HiddenNumberIsTheSameMarkInEveryPartOfTheOpinion()
    {
        var notReady = await PageAsync(View(byTheEvaluation: true, [.. Settled(1, 40), .. Open(41, 6), .. Unread(47, 7), new StandingItem(54, 2, 1)]));
        var ready = await PageAsync(View(byTheEvaluation: true, [.. Settled(1, 40), .. Undecided(41, 3), .. NeitherFits(44, 6)]));

        Assert.Equal(2, TableOf(notReady, Checks)!.QuerySelectorAll("td .mark--hidden").Length);
        Assert.Equal(2, TableOf(ready, Excluded)!.QuerySelectorAll("td .mark--hidden").Length);
        Assert.All(["Itens", "Coincidência parcial", "Além do acaso (alfa)"], term => Assert.NotNull(DetailOf(ready, term)!.QuerySelector(".mark--hidden")));
    }

    [Fact]
    public async Task ReadySetTellsItsNumbersAndTheMeasureOnlyToTheEvaluation()
    {
        IEnumerable<StandingItem> items = [.. Settled(1, 40), .. Items(41, 10, new StandingItem(0, 2, 2) { Diverged = true, Chosen = true, Decided = true })];
        var evaluation = await PageAsync(View(byTheEvaluation: true, items));
        var curation = await PageAsync(View(byTheEvaluation: false, items));

        foreach (var page in new[] { evaluation, curation })
        {
            Assert.Contains(OpinionScreen.Ready, StatusOf(page), StringComparison.Ordinal);
            Assert.DoesNotContain(OpinionScreen.NotReady, StatusOf(page), StringComparison.Ordinal);
            Assert.Equal(("50", "50 (100%)", "10"), (FactOf(page, "Itens"), FactOf(page, "Em dupla"), FactOf(page, "Divergências resolvidas")));
            Assert.Empty(RowsOf(page, Checks));
        }

        Assert.Equal((ProgressScreen.Hidden, ProgressScreen.Hidden), (FactOf(evaluation, "Coincidência parcial"), FactOf(evaluation, "Além do acaso (alfa)")));
        Assert.Null(FactOf(curation, "Coincidência parcial"));
        Assert.Null(FactOf(curation, "Além do acaso (alfa)"));
    }

    [Fact]
    public async Task LowAgreementIsToldBesideTheYes()
    {
        // Ten items read alike and forty read apart, each of these resolved.
        var measured = MeasurementCase.View([.. MeasurementCase.Items(1, 10, MeasurementCase.A, MeasurementCase.A), .. MeasurementCase.Items(11, 40, MeasurementCase.A, MeasurementCase.B)]).Told[0].Shown;
        IEnumerable<StandingItem> items = [.. Settled(1, 10), .. Items(11, 40, new StandingItem(0, 2, 2) { Diverged = true, Chosen = true, Decided = true })];

        var page = await PageAsync(View(byTheEvaluation: true, items) with { Measured = measured });

        Assert.Contains(OpinionScreen.Ready, StatusOf(page), StringComparison.Ordinal);
        Assert.Equal(("0,20", "40"), (FactOf(page, "Coincidência parcial"), FactOf(page, "Divergências resolvidas")));
        Assert.NotEqual(ProgressScreen.Hidden, FactOf(page, "Além do acaso (alfa)"));
    }

    // Of 24 measured and then 26: ready, with the partial and without the coefficient.
    [Fact]
    public async Task ReadySetMeasuredAFewItemsAfterHidesTheCoefficient()
    {
        var first = MeasurementCase.Items(1, 24, MeasurementCase.A, MeasurementCase.A);
        var measured = MeasurementCase.View(first, [.. first, .. MeasurementCase.Items(25, 2, MeasurementCase.B, MeasurementCase.B)]).Told[0].Shown;

        var page = await PageAsync(View(byTheEvaluation: true, Settled(1, 26)) with { Measured = measured });

        Assert.Contains(OpinionScreen.Ready, StatusOf(page), StringComparison.Ordinal);
        Assert.Equal(("26", "1,00", ProgressScreen.Hidden), (FactOf(page, "Itens"), FactOf(page, "Coincidência parcial"), FactOf(page, "Além do acaso (alfa)")));
    }

    [Fact]
    public async Task MeasurementOfAnotherBaseIsTheCheckThatFails()
    {
        var page = await PageAsync(View(byTheEvaluation: true, Settled(1, 40), measured: false));

        Assert.Contains(OpinionScreen.NotReady, StatusOf(page), StringComparison.Ordinal);
        Assert.Equal(["Medição da base atual", "Não", OpinionScreen.NoItems], Assert.Single(RowsOf(page, Checks), row => row[1] == "Não"));
    }

    [Theory]
    [InlineData(true, "era Pronto")]
    [InlineData(false, "era Não está pronto")]
    public async Task OutdatedOpinionShowsWhatItWasAndNoNumber(bool measured, string before)
    {
        var page = await PageAsync(View(byTheEvaluation: true, Settled(1, 40), measured, current: false));

        Assert.Contains(OpinionScreen.Outdated, StatusOf(page), StringComparison.Ordinal);
        Assert.Contains(before, StatusOf(page), StringComparison.Ordinal);
        Assert.Empty(page.QuerySelectorAll("table, dl"));
        Assert.NotNull(page.QuerySelector("form"));
    }

    // Decision 0123: an opinion may be outdated with nothing changed in the set.
    [Theory]
    [InlineData(true, "emita outro.")]
    [InlineData(false, "a Avaliação pode emitir outro.")]
    public async Task OutdatedOpinionSaysThatTheSetOrHowItIsCountedChanged(bool byTheEvaluation, string next)
    {
        var page = await PageAsync(View(byTheEvaluation, Settled(1, 40), current: false));

        Assert.EndsWith($"O conjunto, ou a forma de contá-lo, mudou depois do parecer: {next}", Assert.Single(page.QuerySelectorAll(".notice")).TextContent.TrimEnd(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task OpinionKeptBeforeItSaidWhereTheCampaignWasShowsItsNumbers()
    {
        var read = new OpinionReading(OpinionOutcome.Done) { Campaign = new OpinionCampaign(12, 2), Kept = [OfBefore], IsCurrent = true, ByTheEvaluation = true };

        var page = await PageAsync(OpinionView.Of(read, Limit));

        Assert.Contains(OpinionScreen.Ready, StatusOf(page), StringComparison.Ordinal);
        Assert.Equal(("50", "50 (100%)", "10"), (FactOf(page, "Itens"), FactOf(page, "Em dupla"), FactOf(page, "Divergências resolvidas")));
    }

    [Fact]
    public async Task BeforeTheFirstOpinionOnlyTheEvaluationIsOfferedOne()
    {
        var read = new OpinionReading(OpinionOutcome.Done) { Campaign = new OpinionCampaign(12, 2), ByTheEvaluation = true };
        var evaluation = await PageAsync(OpinionView.Of(read, Limit));
        var curation = await PageAsync(OpinionView.Of(read with { ByTheEvaluation = false }, Limit));

        Assert.Equal("12", evaluation.QuerySelector($"input[name='{OpinionScreen.CampaignField}']")!.GetAttribute("value"));
        Assert.Contains("Nenhum parecer emitido.", curation.Body!.TextContent, StringComparison.Ordinal);
        Assert.Null(curation.QuerySelector("form"));
    }

    [Fact]
    public void OpinionIsToldAgainstEveryOneBeforeIt()
    {
        var before = View(byTheEvaluation: true, [.. Settled(1, 40), .. Undecided(41, 10)]).Read;
        var after = View(byTheEvaluation: true, [.. Settled(1, 38), .. Undecided(39, 12)]).Read;

        var alone = OpinionView.Of(after, Limit).Shown!;
        var told = OpinionView.Of(after with { Kept = [.. before.Kept, .. after.Kept] }, Limit).Shown!;

        Assert.Equal((12, null), (Assert.Single(alone.Excluded).Value, Assert.Single(told.Excluded).Value));
    }

    private static Task<IHtmlDocument> PageAsync(OpinionView view) => ScreenPattern.DocumentAsync(typeof(OpinionScreen), new Dictionary<string, object?> { [nameof(OpinionScreen.View)] = view });

    private static IElement? TableOf(IHtmlDocument page, string id) => page.QuerySelector($"[aria-labelledby='{id}-legenda']");

    private static string[][] RowsOf(IHtmlDocument page, string id) => TableOf(page, id) is { } table ? ScreenPattern.RowsOf(table) : [];

    private static string StatusOf(IHtmlDocument page) => page.QuerySelector("p.status")!.TextContent;

    private static string? FactOf(IHtmlDocument page, string term) => DetailOf(page, term) is { } detail ? ScreenPattern.Read(detail) : null;

    private static IElement? DetailOf(IHtmlDocument page, string term) => page.QuerySelectorAll("dt").SingleOrDefault(one => one.TextContent.Trim() == term)?.NextElementSibling;
}
