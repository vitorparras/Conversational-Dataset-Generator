using System.Text.RegularExpressions;
using Core.Host.Screens;

namespace Core.Host.Tests;

/// <summary>
/// The page of the own password in the pattern of decision 0058 (issue 883): nothing but the title and the fields in front, and what a change does to the other sessions and the only demand on the
/// new password folded under "Como funciona".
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
        ScreenPattern.IsFolded(page, "O sistema só exige que a senha nova não fique em branco.");
    }
}
