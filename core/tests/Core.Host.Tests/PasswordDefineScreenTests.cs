using Core.Host.Endpoints;
using Core.Host.Screens;

namespace Core.Host.Tests;

/// <summary>
/// The page that defines a password by a link (issues 600 and 1282), rendered as the server renders it: the form asks for the new password twice, with the rule above, and the answer says
/// the new password counts from now on and the link no longer does, and leads to the entry.
/// </summary>
public sealed class PasswordDefineScreenTests
{
    [Fact]
    public async Task TheFormAsksForTheNewPasswordTwiceWithTheRule()
    {
        var page = await ScreenPattern.DocumentAsync(typeof(PasswordDefineScreen), new Dictionary<string, object?> { ["Code"] = "zqx-codigo" });

        Assert.Equal("Definir a senha", page.QuerySelector("h1")?.TextContent);
        Assert.Equal(["Senha nova", "Repita a senha nova"], page.QuerySelectorAll("label").Select(label => label.TextContent.Trim()));
        Assert.Equal(
            "A senha nova precisa ter pelo menos 15 caracteres e não pode ser uma das senhas comuns. Escolha uma que só você saiba.",
            page.QuerySelector($"#{PasswordDefineScreen.ReplacementField}-dica")?.TextContent);
        Assert.Equal("zqx-codigo", page.QuerySelector($"input[type=hidden][name={PasswordDefineScreen.CodeKey}]")?.GetAttribute("value"));
    }

    [Fact]
    public async Task TheAnswerSaysTheNewPasswordCountsAndLeadsToTheEntry()
    {
        var page = await ScreenPattern.DocumentAsync(typeof(PasswordDefineScreen), new Dictionary<string, object?> { ["Defined"] = true });

        Assert.Equal("Senha definida", page.QuerySelector("h1")?.TextContent);
        Assert.Equal("Registrado: a senha nova vale a partir de agora, e este link não vale mais.", page.QuerySelector(".notice--success p")?.TextContent.Trim());
        var entry = page.QuerySelector(".actions .button");
        Assert.Equal(("Entrar", ScreenPaths.SignIn), (entry?.TextContent.Trim(), entry?.GetAttribute("href")));
        Assert.Null(page.QuerySelector("form"));
    }
}
