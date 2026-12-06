using Core.Host.Screens;

namespace Core.Host.Tests;

/// <summary>
/// The confirmation of an emptying in the pattern of decision 0058 (issue 878): what is lost as one line of situation, the rule of the business folded, the hint of the protocol and the notice
/// of a failure each in one sentence.
/// </summary>
public sealed class EmptyingConfirmScreenTextTests
{
    [Fact]
    public async Task WhatIsLostIsOneLineAndTheRuleIsFolded()
    {
        var page = await ShownAsync(notWritten: false);

        ScreenPattern.HasNoLead(page);
        Assert.Contains("<div class=\"status\">O item <strong>118</strong> do domínio ZQX_A perde o conteúdo, de uma vez e sem volta.</div>", page, StringComparison.Ordinal);
        ScreenPattern.IsFolded(page, "O item perde os textos bruto, sanitizado e pseudonimizado e os mapas de reversão que tiver.");
        ScreenPattern.IsFolded(page, "Ficam o identificador, a marca de esvaziado e o registro de quem executou, quando e por quê.");
        Assert.Contains("class=\"field__hint\">Letras, dígitos e . _ / -, até 64 caracteres; nenhum dado de quem pediu.</p>", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheFailureIsOneSentence()
    {
        var page = await ShownAsync(notWritten: true);

        Assert.Contains("</span> O item não foi esvaziado: tente de novo em instantes.</p>", page, StringComparison.Ordinal);
    }

    private static Task<string> ShownAsync(bool notWritten) =>
        ScreenPattern.RenderAsync(typeof(EmptyingConfirmScreen), new Dictionary<string, object?> { ["ItemId"] = 118L, ["Domain"] = "ZQX_A", ["NotWritten"] = notWritten });
}
