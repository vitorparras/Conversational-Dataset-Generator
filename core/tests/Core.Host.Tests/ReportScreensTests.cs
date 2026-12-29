using AngleSharp.Html.Dom;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Reporting;

namespace Core.Host.Tests;

/// <summary>The queue of the reports as the server renders it, before any route: what the list, the detail and the confirmation say in each state, with no span outside the text opened.</summary>
public sealed class ReportScreensTests
{
    // The span starts after a character of two UTF-16 units, so its limits hold only when they are read in code points.
    private const string Text = "zqx 😀 alvo fim";

    private static readonly PersonalDataReport Open = new(7, 11, 6, 10, ReportMotive.Context, DateTimeOffset.UnixEpoch, ReportState.Open) { SameText = true };

    private static readonly PersonalDataReport Closed = Open with { State = ReportState.Rejected, DecidedBy = "zqx-curadora", DecidedAt = DateTimeOffset.UnixEpoch.AddDays(1) };

    [Fact]
    public async Task ListShowsTheReportsTheCountsAndNoSpan()
    {
        var page = await ListAsync(ReportState.Open, [Open]);

        Assert.Equal("1 aberto, 2 confirmados, 0 rejeitados", page.QuerySelector("p.status")!.TextContent);
        var row = Assert.Single(ScreenPattern.RowsOf(page));
        Assert.Equal(["Relato 7", "Item 11", "Identifica pelo contexto"], row[..3]);
        Assert.Contains("Aberto", row[4], StringComparison.Ordinal);
        Assert.Equal(ScreenPaths.ReportOf(7), page.QuerySelector("tbody th a")!.GetAttribute("href"));
    }

    [Theory]
    [InlineData(ReportState.Open, "Nenhum relato a decidir.")]
    [InlineData(ReportState.Confirmed, "Nenhum relato confirmado.")]
    [InlineData(ReportState.Rejected, "Nenhum relato rejeitado.")]
    public async Task EmptyListSaysWhichStateHasNone(ReportState state, string said)
    {
        var page = await ListAsync(state, []);

        Assert.Contains(said, page.Body!.TextContent, StringComparison.Ordinal);
        Assert.Equal(state != ReportState.Open, page.GetElementById("filtro")!.HasAttribute("open"));
    }

    [Theory]
    [InlineData(null, ReportState.Open)]
    [InlineData("zqx", ReportState.Open)]
    [InlineData("aberto", ReportState.Open)]
    [InlineData("confirmado", ReportState.Confirmed)]
    [InlineData("rejeitado", ReportState.Rejected)]
    public void AddressThatNamesNoStateAsksForTheOpenOnes(string? key, ReportState state) => Assert.Equal(state, ReportsScreen.StateOf(key));

    [Fact]
    public async Task DetailNotOpenedOffersTheSpanAndNoDecision()
    {
        var page = await DetailAsync(Open);

        Assert.NotNull(page.GetElementById("abrir-trecho"));
        Assert.Null(page.GetElementById("rejeitar"));
        Assert.Equal("4", Assert.IsAssignableFrom<IHtmlInputElement>(page.QuerySelector($"input[name={ItemScreen.SeenKey}]")).Value);
    }

    [Fact]
    public async Task SpanOpenedIsMarkedInItsTextAndTheRejectionIsOffered()
    {
        var page = await DetailAsync(Open, Text);

        Assert.Equal("alvo", Assert.Single(page.QuerySelectorAll("mark")).TextContent);
        Assert.Equal(Text, page.QuerySelector("blockquote")!.TextContent);
        Assert.Equal(ScreenPaths.ReportRejectionOf(7), page.GetElementById("rejeitar")!.GetAttribute("href"));
    }

    [Fact]
    public async Task SpanOpenedOffersTheConfirmationFromTheReadingJustMade()
    {
        var page = await DetailAsync(Open, Text);

        var form = Assert.IsAssignableFrom<IHtmlFormElement>(page.GetElementById("confirmacao"));
        Assert.Equal(("post", ScreenPaths.ReportConfirmationOf(7)), (form.Method, form.GetAttribute("action")));
        Assert.Equal("5", Assert.IsAssignableFrom<IHtmlInputElement>(form.QuerySelector($"input[name={ItemScreen.SeenKey}]")).Value);
        Assert.Equal("confirmacao", page.GetElementById("confirmar")!.GetAttribute("form"));
    }

    [Fact]
    public async Task ConfirmedListCountsTheCasesByMotive()
    {
        var motives = new Dictionary<ReportMotive, long> { [ReportMotive.Context] = 3, [ReportMotive.Name] = 1 };
        var page = await ScreenPattern.DocumentAsync(typeof(ReportsScreen), new Dictionary<string, object?>(Listed(ReportState.Confirmed, [])) { [nameof(ReportsScreen.Motives)] = motives });

        var rows = page.QuerySelectorAll("[aria-labelledby=relatos-motivos-tabela-legenda] tbody tr").Select(row => string.Join('|', row.Children.Select(cell => cell.TextContent)));
        Assert.Equal(["Nome ou apelido|1", "Identifica pelo contexto|3"], rows);
    }

