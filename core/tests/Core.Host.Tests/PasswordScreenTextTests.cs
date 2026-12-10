using System.Text.RegularExpressions;
using Core.Host.Screens;

namespace Core.Host.Tests;

/// <summary>
/// The page of the own password in the pattern of decision 0058 (issue 883): nothing but the title and the fields in front, and what a change does to the other sessions and the rule of the
/// new password folded under "Como funciona"; for a password another person set, the reason of the change above the fields and no way back.
/// </summary>
public sealed class PasswordScreenTextTests
{
    [Fact]
    public async Task TheRuleOfTheChangeIsFoldedAndNotInFront()
    {
        var page = await ScreenPattern.RenderAsync(typeof(PasswordScreen), new Dictionary<string, object?>());

        Assert.Matches(new Regex(@"</h1>\s*<form ", RegexOptions.None, TimeSpan.FromSeconds(1)), page);
        var hint = Assert.Single(new Regex("<p class=\"field__hint\">([^<]*)</p>", RegexOptions.None, TimeSpan.FromSeconds(1)).Matches(page));
        Assert.Equal("Todos os campos são obrigatórios.", hint.Groups[1].Value);
        ScreenPattern.IsFolded(page, "Ao trocar, as suas outras sessões abertas são encerradas.");
        ScreenPattern.IsFolded(page, "Esta sessão continua aberta.");
        ScreenPattern.IsFolded(page, "A senha nova precisa ter pelo menos 15 caracteres e não pode ser uma das senhas comuns.");
        Assert.DoesNotContain(PasswordScreen.ExpiredText, page, StringComparison.Ordinal);
        Assert.Contains("Voltar à minha conta", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APasswordAnotherSetIsSaidAboveTheFieldsAndThePageOffersNoWayBack()
    {
        var page = await ScreenPattern.RenderAsync(typeof(PasswordScreen), new Dictionary<string, object?> { [nameof(PasswordScreen.Expired)] = true });

        Assert.Matches(new Regex(
            @"<form [^>]*>\s*<div [^>]*class=""notice[^""]*""[^>]*>[\s\S]*?Sua senha foi definida por outra pessoa\. Troque-a para continuar\.", RegexOptions.None, TimeSpan.FromSeconds(1)),
            page);
        Assert.DoesNotContain("Voltar à minha conta", page, StringComparison.Ordinal);
    }
}
