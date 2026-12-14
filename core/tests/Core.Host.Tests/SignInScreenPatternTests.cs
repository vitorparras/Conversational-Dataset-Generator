using Core.Host.Screens;

namespace Core.Host.Tests;

/// <summary>The entry in the pattern of decision 0058 (issue 891): each notice in one short sentence, and what to do about a forgotten password folded under its own question.</summary>
public sealed class SignInScreenPatternTests
{
    [Theory]
    [InlineData("Refused", "Nome ou senha não conferem: confira os dois e tente de novo.")]
    [InlineData("Unavailable", "Servidor ocupado: a entrada não foi recusada nem registrada; tente de novo.")]
    public async Task EachRefusalIsOneShortSentence(string shown, string told)
    {
        var page = await ScreenPattern.RenderAsync(typeof(SignInScreen), new Dictionary<string, object?> { [shown] = true });

        Assert.Contains(told, page, StringComparison.Ordinal);
        ScreenPattern.NoticesSayOneSentence(page);
        ScreenPattern.SentencesAreShort(page);
        ScreenPattern.HasNoLead(page);
    }

    [Fact]
    public async Task AnEmptyRegistrySaysOneSentenceWithTheWayToTheFirstPerson()
    {
        var page = await ScreenPattern.RenderAsync(typeof(SignInScreen), new Dictionary<string, object?> { ["Unregistered"] = true });

        ScreenPattern.NoticesSayOneSentence(page);
        Assert.Contains("Cadastro vazio: <a href=\"/primeira-pessoa\">", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnExpiredSessionSaysOneShortSentence()
    {
        var page = await ScreenPattern.RenderAsync(typeof(SignInScreen), new Dictionary<string, object?> { ["Expired"] = true });

        Assert.Contains("Sua sessão venceu: entre de novo para voltar aonde estava.", page, StringComparison.Ordinal);
        ScreenPattern.NoticesSayOneSentence(page);
        ScreenPattern.SentencesAreShort(page);
    }

    [Fact]
    public async Task AForgottenPasswordIsFolded()
    {
        var page = await ScreenPattern.RenderAsync(typeof(SignInScreen), new Dictionary<string, object?> { ["Refused"] = true });

        ScreenPattern.IsFoldedUnder(page, "Esqueceu a senha?", "Peça a reposição a quem administra o sistema.");
    }
}
