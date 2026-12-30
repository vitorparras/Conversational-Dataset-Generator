using AngleSharp.Html.Dom;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Ingestion.Pseudonymizing;
using Core.Persistence.Content.Reporting;

namespace Core.Host.Tests;

/// <summary>The page that asks before a span is replaced, as the server renders it: what it says with one report and with several, and that it shows no text until it is asked.</summary>
public sealed class ReportConfirmationScreenTests
{
    // The emoji is one code point and two UTF-16 units, so the limits hold only when they are read in code points.
    private const string Text = "zqx 😀 alvo fim";

    private static readonly PersonalDataReport Report = new(7, 11, 6, 10, ReportMotive.Context, DateTimeOffset.UnixEpoch, ReportState.Open) { SameText = true };

    private static readonly PersonalDataReport OfTheSameSpan = Report with { Id = 8, Motive = ReportMotive.Name };

    private static readonly PersonalDataReport OfAnotherSpan = Report with { Id = 9, Start = 11, End = 14 };

    [Fact]
    public async Task OneReportIsAskedWithItsSpanAndTheThreeMarkers()
    {
        var page = await AskedAsync(new OpenItemReports([Report], 3));

        Assert.Equal(ReportConfirmationScreen.Title, page.QuerySelector("h1")!.TextContent);
        Assert.Equal("Relato 7 · Item 11 · não se desfaz", page.QuerySelector("p.status")!.TextContent);
        Assert.Equal("alvo", Assert.Single(page.QuerySelectorAll("mark")).TextContent);
        Assert.Contains("3 anotações de trecho ficam desatualizadas", page.Body!.TextContent, StringComparison.Ordinal);
        Assert.Equal(["pessoa", "lugar", "organizacao"], ChoicesOf(page, 1));
        Assert.Equal("7", Assert.IsAssignableFrom<IHtmlInputElement>(page.QuerySelector($"input[name={ReportConfirmationScreen.ReportsKey}]")).Value);
        Assert.Contains("button--danger", page.GetElementById("substituir")!.ClassList);
    }

    [Fact]
    public async Task SpanThatTouchesAnAddressIsShownWithTheWholeAddress()
    {
        var values = Values(new OpenItemReports([Report], 0), ReportConfirmationScreen.Problem.None);
        values[nameof(ReportConfirmationScreen.Text)] = "zq 😀 zqx@exemplo_zqx.invalid fim";

        var page = await ScreenPattern.DocumentAsync(typeof(ReportConfirmationScreen), values);

        Assert.Equal("zqx@exemplo_zqx.invalid", Assert.Single(page.QuerySelectorAll("mark")).TextContent);
    }

