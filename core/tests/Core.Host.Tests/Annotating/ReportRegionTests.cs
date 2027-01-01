using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.Content;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Reporting;
using Microsoft.AspNetCore.Http;

namespace Core.Host.Tests.Annotating;

/// <summary>The report beside the annotation as the server renders it, before any route: the sentences it offers, the closed list of motives, and what each refusal says and where it puts the focus.</summary>
public sealed class ReportRegionTests
{
    // The second sentence starts after a character of two UTF-16 units, so its limits hold only when they are read in code points.
    private const string Text = "zqx 😀 um. zqx dois.";

    private static readonly AnnotationSupport[] Pieces = [new(7, 1, 0, 9, 3), new(7, 2, 10, 19, 3)];

    private static readonly Dictionary<long, ContentReadResult> Texts = new() { [7] = new() { Outcome = ContentReadOutcome.Read, Text = Text } };

    [Fact]
    public async Task EachSentenceIsABoxAndNothingComesMarked()
    {
        var page = await RegionAsync(new([], null, ReportRegion.Standing.Asked));

        var boxes = Boxes(page);
        Assert.Equal([("7:1", "Item 7 · zqx 😀 um."), ("7:2", "Item 7 · zqx dois.")], boxes.Select(box => (box.Value, box.ParentElement!.TextContent.Trim())));
        Assert.DoesNotContain(page.QuerySelectorAll<IHtmlInputElement>("input"), input => input.IsChecked);
        Assert.Empty(page.QuerySelectorAll("[role=alert], textarea, input[type=text]"));
    }

    [Fact]
    public async Task MotiveMissingKeepsTheMarksAndTakesTheFocusToTheMotive()
    {
        var page = await RegionAsync(new(["7:2"], null, ReportRegion.Standing.MotiveMissing));

        Assert.Equal("7:2", Assert.Single(Boxes(page), box => box.IsChecked).Value);
        Assert.Equal(ReportRegion.MotiveField, Assert.Single(page.QuerySelectorAll("[autofocus]")).GetAttribute("name"));
        Assert.Contains(ReportRegion.MotiveMissing, Assert.Single(page.QuerySelectorAll("[role=alert]")).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NothingMarkedKeepsTheMotiveAndTakesTheFocusToTheSentences()
    {
        var page = await RegionAsync(new([], "lugar", ReportRegion.Standing.NothingMarked));

        Assert.Equal("7:1", Assert.Single(page.QuerySelectorAll("[autofocus]")).GetAttribute("value"));
        Assert.Equal("lugar", Assert.Single(page.QuerySelectorAll<IHtmlInputElement>("input[type=radio]"), input => input.IsChecked).Value);
        Assert.Contains(ReportRegion.NothingMarked, Assert.Single(page.QuerySelectorAll("[role=alert]")).TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ReportRegion.Standing.Outdated, ReportRegion.Outdated)]
    [InlineData(ReportRegion.Standing.NotRecorded, ReportRegion.NotRecorded)]
    public async Task ReportNotRecordedSaysWhy(ReportRegion.Standing standing, string said) =>
        Assert.Contains(said, (await RegionAsync(new([], "nome", standing))).GetElementById("relato-formulario")!.TextContent, StringComparison.Ordinal);

    [Fact]
    public async Task BlockWithNoTextOffersNoForm()
    {
        var page = await RegionAsync(new([], null, ReportRegion.Standing.Asked), []);

        Assert.Null(page.GetElementById("relato-formulario"));
        Assert.Contains(ReportRegion.NothingToMark, page.Body!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void WholeTextIsOfferedOnlyWhereItIsASingleSentence()
    {
        var opened = new Dictionary<long, ContentReadResult>(Texts)
        {
            [8] = new() { Outcome = ContentReadOutcome.Read, Text = "zqx só" },
            [9] = new() { Outcome = ContentReadOutcome.Withheld },
        };

        var cut = MarkingReport.CutOf(new Dictionary<long, long?> { [7] = 3, [8] = 4, [9] = 5 }, opened);

        Assert.Equal([.. Pieces, new AnnotationSupport(8, 0, 0, 6, 4)], cut);
    }

    [Theory]
    [InlineData(ReportRegion.Standing.Asked, StatusCodes.Status200OK)]
    [InlineData(ReportRegion.Standing.NothingMarked, StatusCodes.Status400BadRequest)]
    [InlineData(ReportRegion.Standing.MotiveMissing, StatusCodes.Status400BadRequest)]
    [InlineData(ReportRegion.Standing.Outdated, StatusCodes.Status400BadRequest)]
    [InlineData(ReportRegion.Standing.NotRecorded, StatusCodes.Status503ServiceUnavailable)]
    public void EachStandingAnswersWithItsStatus(ReportRegion.Standing standing, int status) => Assert.Equal(status, MarkingReport.StatusOf(standing));

    [Theory]
    [InlineData("nome", ReportMotive.Name)]
    [InlineData("lugar", ReportMotive.Place)]
    [InlineData("contexto", ReportMotive.Context)]
    [InlineData("contato", ReportMotive.Contact)]
    [InlineData("credencial", ReportMotive.Credential)]
    [InlineData("outro", ReportMotive.Other)]
    [InlineData("Nome", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void OnlyTheValuesOfTheListAreMotives(string? sent, ReportMotive? motive) => Assert.Equal(motive, ReportMotives.Parse(sent));

    [Fact]
    public void EveryMotiveIsOfferedOnce() => Assert.Equal(Enum.GetValues<ReportMotive>().Cast<ReportMotive?>(), ReportMotives.Options.Select(option => ReportMotives.Parse(option.Value)));

    private static IEnumerable<IHtmlInputElement> Boxes(IHtmlDocument page) => page.QuerySelectorAll<IHtmlInputElement>($"input[type=checkbox][name={ReportRegion.PieceField}]");

    private static Task<IHtmlDocument> RegionAsync(ReportRegion.Given report, AnnotationSupport[]? pieces = null) =>
        ScreenPattern.DocumentAsync(typeof(ReportRegion), new Dictionary<string, object?>
        {
            [nameof(ReportRegion.Shown)] = new MaterialText.View(7, null, [], 1),
            [nameof(ReportRegion.Report)] = report,
            [nameof(ReportRegion.Pieces)] = pieces ?? Pieces,
            [nameof(ReportRegion.Texts)] = Texts,
        });
}
