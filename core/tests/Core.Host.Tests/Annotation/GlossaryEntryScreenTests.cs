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
}