    [Fact]
    public async Task EachSpanOfTheItemIsAskedOnceWithTheRejectionAmongTheChoices()
    {
        var page = await AskedAsync(new OpenItemReports([Report, OfTheSameSpan, OfAnotherSpan], 1));

        Assert.Equal("Relatos 7, 8, 9 · Item 11 · não se desfaz", page.QuerySelector("p.status")!.TextContent);
        Assert.Equal(["alvo", "fim"], page.QuerySelectorAll("mark").Select(mark => mark.TextContent));
        Assert.Equal("7,8;9", Assert.IsAssignableFrom<IHtmlInputElement>(page.QuerySelector($"input[name={ReportConfirmationScreen.ReportsKey}]")).Value);
        Assert.Equal(["", "pessoa", "lugar", "organizacao", ReportConfirmationScreen.RejectedChoice], ChoicesOf(page, 1));
        Assert.Equal(ChoicesOf(page, 1), ChoicesOf(page, 2));
        Assert.Contains("Entra no lugar do trecho 1", LabelOf(page, 1), StringComparison.Ordinal);
        Assert.Contains("Entra no lugar do trecho 2", LabelOf(page, 2), StringComparison.Ordinal);
        Assert.Contains("1 anotação de trecho fica desatualizada se algum trecho for substituído", page.Body!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SpanReportedTwiceIsAskedOnceAndCanBeRejected()
    {
        var page = await AskedAsync(new OpenItemReports([Report, OfTheSameSpan], 1));

        Assert.Equal(ReportConfirmationScreen.Title, page.QuerySelector("h1")!.TextContent);
        Assert.Equal("alvo", Assert.Single(page.QuerySelectorAll("mark")).TextContent);
        Assert.Equal(["", "pessoa", "lugar", "organizacao", ReportConfirmationScreen.RejectedChoice], ChoicesOf(page, 1));
        Assert.Contains($"Relato 7: {ReportMotives.CaptionOf(ReportMotive.Context)}.", page.Body!.TextContent, StringComparison.Ordinal);
        Assert.Contains($"Relato 8: {ReportMotives.CaptionOf(ReportMotive.Name)}.", page.Body.TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheFormCarriesTheDomainOfItsPage(bool opened)
    {
        var page = await ScreenPattern.DocumentAsync(typeof(ScreenFrame), new Dictionary<string, object?>
        {
            [nameof(ScreenFrame.Title)] = ReportConfirmationScreen.Title,
            [nameof(ScreenFrame.Screen)] = typeof(ReportConfirmationScreen),
            [nameof(ScreenFrame.ScreenParameters)] = Values(opened ? new OpenItemReports([Report], 0) : null, ReportConfirmationScreen.Problem.None),
            [nameof(ScreenFrame.Active)] = "zqx-dominio",
        });

        var field = page.QuerySelector($"form[action='{ScreenPaths.ReportConfirmationOf(Report.Id)}'] input[name='{ActiveDomain.Field}']");

        Assert.Equal("zqx-dominio", Assert.IsAssignableFrom<IHtmlInputElement>(field).Value);
    }

    [Fact]
    public async Task SpanWithNoChoiceIsPointedAndTheOthersKeepTheirs()
    {
        var page = await AskedAsync(
            new OpenItemReports([Report, OfAnotherSpan], 0), ReportConfirmationScreen.Problem.Unchosen, new Dictionary<string, string>(StringComparer.Ordinal) { ["7"] = "lugar" });

        Assert.Equal("lugar", Assert.IsAssignableFrom<IHtmlSelectElement>(page.GetElementById(ReportConfirmationScreen.MarkerKeyOf(1))).Value);
        Assert.Equal(ReportConfirmationScreen.UnchosenNote, Assert.Single(page.QuerySelectorAll("[role=alert]")).TextContent);
        Assert.Equal("true", page.GetElementById(ReportConfirmationScreen.MarkerKeyOf(2))!.GetAttribute("aria-invalid"));
        Assert.Contains("Nenhuma anotação de trecho fica desatualizada", page.Body!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PageNotOpenedOffersTheSpanAndNoReplacement()
    {
        var page = await AskedAsync(open: null);

        Assert.Empty(page.QuerySelectorAll("mark"));
        Assert.Null(page.GetElementById("substituir"));
        Assert.Equal("4", Assert.IsAssignableFrom<IHtmlInputElement>(page.QuerySelector($"input[name={ItemScreen.SeenKey}]")).Value);
    }

    [Fact]
    public async Task OwnReportAmongThoseOfTheItemLeavesTheDecisionToSomeoneElse()
    {
        var page = await AskedAsync(null, ReportConfirmationScreen.Problem.OwnReport);

        Assert.Contains(ReportConfirmationScreen.OwnReportNote, page.Body!.TextContent, StringComparison.Ordinal);
        Assert.Contains("segunda pessoa da Curadoria", ReportConfirmationScreen.OwnReportNote, StringComparison.Ordinal);
        Assert.Null(page.GetElementById("substituir"));
        Assert.Empty(page.QuerySelectorAll("mark"));
    }

    [Theory]
    [InlineData("pessoa", MarkerKind.Person)]
    [InlineData("lugar", MarkerKind.Place)]
    [InlineData("organizacao", MarkerKind.Organization)]
    [InlineData(ReportConfirmationScreen.RejectedChoice, null)]
    [InlineData("zqx", null)]
    public void ChoiceNamesTheKindOfItsMarker(string choice, MarkerKind? kind) => Assert.Equal(kind, ReportConfirmationScreen.KindOf(choice));

    [Fact]
    public async Task EveryFormOfThePageFollowsThePattern()
    {
        foreach (var said in Enum.GetValues<ReportConfirmationScreen.Problem>())
        {
            var page = await ScreenPattern.RenderAsync(typeof(ReportConfirmationScreen), Values(new OpenItemReports([Report, OfAnotherSpan], 2), said));

            ScreenPattern.HasNoLead(page);
            ScreenPattern.TitleHasAtMostFiveWords(page);
            ScreenPattern.NoticesSayOneSentence(page);
        }
    }

    private static string LabelOf(IHtmlDocument page, int position) =>
        Assert.Single(page.QuerySelectorAll($"label[for={ReportConfirmationScreen.MarkerKeyOf(position)}]")).TextContent;

    private static IEnumerable<string> ChoicesOf(IHtmlDocument page, int position) =>
        Assert.IsAssignableFrom<IHtmlSelectElement>(page.GetElementById(ReportConfirmationScreen.MarkerKeyOf(position))).Options.Select(option => option.Value);

    private static Task<IHtmlDocument> AskedAsync(
        OpenItemReports? open, ReportConfirmationScreen.Problem said = ReportConfirmationScreen.Problem.None, IReadOnlyDictionary<string, string>? chosen = null) =>
        ScreenPattern.DocumentAsync(typeof(ReportConfirmationScreen), Values(open, said, chosen));

    private static Dictionary<string, object?> Values(OpenItemReports? open, ReportConfirmationScreen.Problem said, IReadOnlyDictionary<string, string>? chosen = null) => new()
    {
        [nameof(ReportConfirmationScreen.Report)] = Report,
        [nameof(ReportConfirmationScreen.Text)] = open is null ? null : Text,
        [nameof(ReportConfirmationScreen.Open)] = open ?? new OpenItemReports([], 0),
        [nameof(ReportConfirmationScreen.Chosen)] = chosen ?? new Dictionary<string, string>(StringComparer.Ordinal),
        [nameof(ReportConfirmationScreen.Readings)] = 4L,
        [nameof(ReportConfirmationScreen.Said)] = said,
    };
}
