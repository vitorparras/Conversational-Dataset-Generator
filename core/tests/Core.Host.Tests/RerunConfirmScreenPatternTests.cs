using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.Content.Rerun;

namespace Core.Host.Tests;

/// <summary>The confirmation of a rerun in the pattern of decision 0058 (issue 885): one line says what enters, the rules are folded, and each failure is one short sentence.</summary>
public sealed class RerunConfirmScreenPatternTests
{
    private const string Current = "zqx-v2";

    [Theory]
    [InlineData(RerunConfirmScreen.Problem.None, null)]
    [InlineData(RerunConfirmScreen.Problem.None, 9L)]
    [InlineData(RerunConfirmScreen.Problem.NotWritten, null)]
    [InlineData(RerunConfirmScreen.Problem.NotWritten, 9L)]
    public async Task TheConfirmationSaysWhatEntersInOneLineAndFoldsTheRules(RerunConfirmScreen.Problem shown, long? open)
    {
        var page = await ScreenPattern.RenderAsync(typeof(RerunConfirmScreen), new Dictionary<string, object?>
        {
            ["Domain"] = "zqx-dominio",
            ["Current"] = Current,
            ["Situation"] = new RerunSituation([new VersionItems("zqx-v1", 1, 0)], open, open is null ? null : Current, Outside: 1),
            ["Shown"] = shown,
        });

        ScreenPattern.TitleHasAtMostFiveWords(page);
        ScreenPattern.HasNoLead(page);
        Assert.Equal($"1 item de zqx-dominio entra na fila, pela versão {Current}.", ScreenPattern.StatusOf(page));
        ScreenPattern.NoticesSayOneSentence(page);
        ScreenPattern.SentencesAreShort(page);
        ScreenPattern.IsFolded(page, "Cada um volta a ser sanitizado a partir do texto bruto.");
        ScreenPattern.IsFolded(page, "Uma reexecução aberta para outra versão é encerrada como superada.");
        Assert.Equal(shown == RerunConfirmScreen.Problem.NotWritten && open is not null, page.Contains(">Acompanhar a reexecução aberta</a>", StringComparison.Ordinal));
    }

    [Fact]
    public async Task EachFailureOfTheConfirmationIsOneShortSentence()
    {
        ScreenPattern.SaysOneSentence(RerunConfirmScreen.NotWritten);
        ScreenPattern.SaysOneSentence(RerunConfirmScreen.NotWrittenWithOpen);
        ScreenPattern.HasShortSentences(RerunConfirmScreen.NotWritten);
        ScreenPattern.HasShortSentences(RerunConfirmScreen.NotWrittenWithOpen);

        var refused = await ScreenPattern.RenderAsync(typeof(RerunConfirmScreen), new Dictionary<string, object?>
        {
            ["Domain"] = "zqx-dominio",
            ["Current"] = Current,
            ["Situation"] = new RerunSituation([new VersionItems("zqx-v1", 2, 0)], 9, Current, Outside: 2),
            ["Shown"] = RerunConfirmScreen.Problem.NotWritten,
        });

        Assert.Contains($"{RerunConfirmScreen.NotWrittenWithOpen}</p>", refused, StringComparison.Ordinal);
        Assert.Contains($"<a href=\"{ScreenPaths.RerunProgressOf(9)}\">Acompanhar a reexecução aberta</a>", refused, StringComparison.Ordinal);
    }
}
