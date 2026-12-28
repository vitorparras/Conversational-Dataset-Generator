using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using Core.Agreement;
using Core.Host.Campaigning;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Ingestion.Contracts.Measuring;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Ingestion;
using static Core.Host.Tests.Campaigning.MeasurementCase;
using CampaignScreen = Core.Ingestion.Contracts.Measuring.CampaignScreen;

namespace Core.Host.Tests.Campaigning;

/// <summary>What the screens of the agreement say of what they are given: every result with its base, the people by code alone, no verdict, and nothing of a count the domain hides.</summary>
public sealed partial class MeasurementScreensRenderTests
{
    private static readonly Type[] OfAResult = [typeof(MeasurementScreen), typeof(MeasurementWhereScreen), typeof(MeasurementReadersScreen), typeof(MeasurementSeriesScreen)];

    /// <summary>Forty items the two read alike and ten they do not, with nothing on the third category.</summary>
    private static MeasurementView Whole => View([.. Items(1, 40, A, A), .. Items(41, 10, A, B)]);

    [Fact]
    public async Task EveryResultShowsItsBase()
    {
        foreach (var screen in OfAResult)
        {
            var rows = (await PageAsync(screen, Whole)).QuerySelectorAll("tbody tr");

            Assert.NotEmpty(rows);
            Assert.All(rows, row => Assert.Matches(Counted(), Cells(row)[^1]));
        }

        var summary = await PageAsync(typeof(MeasurementScreen), Whole);
        Assert.Equal(["Conjunto, coincidência total", "0,80", "50 itens"], Cells(Assert.Single(summary.QuerySelectorAll("tbody tr"), row => row.TextContent.Contains("total", StringComparison.Ordinal))));
    }

    [Theory]
    [InlineData(Reliable - 1, true)]
    [InlineData(Reliable, false)]
    public async Task ResultOverFewItemsIsMarkedAsOfASmallBase(int items, bool marked)
    {
        var page = await PageAsync(typeof(MeasurementWhereScreen), View(Items(1, items, A, A)));

        var row = Assert.Single(RowsOf(page, "companhia"));
        Assert.StartsWith(CampaignFacts.ItemsOf(items), Cells(row)[^1], StringComparison.Ordinal);
        Assert.Equal(marked, row.TextContent.Contains(MeasurementTexts.SmallBase, StringComparison.Ordinal));
    }

    [Fact]
    public void ReliableBaseIsThirtyUnlessTheDomainDeclaresAnother()
    {
        var limits = MeasurementLimits.Of(new Dictionary<string, string> { [MetricsConfiguration.SmallSliceLimitsPath] = "zqx-a=5,zqx-b=5", [MetricsConfiguration.ReliableBasesPath] = "zqx-b=50" });

        Assert.Equal((30, 50, 5), (limits.ReliableOf("zqx-a"), limits.ReliableOf("zqx-b"), limits.SmallSlice["zqx-b"]));
    }

