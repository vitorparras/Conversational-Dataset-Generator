using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.Content.Glossary;

namespace Core.Host.Tests.Annotation;

/// <summary>The form of an entry of the glossary rendered as the server renders it, before any route: what a refusal says and keeps when nothing of the domain was read.</summary>
public sealed class GlossaryEntryScreenTests
{
    [Theory]
    [InlineData(GlossaryEntryScreen.Problem.NotRecorded, "o verbete não pôde ser gravado", true)]
    [InlineData(GlossaryEntryScreen.Problem.NotCuration, "você já não é da Curadoria do acervo neste domínio", false)]
    public async Task RefusalWithNothingReadSaysWhyAndKeepsTheChoicesByTheirNumbers(GlossaryEntryScreen.Problem refused, string said, bool listsTheDoubts)
    {
        var page = await ScreenPattern.DocumentAsync(typeof(GlossaryEntryScreen), new Dictionary<string, object?>
        {
            [nameof(GlossaryEntryScreen.Draft)] = new GlossaryDraft("zqx-termo", null, null, null) { Replaces = 7 },
            [nameof(GlossaryEntryScreen.Refused)] = refused,
            [nameof(GlossaryEntryScreen.InForce)] = Array.Empty<GlossaryEntry>(),
            [nameof(GlossaryEntryScreen.Doubts)] = new DoubtList.View(Open: null, Asked: 4),
        });

        Assert.Contains(said, page.QuerySelector("[role='alert']")?.TextContent, StringComparison.Ordinal);
        Assert.Equal("zqx-termo", page.QuerySelector($"#{GlossaryEntryScreen.TermField}")?.GetAttribute("value"));
        Assert.Equal("Verbete 7", page.QuerySelector("option[value='7'][selected]")?.TextContent);
        Assert.Equal("4", page.QuerySelector($"input[name='{DoubtList.DoubtKey}']")?.GetAttribute("value"));
        Assert.Equal(listsTheDoubts, page.QuerySelector("#duvidas-titulo") is not null);
    }

    [Fact]
    public async Task EntryAlreadyInForceSaysNothingWasWrittenAgain()
    {
        var page = await ScreenPattern.DocumentAsync(typeof(GlossaryEntryScreen), new Dictionary<string, object?>
        {
            [nameof(GlossaryEntryScreen.Draft)] = new GlossaryDraft(null, null, null, null),
            [nameof(GlossaryEntryScreen.Refused)] = GlossaryEntryScreen.Problem.None,
            [nameof(GlossaryEntryScreen.InForce)] = Array.Empty<GlossaryEntry>(),
            [nameof(GlossaryEntryScreen.Doubts)] = new DoubtList.View([], Asked: null),
            [nameof(GlossaryEntryScreen.AlreadyRecorded)] = true,
        });

        var notice = Assert.Single(page.QuerySelectorAll(".notice"));
        Assert.Equal("status", notice.GetAttribute("role"));
        Assert.Contains(GlossaryEntryScreen.AlreadyInForce, notice.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EntryRecordedIsSaidToHoldOnlyAfterItsCheckAndLeadsToWhereItIsFollowed()
    {
        var page = await ScreenPattern.DocumentAsync(typeof(GlossaryEntryScreen), new Dictionary<string, object?>
        {
            [nameof(GlossaryEntryScreen.Draft)] = new GlossaryDraft(null, null, null, null),
            [nameof(GlossaryEntryScreen.Refused)] = GlossaryEntryScreen.Problem.None,
            [nameof(GlossaryEntryScreen.InForce)] = Array.Empty<GlossaryEntry>(),
            [nameof(GlossaryEntryScreen.Recorded)] = true,
        });

        var notice = Assert.Single(page.QuerySelectorAll(".notice"));
        Assert.Equal("status", notice.GetAttribute("role"));
        Assert.Contains(GlossaryEntryScreen.RecordedSaid, notice.TextContent, StringComparison.Ordinal);
        Assert.Equal(ScreenPaths.Codebook, notice.QuerySelector("a")?.GetAttribute("href"));
    }

    [Fact]
    public async Task EntryRefusedOpensTheFormByItsNameWithItsTextsAndTheExampleToWrite()
    {
        var page = await ScreenPattern.DocumentAsync(typeof(GlossaryEntryScreen), new Dictionary<string, object?>
        {
            [nameof(GlossaryEntryScreen.Draft)] = new GlossaryDraft("zqx-termo", "zqx-sentido", "zqx-contexto", string.Empty),
            [nameof(GlossaryEntryScreen.Refused)] = GlossaryEntryScreen.Problem.ExampleInTheMaterial,
            [nameof(GlossaryEntryScreen.InForce)] = Array.Empty<GlossaryEntry>(),
            [nameof(GlossaryEntryScreen.Exchanged)] = true,
        });

        Assert.Equal(GlossaryCheckMark.Exchange, page.QuerySelector("h1")?.TextContent);
        Assert.Equal("zqx-sentido", page.QuerySelector($"#{GlossaryEntryScreen.MeaningField}")?.TextContent.Trim());
        Assert.Contains("ocorre no material", page.QuerySelector($"#{GlossaryEntryScreen.ExampleField}-erro")?.TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(GlossaryEntryScreen.Problem.None, 4, "status", GlossaryEntryScreen.DoubtClosed, null)]
    [InlineData(GlossaryEntryScreen.Problem.DoubtNotOpen, 4, "alert", GlossaryEntryScreen.DoubtNotOpen, null)]
    [InlineData(GlossaryEntryScreen.Problem.DoubtNotOpen, 5, "alert", GlossaryEntryScreen.DoubtNotOpen, "5")]
    public async Task FormOfADoubtNotOpenAnyMoreSaysSoOnceAndIsSentAgainWithoutIt(
        GlossaryEntryScreen.Problem refused, long asked, string role, string said, string? sentAgain)
    {
        var page = await ScreenPattern.DocumentAsync(typeof(GlossaryEntryScreen), new Dictionary<string, object?>
        {
            [nameof(GlossaryEntryScreen.Draft)] = new GlossaryDraft("zqx-termo", "zqx-sentido", "zqx-contexto", "zqx-exemplo"),
            [nameof(GlossaryEntryScreen.Refused)] = refused,
            [nameof(GlossaryEntryScreen.InForce)] = Array.Empty<GlossaryEntry>(),
            [nameof(GlossaryEntryScreen.Doubts)] = new DoubtList.View([new GlossaryDoubt("zqx-aberta", [new(5, 7, DateTimeOffset.UnixEpoch)])], asked),
        });

        var notice = Assert.Single(page.QuerySelectorAll(".notice"));
        Assert.Equal(role, notice.GetAttribute("role"));
        Assert.Contains(said, notice.TextContent, StringComparison.Ordinal);
        Assert.Equal("zqx-sentido", page.QuerySelector($"#{GlossaryEntryScreen.MeaningField}")?.TextContent.Trim());
        Assert.Equal(sentAgain, page.QuerySelector($"input[name='{DoubtList.DoubtKey}']")?.GetAttribute("value"));
    }
}