    [Fact]
    public async Task TextChangedSinceTheReportIsShownWithNoMark()
    {
        var page = await DetailAsync(Open with { SameText = false }, Text);

        Assert.Null(page.GetElementById("confirmar"));
        Assert.Empty(page.QuerySelectorAll("mark"));
        Assert.Contains(ReportScreen.ChangedNote, page.Body!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReportDecidedSaysWhoAndOffersNoDecision()
    {
        var page = await DetailAsync(Closed, Text);

        Assert.Null(page.GetElementById("confirmar"));
        Assert.Null(page.GetElementById("rejeitar"));
        Assert.Contains("zqx-curadora", page.QuerySelector("[aria-labelledby=relato-fatos-titulo]")!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ItemEmptiedOpensNoTextAndLeavesTheRejection()
    {
        var page = await DetailAsync(Open, emptied: true);

        Assert.Null(page.GetElementById("abrir-trecho"));
        Assert.Null(page.GetElementById("confirmar"));
        Assert.NotNull(page.GetElementById("rejeitar"));
        Assert.Contains(ItemScreen.NoText, page.Body!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OwnReportSaysWhyItIsNotDecidedAndOffersNoDecision()
    {
        var page = await ScreenPattern.DocumentAsync(typeof(ReportScreen), Own());

        Assert.Contains(ReportScreen.OwnNote, page.Body!.TextContent, StringComparison.Ordinal);
        Assert.Contains("falta uma segunda pessoa da Curadoria", ReportScreen.OwnNote, StringComparison.Ordinal);
        Assert.Null(page.GetElementById("confirmar"));
        Assert.Null(page.GetElementById("rejeitar"));
        Assert.DoesNotContain(ReportScreen.OwnNote, (await DetailAsync(Open, Text)).Body!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReportJustMadeIsToldInTheList()
    {
        var page = await ScreenPattern.DocumentAsync(typeof(ReportsScreen), JustMade());

        Assert.Contains(ReportsScreen.ReportedNote, page.Body!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain(ReportsScreen.ReportedNote, (await ListAsync(ReportState.Open, [Open])).Body!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RejectionIsAFormOfItsOwnThatSaysWhenItWasNotRecorded()
    {
        var asked = await RejectionAsync(notRecorded: false);
        var refused = await RejectionAsync(notRecorded: true);

        var form = Assert.IsAssignableFrom<IHtmlFormElement>(Assert.Single(asked.QuerySelectorAll("form")));
        Assert.Equal(("post", ScreenPaths.ReportRejectionOf(7)), (form.Method, form.GetAttribute("action")));
        Assert.NotNull(asked.GetElementById(form.GetAttribute("data-wait")!));
        Assert.DoesNotContain(ReportRejectionScreen.NotRecordedNote, asked.Body!.TextContent, StringComparison.Ordinal);
        Assert.Contains(ReportRejectionScreen.NotRecordedNote, refused.Body!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ScreensFollowThePattern()
    {
        string[] pages =
        [
            await ScreenPattern.RenderAsync(typeof(ReportsScreen), Listed(ReportState.Open, [Open])),
            await ScreenPattern.RenderAsync(typeof(ReportsScreen), JustMade()),
            await ScreenPattern.RenderAsync(typeof(ReportScreen), Own()),
            await ScreenPattern.RenderAsync(typeof(ReportScreen), Detailed(Closed, Text, emptied: false)),
            await ScreenPattern.RenderAsync(typeof(ReportRejectionScreen), new Dictionary<string, object?> { [nameof(ReportRejectionScreen.Report)] = Open }),
        ];

        Assert.All(pages, page =>
        {
            ScreenPattern.HasNoLead(page);
            ScreenPattern.TitleHasAtMostFiveWords(page);
            ScreenPattern.NoticesSayOneSentence(page);
        });
    }

    private static Task<IHtmlDocument> ListAsync(ReportState state, PersonalDataReport[] rows) => ScreenPattern.DocumentAsync(typeof(ReportsScreen), Listed(state, rows));

    private static Dictionary<string, object?> Listed(ReportState state, PersonalDataReport[] rows) => new()
    {
        [nameof(ReportsScreen.State)] = state,
        [nameof(ReportsScreen.Counts)] = new ReportCounts(1, 2, 0),
        [nameof(ReportsScreen.Rows)] = rows,
    };

    private static Dictionary<string, object?> JustMade() => new(Listed(ReportState.Open, [Open])) { [nameof(ReportsScreen.Reported)] = true };

    private static Dictionary<string, object?> Own() => new(Detailed(Open, Text, emptied: false)) { [nameof(ReportScreen.IsOwn)] = true };

    private static Task<IHtmlDocument> DetailAsync(PersonalDataReport report, string? text = null, bool emptied = false) =>
        ScreenPattern.DocumentAsync(typeof(ReportScreen), Detailed(report, text, emptied));

    private static Dictionary<string, object?> Detailed(PersonalDataReport report, string? text, bool emptied) => new()
    {
        [nameof(ReportScreen.Report)] = report,
        [nameof(ReportScreen.Batch)] = 3L,
        [nameof(ReportScreen.Readings)] = 4L,
        [nameof(ReportScreen.Emptied)] = emptied,
        [nameof(ReportScreen.Read)] = text is null ? null : new ContentReadResult { Outcome = ContentReadOutcome.Read, Text = text },
    };

    private static Task<IHtmlDocument> RejectionAsync(bool notRecorded) =>
        ScreenPattern.DocumentAsync(typeof(ReportRejectionScreen), new Dictionary<string, object?>
        {
            [nameof(ReportRejectionScreen.Report)] = Open,
            [nameof(ReportRejectionScreen.NotRecorded)] = notRecorded,
        });
}