    [Fact]
    public async Task DistributionShowsLabelsAndNoName()
    {
        var page = await PageAsync(typeof(MeasurementReadersScreen), Whole);

        Assert.Equal([$"{One} e {Other}"], RowsOf(page, "pares").Select(row => Cells(row)[0]));
        Assert.Equal(
            [[One, "Zqx rótulo a", "0,80", "50 itens"], [Other, "Zqx rótulo a", "1,00", "40 itens"], [Other, "Zqx rótulo b", "0,00", $"10 itens {MeasurementTexts.SmallBase}"]],
            RowsOf(page, "usos").Select(Cells));
        Assert.Contains("Nenhum item voltou à mesma pessoa.", page.Body!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PairShowsTheKappaApartFromHowOftenItCoincides() =>
        Assert.Equal([$"{One} e {Other}", "0,00", "0,80", "50 itens"], Cells(Assert.Single(RowsOf(await PageAsync(typeof(MeasurementReadersScreen), Whole), "pares"))));

    [Fact]
    public async Task MeasurementTellsWhatItsNumbersDependOnAndWhatWasLeftOut()
    {
        var view = View(
        [
            .. Items(1, 40, A, A),
            .. Items(41, 7, A, A).Where(reading => reading.Person == One),
            .. Items(51, 6, A, A).Select(reading => reading.Person == One ? reading : reading with { Categories = [], Principal = null }),
            .. Items(61, 8, A, A).Select(reading => reading with { PrincipalDerived = reading.Person == One }),
            .. Items(71, 9, A, A).Select(reading => reading with { FirstOccurrence = reading.ItemId - 70 }),
        ]);

        var facts = (await PageAsync(typeof(MeasurementScreen), view)).QuerySelectorAll(".facts__item").Select(fact => string.Join(": ", Cells(fact)));

        Assert.Equal(
            [
                "De uma leitura só: 7 itens",
                "Alguém não decidiu: 6 itens",
                "Fora só da principal, escolhida contra empate: 8 itens",
                "Repetidas de outra mensagem, que conta uma vez: 9 itens",
                "Taxonomia: versão zqx-2",
                "Forma: Comentário",
                "Coincidência parcial: parte comum dividida pelo total marcado (jaccard)",
                "Discordância: toda pesa igual (nominal)",
                $"Resumo das leituras medidas: {view.Told[0].Kept.BaseDigest}",
            ],
            facts);
    }

    [Fact]
    public async Task HiddenCountOfWhatWasLeftOutIsTheSameMark()
    {
        var few = Limit - 2;
        var view = View(
        [
            .. Items(1, 40, A, A),
            .. Items(41, few, A, A).Where(reading => reading.Person == One),
            .. Items(51, few, A, A).Select(reading => reading.Person == One ? reading : reading with { Categories = [], Principal = null }),
            .. Items(61, few, A, A).Select(reading => reading with { PrincipalDerived = reading.Person == One }),
            .. Items(71, few, A, A).Select(reading => reading with { FirstOccurrence = reading.ItemId - 70 }),
        ]);

        var facts = (await PageAsync(typeof(MeasurementScreen), view)).QuerySelectorAll(".facts__item").Take(4).ToList();

        Assert.All(facts, fact => Assert.Equal(ProgressScreen.Hidden, Cells(fact)[^1]));
        Assert.All(facts, fact => Assert.NotNull(fact.QuerySelector("dd .mark--hidden")));
    }

    [Fact]
    public async Task PersonWithThemselvesIsShownByCode()
    {
        var again = Enumerable.Range(1, 10).Select(item => Read(item, One, item > 8 ? B : A) with { SecondPass = true });

        var page = await PageAsync(typeof(MeasurementReadersScreen), View([.. Items(1, 40, A, A), .. again]));

        Assert.Equal([One, "0,80", $"10 itens {MeasurementTexts.SmallBase}"], Cells(Assert.Single(RowsOf(page, "consistencia"))));
    }

    [Fact]
    public async Task MeasurementWithNoPairSaysWhy()
    {
        var page = await PageAsync(typeof(MeasurementReadersScreen), View(Enumerable.Range(1, 40).Select(item => Read(item, One, A))));

        Assert.Empty(RowsOf(page, "pares"));
        Assert.Contains("Nenhum item medido tem a leitura de duas pessoas.", page.Body!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Nenhum item medido", (await PageAsync(typeof(MeasurementReadersScreen), Whole)).Body!.TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(199, 200, "0,99")]
    [InlineData(9999, 10000, "0,99")]
    [InlineData(99, 100, "0,99")]
    [InlineData(985, 1000, "0,99")]
    [InlineData(4, 5, "0,80")]
    [InlineData(1, 1, "1,00")]
    [InlineData(-1, 2, "-0,50")]
    [InlineData(-199, 200, "-0,99")]
    [InlineData(-9999, 10000, "-0,99")]
    [InlineData(-1, 1, "-1,00")]
    public void OnlyTheWholeIsShownAsOne(int numerator, int denominator, string shown) => Assert.Equal(shown, MeasurementTexts.ValueOf(Fraction.Of(numerator, denominator)));

    [Fact]
    public async Task NothingIsCalledApprovedOrFailed()
    {
        foreach (var screen in OfAResult)
        {
            Assert.DoesNotMatch(Verdict(), (await PageAsync(screen, Whole)).Body!.TextContent);
        }
    }

    [Fact]
    public async Task CategoriesLeftOutOfTheDoubleAreTold()
    {
        var page = await PageAsync(typeof(MeasurementWhereScreen), Whole);

        Assert.Equal(["Zqx rótulo a", "Zqx rótulo b"], RowsOf(page, "companhia").Select(row => Cells(row)[0]));
        Assert.Equal(["Zqx rótulo a e Zqx rótulo b", "10 itens"], Cells(Assert.Single(RowsOf(page, "trocas"))));
        Assert.Contains($"Nenhum item da dupla recebeu {C}.", page.Body!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SmallSwapIsOnlySaidToExist()
    {
        var hidden = await PageAsync(typeof(MeasurementWhereScreen), View([.. Items(1, 24, A, A), .. Items(25, 24, B, B), .. Items(49, 2, A, B)]));
        var none = await PageAsync(typeof(MeasurementWhereScreen), View(Items(1, 50, A, A)));

        Assert.Empty(RowsOf(hidden, "trocas"));
        Assert.Contains(MeasurementWhereScreen.FewSwaps, hidden.Body!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain(MeasurementWhereScreen.NoSwap, hidden.Body.TextContent, StringComparison.Ordinal);
        Assert.Contains(MeasurementWhereScreen.NoSwap, none.Body!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain(MeasurementWhereScreen.FewSwaps, none.Body.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HiddenCategoryIsSaidHiddenAndNotUnused()
    {
        var page = await PageAsync(typeof(MeasurementWhereScreen), View([.. Items(1, 40, A, A), .. Items(41, 8, B, B), .. Items(49, 2, C, C)]));

        Assert.Equal(["40 itens", ProgressScreen.Hidden, ProgressScreen.Hidden], RowsOf(page, "companhia").Select(row => Cells(row)[^1]));
        Assert.DoesNotContain("Nenhum item da dupla recebeu", page.Body!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MeasurementOfFewItemsShowsNoNumberAndNoOtherView()
    {
        var view = View(Items(1, 50, A, A), Items(1, Limit - 1, A, A));

        var summary = await PageAsync(typeof(MeasurementScreen), view);
        var series = await PageAsync(typeof(MeasurementSeriesScreen), view);

        Assert.Contains(ProgressScreen.Hidden, summary.Body!.TextContent, StringComparison.Ordinal);
        Assert.Empty(RowsOf(summary, "resultado-da-medicao"));
        Assert.Equal([$"{ScreenPaths.MeasurementOf(Campaign.Id)}?ver=anteriores"], summary.QuerySelectorAll(".actions a").Select(link => link.GetAttribute("href")));
        Assert.Equal([ProgressScreen.Hidden, "50 itens"], series.QuerySelectorAll("tbody tr").Select(row => Cells(row)[^1]));
    }

    [Fact]
    public async Task CountThatChangedLittleSinceTheMeasurementBeforeIsHiddenOnTheScreen()
    {
        var view = View([.. Items(1, 30, A, A), .. Items(31, 20, B, B)], [.. Items(1, 50, A, A), .. Items(51, 22, B, B)]);

        var page = await PageAsync(typeof(MeasurementWhereScreen), view);

        Assert.Equal([ProgressScreen.Hidden, ProgressScreen.Hidden], RowsOf(page, "companhia").Take(2).Select(row => Cells(row)[^1]));
    }

    // Of 24 and then 26: the partial and the base stay, and the coefficient of the last one is marked hidden in the summary and in the series.
    [Fact]
    public async Task CoefficientOverAFewItemsMoreIsHiddenOnEveryScreenThatHasIt()
    {
        CampaignReading[] first = [.. Items(1, 14, A, A), .. Items(15, 6, B, B), .. Items(21, 4, A, B)];
        var view = View(first, [.. first, .. Items(25, 1, A, A), .. Items(26, 1, A, B)]);

        var series = await PageAsync(typeof(MeasurementSeriesScreen), view);
        var summary = await PageAsync(typeof(MeasurementScreen), view);

        var rows = RowsOf(series, "medicoes").ConvertAll(Cells);
        Assert.Equal([("0,81", ProgressScreen.Hidden, true), ("0,83", MeasurementTexts.ValueOf(view.Told[1].Shown!.Alpha.Value), true)], rows.Select(row => (row[1], row[2], Counted().IsMatch(row[3]))));
        Assert.Single(series.QuerySelectorAll("td .mark--hidden"));
        Assert.Equal(ProgressScreen.Hidden, Cells(RowsOf(summary, "resultado-da-medicao")[2])[1]);
    }

    [Fact]
    public async Task EveryCountTheProgressToldIsWeighed()
    {
        var told = After(View(Items(1, 40, A, A), Items(1, 60, A, A)), 62, 70).Told;

        Assert.Equal((Concealment.Together, Concealment.None), (told[0].Withheld, told[1].Withheld));
    }

    // The progress published how many items were read more than once, of a hundred, and then sixty were measured. Told and a few away, the measurement hides; told and equal or apart by the
    // limit, it shows; hidden on the progress, by the few of the hundred it leaves or by a measurement of before, there is nothing to subtract from, and it shows.
    [Theory]
    [InlineData(62, 62, false)]
    [InlineData(56, 56, false)]
    [InlineData(60, 60, true)]
    [InlineData(65, 65, true)]
    [InlineData(97, null, true)]
    [InlineData(62, null, true, 59)]
    public async Task MeasurementAfterTheProgressHidesByWhatTheProgressTold(int twice, int? told, bool shows, params int[] measured)
    {
        var counts = new ToldCampaign(twice, 0, twice, 100);
        CampaignScreen[] agreement = [.. measured.Select(items => new CampaignScreen(new ToldCampaign(items, 0, items, 100), new MeasuredCounts(items, 0, null, null, null, EveryReplicated: false)))];
        counts = counts with { Told = ProgressCut.Of(counts, null, agreement, new SmallGroups(everyoneTwice: false, Limit)) };
        var progress = ProgressDesk.CampaignOf(new ProgressCampaign(2, true, counts, DateTimeOffset.UnixEpoch));
        var kept = View(Items(1, 60, A, A)).Told[0].Kept with { ReadTwice = (int?)counts.Shown(CampaignNumbers.Twice, twice) };

        var page = await PageAsync(typeof(MeasurementScreen), View() with { Told = ToldMeasurement.Of([kept], Limit) });

        Assert.Equal((told, told), (kept.ReadTwice, (int?)progress.Twice.Parts[0]));
        Assert.Equal(shows, page.Body!.TextContent.Contains("60 itens", StringComparison.Ordinal));
    }

    [Fact]
    public async Task MeasurementMadeAfterTheProgressToldACountAFewAwayShowsNoNumberAndSaysWhy()
    {
        var view = After(View(Items(1, 50, A, A), Items(1, 60, A, A)), 50, 62);

        var summary = await PageAsync(typeof(MeasurementScreen), view);
        var series = await PageAsync(typeof(MeasurementSeriesScreen), view);

        Assert.Contains(MeasurementTexts.WithheldOf(Concealment.Together), summary.Body!.TextContent, StringComparison.Ordinal);
        Assert.Empty(summary.QuerySelectorAll("tbody tr"));
        Assert.Equal([ProgressScreen.Hidden, "50 itens"], series.QuerySelectorAll("tbody tr").Select(row => Cells(row)[^1]));
        Assert.All([summary, series], (IHtmlDocument page) => Assert.DoesNotContain("60 itens", page.Body!.TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public async Task MeasurementWithoutTheDiagnosisAsksForAnother()
    {
        var view = Whole with { Told = [Whole.Told[0] with { Diagnosed = false }] };

        foreach (var screen in new[] { typeof(MeasurementWhereScreen), typeof(MeasurementReadersScreen) })
        {
            var page = await PageAsync(screen, view);
            Assert.Contains(MeasurementWhereScreen.Undiagnosed, page.Body!.TextContent, StringComparison.Ordinal);
            Assert.All(["usos", "companhia", "trocas"], (string table) => Assert.Empty(RowsOf(page, table)));
        }
    }

    [Theory]
    [InlineData(MeasurementScreen.Measured, "a medição foi guardada.")]
    [InlineData(MeasurementScreen.TooSoon, "nenhum ou poucos itens novos desde 10/12/2026; a medição anterior continua valendo.")]
    [InlineData("zqx", null)]
    public async Task WhatBecameOfTheRequestIsSaid(string result, string? said)
    {
        var page = await ScreenPattern.DocumentAsync(typeof(MeasurementScreen), new Dictionary<string, object?> { [nameof(MeasurementScreen.View)] = Whole, [nameof(MeasurementScreen.Result)] = result });

        var notices = page.QuerySelectorAll(".notice");
        Assert.Equal(said is null ? 0 : 1, notices.Length);
        Assert.All(notices, notice => Assert.Contains(said!, notice.TextContent, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(40, "Você mediu há 20 segundos. Tente de novo em 40 segundos.")]
    [InlineData(1, "Você mediu há 59 segundos. Tente de novo em 1 segundo.")]
    [InlineData(59, "Você mediu há 1 segundo. Tente de novo em 59 segundos.")]
    [InlineData(60, "Você mediu agora. Tente de novo em 60 segundos.")]
    public async Task RequestThatCameTooSoonSaysHowLongToWaitMeasuredOrNot(int wait, string said)
    {
        foreach (var view in new[] { Whole, new MeasurementView(Campaign, [], Reliable) })
        {
            var page = await ScreenPattern.DocumentAsync(typeof(MeasurementScreen), new Dictionary<string, object?> { [nameof(MeasurementScreen.View)] = view, [nameof(MeasurementScreen.Wait)] = wait });

            var notice = Assert.Single(page.QuerySelectorAll(".notice"));
            Assert.EndsWith($"{said} O pedido anterior conta mesmo se a página dele não chegou a abrir.", notice.TextContent.TrimEnd(), StringComparison.Ordinal);
            Assert.Equal("status", notice.GetAttribute("role"));
            Assert.NotNull(page.QuerySelector("button#medir"));
        }
    }

    [Fact]
    public async Task CampaignNeverMeasuredOffersToMeasureAndTheOneBefore()
    {
        var page = await PageAsync(typeof(MeasurementScreen), new MeasurementView(Campaign, [], Reliable) { Before = Campaign with { Id = 11, Number = 1 } });

        Assert.Contains("Nenhuma medição ainda.", page.Body!.TextContent, StringComparison.Ordinal);
        Assert.Equal("12", page.QuerySelector($"input[name={MeasurementScreen.CampaignField}]")!.GetAttribute("value"));
        Assert.NotNull(page.QuerySelector("button#medir"));
        Assert.Equal([ScreenPaths.MeasurementOf(11)], page.QuerySelectorAll(".actions a").Select(link => link.GetAttribute("href")));
    }

    [Theory]
    [InlineData(214, true)]
    [InlineData(null, false)]
    public async Task CampaignNeverMeasuredTellsTheCountTheProgressTells(int? told, bool said)
    {
        var page = await PageAsync(typeof(MeasurementScreen), new MeasurementView(Campaign, [], Reliable) { ReadTwice = told });

        var text = page.Body!.TextContent;
        Assert.Contains("Nenhuma medição ainda.", text, StringComparison.Ordinal);
        Assert.Equal(said, text.Contains("Pelo andamento, a campanha 2 tem 214 itens com mais de uma leitura.", StringComparison.Ordinal));
        Assert.Equal(said, text.Contains("Pelo andamento", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DomainWithNoCampaignHasNothingToMeasure()
    {
        var page = await ScreenPattern.DocumentAsync(typeof(MeasurementScreen), new Dictionary<string, object?>());

        Assert.Contains("Nenhuma campanha neste domínio.", page.Body!.TextContent, StringComparison.Ordinal);
        Assert.Null(page.QuerySelector("form"));
    }

    [Theory]
    [InlineData(true, "Os valores são os mesmos", false)]
    [InlineData(false, "Os valores são os mesmos", true)]
    public async Task AcceptedSuggestionsAreTakenApartOnlyWhereTheyWereOffered(bool offered, string same, bool said)
    {
        var page = await PageAsync(typeof(MeasurementScreen), Of(Campaign with { Suggestion = offered }, Items(1, 40, A, A)));

        Assert.Equal(said, page.Body!.TextContent.Contains(same, StringComparison.Ordinal));
        Assert.Equal(offered ? 3 : 0, RowsOf(page, "sem-as-aceitas").Count);
    }

    [Fact]
    public async Task CampaignsOfAnotherTaxonomyAreSaidNotToCompare()
    {
        var (same, other) = (Campaign with { Id = 11, Number = 1 }, Campaign with { Id = 11, Number = 1, TaxonomyVersion = "zqx-1", Suggestion = true });

        var compared = await PageAsync(typeof(MeasurementSeriesScreen), Whole with { Before = same });
        var apart = await PageAsync(typeof(MeasurementSeriesScreen), Whole with { Before = other });

        Assert.Null(compared.QuerySelector(".notice"));
        Assert.Contains(
            "as campanhas 1 e 2 não se comparam: a taxonomia era a versão zqx-1 e passou à zqx-2; a sugestão na tela mudou.",
            Assert.Single(apart.QuerySelectorAll(".notice")).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ScreensFollowThePattern()
    {
        MeasurementView[] views = [Whole, Whole with { Before = Campaign with { Id = 11, Number = 1, TaxonomyVersion = "zqx-1" }, Told = [Whole.Told[0] with { Diagnosed = false }] }];
        foreach (var (screen, view) in OfAResult.SelectMany(screen => views.Select(view => (screen, view))))
        {
            var page = await ScreenPattern.RenderAsync(screen, new Dictionary<string, object?> { ["View"] = view });

            ScreenPattern.HasNoLead(page);
            ScreenPattern.TitleHasAtMostFiveWords(page);
            ScreenPattern.NoticesSayOneSentence(page);
        }
    }

    private static Task<IHtmlDocument> PageAsync(Type screen, MeasurementView view) => ScreenPattern.DocumentAsync(screen, new Dictionary<string, object?> { ["View"] = view });

    private static List<IElement> RowsOf(IHtmlDocument page, string table) => [.. page.QuerySelectorAll($"[aria-labelledby='{table}-legenda'] tbody tr")];

    /// <summary>What each cell of the row says, without the signs that only repeat it.</summary>
    private static string[] Cells(IElement row) => [.. row.Children.Select(cell => Spaces().Replace(
        string.Concat(cell.GetDescendants().OfType<IText>().Where(text => text.ParentElement?.GetAttribute("aria-hidden") != "true").Select(text => text.Data)), " ").Trim())];

    [GeneratedRegex(@"^\d+ (item|itens)\b")]
    private static partial Regex Counted();

    [GeneratedRegex(@"\b(re|a)prov(ad|ou)|\bpiso\b", RegexOptions.IgnoreCase)]
    private static partial Regex Verdict();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
