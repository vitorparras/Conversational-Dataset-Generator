using System.Text.RegularExpressions;
using Core.Host.Screens;
using Core.Persistence.Custody.Verification;

namespace Core.Host.Tests;

/// <summary>
/// The screen of the chain in the pattern of decision 0058 (issue 872): no explaining paragraph and no panels, the verification asked for as the one primary action and the seal after it, who
/// asked only in the history, the rule of the business folded, and each notice in one sentence.
/// </summary>
public sealed class ChainScreenTextTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 14, 30, 0, TimeSpan.Zero);
    private static readonly RecordedVerification Broken = new(At, false, 18_432, 9_120, 7, "zqx-pessoa");

    [Fact]
    public async Task TheVerificationIsTheOnePrimaryActionWithTheSealAfterItAndNoPanel()
    {
        var page = await ShownAsync(asked: false);

        ScreenPattern.HasNoLead(page);
        Assert.DoesNotContain("class=\"panel", page, StringComparison.Ordinal);
        Assert.Matches(Pattern("<a class=\"button button--primary\" href=\"/custodia/verificar\">Verificar a cadeia agora</a>\\s*<a id=\"selo-emitir\" class=\"button button--secondary\""), page);
        _ = Assert.Single(Pattern("button--primary").Matches(page));
    }

    [Fact]
    public async Task WhoAskedIsOnlyInTheHistoryAndTheRuleOfTheBusinessIsFoldedAfterIt()
    {
        var page = await ShownAsync(asked: false);

        Assert.DoesNotContain("<dt>Pedida por</dt>", page, StringComparison.Ordinal);
        Assert.Matches(Pattern("<h2 id=\"historico-titulo\">[^<]+</h2>"), page);
        Assert.Contains("zqx-pessoa", page, StringComparison.Ordinal);
        ScreenPattern.IsFolded(page, "Nada nesta tela refaz a cadeia.");
        ScreenPattern.IsFolded(page, "nenhum evento entra na cadeia além de uma verificação.");
        ScreenPattern.IsFolded(page, "Que a cadeia não foi refeita até o último selo guardado fora da base.");
        Assert.InRange(page.IndexOf("historico-titulo", StringComparison.Ordinal), 0, page.IndexOf("<details class=\"more\">", StringComparison.Ordinal));
        Assert.Contains("Enquanto o incidente estiver aberto, o domínio afetado só aceita leitura.</span>", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheNoticesSayWhatHappenedInOneSentence()
    {
        var asked = await ShownAsync(asked: true);
        var unreadable = await ScreenPattern.RenderAsync(
            typeof(ChainScreen),
            new Dictionary<string, object?> { ["History"] = Array.Empty<RecordedVerification>(), ["Protection"] = "zqx", ["Unreadable"] = true });

        Assert.Contains("</span> A verificação que você pediu terminou e está no histórico com o seu nome.</p>", asked, StringComparison.Ordinal);
        Assert.Contains("</span> A verificação está atrasada: o intervalo em vigor é de 24 horas.</p>", asked, StringComparison.Ordinal);
        Assert.Contains("</span> Não foi possível ler a cadeia agora: tente de novo em instantes.</p>", unreadable, StringComparison.Ordinal);
        Assert.Matches(Pattern("<a id=\"cadeia-tentar-de-novo\" class=\"button button--primary\""), unreadable);
        _ = Assert.Single(Pattern("button--primary").Matches(unreadable));
    }

    [Fact]
    public async Task TheLastSealIsShownEvenWithNoVerificationRecorded()
    {
        var page = await ScreenPattern.RenderAsync(
            typeof(ChainScreen),
            new Dictionary<string, object?> { ["History"] = Array.Empty<RecordedVerification>(), ["Protection"] = "zqx", ["LastSeal"] = At });

        Assert.Matches(Pattern("<dt>Último selo</dt>\\s*<dd><time "), page);
    }

    [Fact]
    public async Task AnIncidentOpenedByTheSealSaysTheVerificationIsBlockedAndNotThatNoSealIsRecorded()
    {
        var blocked = await SealedAsync(new RecordedVerification(At, false, 18_432, null, SealFailure: SealOutcome.CountBelowSealed));
        var whole = await SealedAsync(new RecordedVerification(At, true, 18_432, null));
        var broken = await SealedAsync(Broken);

        var mark = $"<span class=\"mark mark--bad\"><span class=\"mark__shape\" aria-hidden=\"true\">[^<]*</span>{ChainScreen.BlockedBySeal}</span>";
        Assert.Matches(Pattern($"<dt>Último selo</dt>\\s*<dd>{mark}</dd>"), blocked);
        Assert.DoesNotContain("Nenhum selo registrado", blocked, StringComparison.Ordinal);
        Assert.Contains("Nenhum selo registrado", whole, StringComparison.Ordinal);
        Assert.DoesNotContain(ChainScreen.BlockedBySeal, whole, StringComparison.Ordinal);
        Assert.Contains("Nenhum selo registrado", broken, StringComparison.Ordinal);
        Assert.DoesNotContain(ChainScreen.BlockedBySeal, broken, StringComparison.Ordinal);
    }

    private static Task<string> SealedAsync(RecordedVerification last) => ScreenPattern.RenderAsync(
        typeof(ChainScreen),
        new Dictionary<string, object?> { ["Last"] = last, ["History"] = new[] { last }, ["Protection"] = "zqx" });

    private static Regex Pattern(string text) => new(text, RegexOptions.None, TimeSpan.FromSeconds(1));

    private static Task<string> ShownAsync(bool asked) => ScreenPattern.RenderAsync(typeof(ChainScreen), new Dictionary<string, object?>
    {
        ["Last"] = Broken,
        ["History"] = new[] { Broken },
        ["Interval"] = TimeSpan.FromHours(24),
        ["Overdue"] = asked,
        ["Protection"] = "Que a cadeia não foi refeita até o último selo guardado fora da base.",
        ["LastSeal"] = At,
        ["SealAction"] = true,
        ["Asked"] = asked,
    });
}
