using System.Text.RegularExpressions;
using Core.Host.Screens;
using Core.Persistence.Custody.Verification;

namespace Core.Host.Tests;

/// <summary>
/// The screen of the seal in the pattern of decision 0058 (issue 890): no explaining paragraph and no panels, one primary action that is issuing before a seal is issued and confirming after
/// it, the automatic situation as a line of situation and not as a notice, and the rule of the business folded.
/// </summary>
public sealed class SealScreenTextTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 14, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task BeforeASealIsIssuedIssuingIsThePrimaryActionAndConfirmingComesAfterIt()
    {
        var page = await ShownAsync(issued: null);

        ScreenPattern.HasNoLead(page);
        Assert.DoesNotContain("class=\"panel", page, StringComparison.Ordinal);
        _ = Assert.Single(Pattern("button--primary").Matches(page));
        Assert.Matches(Pattern("<button id=\"emitir-selo\" class=\"button button--primary\"[^>]*>Emitir selo</button>"), page);
        Assert.Matches(Pattern("<button id=\"confirmar-selo\" class=\"button button--secondary\""), page);
        Assert.InRange(page.IndexOf("id=\"emitir-selo\"", StringComparison.Ordinal), 0, page.IndexOf("id=\"confirmar-selo\"", StringComparison.Ordinal));
        ScreenPattern.IsFolded(page, "A cadeia só grava o selo se tiver aquele evento, com aquele resumo.");
        Assert.DoesNotContain("selo-texto-dica", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AfterASealIsIssuedConfirmingIsThePrimaryActionAndIssuingAnotherComesAfterIt()
    {
        var page = await ShownAsync(ChainSeal.Of(At, 18_432, new byte[32]));

        _ = Assert.Single(Pattern("button--primary").Matches(page));
        Assert.Matches(Pattern("<button id=\"confirmar-selo\" class=\"button button--primary\""), page);
        Assert.Matches(Pattern("<button id=\"emitir-selo\" class=\"button button--secondary\"[^>]*>Emitir outro selo</button>"), page);
        Assert.InRange(page.IndexOf("id=\"confirmar-selo\"", StringComparison.Ordinal), 0, page.IndexOf("id=\"emitir-selo\"", StringComparison.Ordinal));
        Assert.InRange(page.IndexOf("id=\"confirmar-selo\"", StringComparison.Ordinal), 0, page.IndexOf("<dt>Momento do selo</dt>", StringComparison.Ordinal));
        Assert.Contains("</span> Guarde este texto onde quem controla a base não alcance: ele só aparece agora.</p>", page, StringComparison.Ordinal);
        Assert.DoesNotContain("selo-texto-dica", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheRecordedSealIsOneSentence()
    {
        var page = await ShownAsync(issued: null, recorded: true);

        Assert.Contains("</span> O selo foi gravado na cadeia, com o seu nome.</p>", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhereTheHostSendsTheSealItIsALineOfSituationWithTheReasonFolded()
    {
        var page = await ScreenPattern.RenderAsync(typeof(SealScreen), new Dictionary<string, object?> { ["Manual"] = false });

        ScreenPattern.HasNoLead(page);
        Assert.DoesNotContain("class=\"notice", page, StringComparison.Ordinal);
        Assert.Matches(Pattern("</h1>\\s*<div class=\"status\">Nesta instalação, o núcleo envia o selo sozinho, uma vez por dia\\.</div>"), page);
        ScreenPattern.IsFolded(page, "Um selo gravado à mão diria que o destino guarda o que ele não guarda.");
    }

    private static Regex Pattern(string text) => new(text, RegexOptions.None, TimeSpan.FromSeconds(1));

    private static Task<string> ShownAsync(ChainSeal? issued, bool recorded = false) => ScreenPattern.RenderAsync(typeof(SealScreen), new Dictionary<string, object?>
    {
        ["Manual"] = true,
        ["LastSeal"] = At,
        ["Issued"] = issued,
        ["Recorded"] = recorded,
    });
}
