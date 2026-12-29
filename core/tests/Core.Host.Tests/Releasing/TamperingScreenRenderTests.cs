using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.Custody.Tampering;

namespace Core.Host.Tests.Releasing;

/// <summary>What the pages of the record of a tampering and of the decision on it draw of each state.</summary>
public sealed class TamperingScreenRenderTests
{
    private static readonly PendingTampering Waiting = new(42, "ZQX-LAUDO/1", new DateTimeOffset(2026, 12, 1, 14, 30, 0, TimeSpan.Zero));

    [Fact]
    public async Task RecordAsksForTheDocumentAlone()
    {
        var page = await ShownAsync(ScreenPaths.Tampering);

        Assert.Equal(ScreenPaths.Tampering, page.QuerySelector("form")!.GetAttribute("action"));
        Assert.Equal([TamperingScreen.ProtocolField], page.QuerySelectorAll("form input").Select(field => field.GetAttribute("name")));
        Assert.Equal(ScreenPaths.Chain, page.QuerySelector("p > a")!.GetAttribute("href"));
    }

    [Fact]
    public async Task DecisionTellsTheDocumentThatConcludedItAndCarriesTheEventRead()
    {
        var page = await ShownAsync(ScreenPaths.TamperingDecision, Waiting);

        Assert.Equal(ScreenPaths.TamperingDecision, page.QuerySelector("form")!.GetAttribute("action"));
        Assert.Contains("ZQX-LAUDO/1", page.QuerySelector("dl")!.TextContent, StringComparison.Ordinal);
        Assert.Equal("42", page.QuerySelector($"[name={TamperingScreen.SeenField}]")!.GetAttribute("value"));
        Assert.Equal("", page.QuerySelector<IHtmlInputElement>($"[name={TamperingScreen.ProtocolField}]")!.Value);
        Assert.Equal(ScreenPaths.Releases, page.QuerySelector("p > a")!.GetAttribute("href"));
    }

    [Theory]
    [InlineData(false, "Nenhuma adulteração espera a decisão deste domínio.")]
    [InlineData(true, "este domínio voltou a exportar.")]
    public async Task DecisionWithNothingWaitingAsksForNothing(bool isDone, string said)
    {
        var page = await ShownAsync(ScreenPaths.TamperingDecision, isDone: isDone);

        Assert.Null(page.QuerySelector("form"));
        Assert.Contains(said, page.Body!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RecordMadeIsSaidAndNotAskedAgain()
    {
        var page = await ShownAsync(ScreenPaths.Tampering, isDone: true);

        Assert.Null(page.QuerySelector("form"));
        Assert.Contains("Nenhum domínio exporta até a Curadoria dele decidir.", page.QuerySelector("[role=status]")!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TamperingRecordedAgainAfterTheDecisionIsAskedInsteadOfTheNoticeOfTheOther()
    {
        var page = await ShownAsync(ScreenPaths.TamperingDecision, Waiting, isDone: true);

        Assert.NotNull(page.QuerySelector("form"));
        Assert.DoesNotContain("voltou a exportar", page.Body!.TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(TamperingOutcome.SamePerson, "Outra pessoa da Curadoria deste domínio decide.")]
    [InlineData(TamperingOutcome.Newer, "outra adulteração foi registrada depois da que você leu.")]
    [InlineData(TamperingOutcome.AlreadyRecorded, "já está registrada com este protocolo")]
    [InlineData(TamperingOutcome.NotRecorded, "restaure antes a cópia boa")]
    public async Task RefusalIsSaidAndTheDocumentGivenBack(TamperingOutcome outcome, string said)
    {
        var page = await ShownAsync(ScreenPaths.TamperingDecision, Waiting, outcome, "ZQX-DECISAO/1");

        Assert.Contains(said, Assert.Single(page.QuerySelectorAll("form [role=alert]")).TextContent, StringComparison.Ordinal);
        Assert.Equal("ZQX-DECISAO/1", page.QuerySelector<IHtmlInputElement>($"[name={TamperingScreen.ProtocolField}]")!.Value);
    }

    [Fact]
    public async Task DocumentThatIsNotAProtocolIsSaidAtTheField()
    {
        var page = await ShownAsync(ScreenPaths.Tampering, outcome: TamperingOutcome.NotADocument, document: "zqx com espaços");
        var field = page.QuerySelector<IHtmlInputElement>($"[name={TamperingScreen.ProtocolField}]")!;

        Assert.Equal(("true", "zqx com espaços"), (field.GetAttribute("aria-invalid"), field.Value));
    }

    [Theory]
    [InlineData(ScreenPaths.Tampering)]
    [InlineData(ScreenPaths.TamperingDecision)]
    public async Task EachPageKeepsThePatternOfTheScreens(string address)
    {
        var page = (await ShownAsync(address, address == ScreenPaths.Tampering ? null : Waiting)).Body!.InnerHtml;

        ScreenPattern.TitleHasAtMostFiveWords(page);
        ScreenPattern.SentencesAreShort(page);
        Assert.Equal(0, ScreenPattern.Panels(page));
    }

    private static Task<IHtmlDocument> ShownAsync(
        string address, PendingTampering? pending = null, TamperingOutcome? outcome = null, string? document = null, bool isDone = false) =>
        ScreenPattern.DocumentAsync(typeof(TamperingScreen), new Dictionary<string, object?>
        {
            [nameof(TamperingScreen.Address)] = address,
            [nameof(TamperingScreen.Pending)] = pending,
            [nameof(TamperingScreen.Outcome)] = outcome,
            [nameof(TamperingScreen.Protocol)] = document,
            [nameof(TamperingScreen.IsDone)] = isDone
        });
}
