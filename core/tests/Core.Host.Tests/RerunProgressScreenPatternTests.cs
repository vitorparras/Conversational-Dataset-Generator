using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.Content.Rerun;

namespace Core.Host.Tests;

/// <summary>The progress of a rerun in the pattern of decision 0058 (issue 886): the phase as a mark and not a notice, "Atualizar" as the one primary action, no section in a box.</summary>
public sealed class RerunProgressScreenPatternTests
{
    private const string Current = "zqx-v2";

    private static readonly DateTimeOffset At = new(2026, 12, 1, 14, 30, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(RerunProgressScreen.Phase.Queued, "Na fila", "waiting", true)]
    [InlineData(RerunProgressScreen.Phase.Running, "Em andamento", "waiting", true)]
    [InlineData(RerunProgressScreen.Phase.Stopped, "Parado", "bad", true)]
    [InlineData(RerunProgressScreen.Phase.Superseded, "Superada Pedir a reexecução pela versão em uso", "plain", false)]
    [InlineData(RerunProgressScreen.Phase.Done, "Concluída", "good", false)]
    public async Task TheProgressSaysItsPhaseAsAMarkWithAtualizarAsTheOnePrimaryAction(RerunProgressScreen.Phase phase, string status, string tone, bool updates)
    {
        var page = await ProgressAsync(phase);

        ScreenPattern.TitleHasAtMostFiveWords(page);
        ScreenPattern.HasNoLead(page);
        Assert.Equal(status, ScreenPattern.StatusOf(page));
        Assert.Contains($"<p class=\"status\"><span class=\"mark mark--{tone}\">", page, StringComparison.Ordinal);
        Assert.DoesNotContain("class=\"notice", page, StringComparison.Ordinal);
        Assert.Equal(0, ScreenPattern.Panels(page));
        Assert.DoesNotContain("<dt>Situação</dt>", page, StringComparison.Ordinal);
        string[] primary = updates ? ["Atualizar"] : [];
        Assert.Equal(primary, Primary().Matches(page).Select(match => match.Groups[1].Value));
        Assert.Contains($"<a href=\"{ScreenPaths.Rerun}\">Voltar para a situação</a>", page, StringComparison.Ordinal);
        ScreenPattern.SentencesAreShort(page);
    }

    [Fact]
    public async Task TheReasonOfAStopOrOfASupersedingIsFolded()
    {
        ScreenPattern.IsFolded(await ProgressAsync(RerunProgressScreen.Phase.Stopped), "O prazo conta do último concluído ou, sem nenhum, do pedido.");
        ScreenPattern.IsFolded(await ProgressAsync(RerunProgressScreen.Phase.Superseded), "A versão em uso mudou; esta reexecução não anda mais.");
    }

    private static Task<string> ProgressAsync(RerunProgressScreen.Phase phase) => ScreenPattern.RenderAsync(typeof(RerunProgressScreen), new Dictionary<string, object?>
    {
        ["Id"] = 9L,
        ["Current"] = Current,
        ["Progress"] = new RerunProgress("zqx-v1", At, 1, 0, 1, 1, 0, 0, At, []),
        ["Shown"] = phase,
    });

    private static Regex Primary() => new("<(?:a|button) [^>]*class=\"button button--primary\"[^>]*>([^<]*)<", RegexOptions.None, TimeSpan.FromSeconds(1));
}
