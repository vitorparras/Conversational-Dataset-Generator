using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.Content.Rerun;

namespace Core.Host.Tests;

/// <summary>The situation of the rerun in the pattern of decision 0058 (issue 884): no explaining paragraph, the open rerun as a mark and not a notice, and the button in front of the table.</summary>
public sealed class RerunScreenPatternTests
{
    private const string Current = "zqx-v2";

    [Theory]
    [InlineData(Current, "Reexecução aberta para a versão em uso")]
    [InlineData("zqx-v1", "Reexecução aberta para outra versão")]
    public async Task TheSituationSaysTheOpenRerunAsAMarkAndPutsTheButtonBeforeTheTable(string open, string mark)
    {
        var page = await ScreenPattern.RenderAsync(typeof(RerunScreen), new Dictionary<string, object?>
        {
            ["Domain"] = "zqx-dominio",
            ["Current"] = Current,
            ["Situation"] = new RerunSituation([new VersionItems("zqx-v1", 4, 0), new VersionItems(Current, 3, 1)], 9, open, Outside: 1),
        });

        ScreenPattern.TitleHasAtMostFiveWords(page);
        ScreenPattern.HasNoLead(page);
        Assert.Equal($"{mark} Acompanhar a reexecução", ScreenPattern.StatusOf(page));
        Assert.Contains($"href=\"{ScreenPaths.RerunProgressOf(9)}\"", page, StringComparison.Ordinal);
        Assert.DoesNotContain("class=\"notice", page, StringComparison.Ordinal);
        var button = page.IndexOf("id=\"reexecutar\" class=\"button button--primary\"", StringComparison.Ordinal);
        Assert.InRange(button, 0, page.IndexOf("<section", StringComparison.Ordinal));
        ScreenPattern.IsFolded(page, "O texto bruto nunca muda; só o sanitizado é trocado.");
        ScreenPattern.SentencesAreShort(page);
    }
}
