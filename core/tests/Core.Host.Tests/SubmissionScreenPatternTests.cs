using Core.Host.Screens;

namespace Core.Host.Tests;

/// <summary>
/// The submission in the pattern of decision 0058 (issue 892): no explaining paragraph under the title, a hint only where the field alone does not say it, the rules of the origin
/// and of the file folded under "Como funciona", and every notice in one sentence.
/// </summary>
public sealed class SubmissionScreenPatternTests
{
    private static readonly SubmissionFields.Choices Offer = new([new ChoiceGroup.Option("7", "zqx-dominio")], ["cdg-conversa/1"], ["zqx_restrita"], 10_485_760);

    [Fact]
    public async Task TheFormHasNoLeadAndItsRulesAreFolded()
    {
        var page = await RenderAsync(new Dictionary<string, object?>());

        ScreenPattern.HasNoLead(page);
        ScreenPattern.IsFolded(page, "O arquivo é conferido antes de ser gravado.");
        ScreenPattern.IsFolded(page, "A origem fica guardada selada e não aparece em registro do sistema nem em exportação.");
        ScreenPattern.IsFolded(page, "O formato é conferido pelo conteúdo, não pela extensão, e o nome do arquivo não é guardado.");
        ScreenPattern.IsFolded(page, "Conversa são mensagens, cada uma com autor e instante;");
        Assert.Contains("<p id=\"origem-dica\" class=\"field__hint\">Ou marque abaixo que a origem é desconhecida.</p>", page, StringComparison.Ordinal);
        Assert.Contains("<p id=\"arquivo-dica\" class=\"field__hint\">Até 10 MiB.</p>", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFormRefusedSaysSoInOneSentence()
    {
        var page = await RenderAsync(new Dictionary<string, object?> { ["Errors"] = new Dictionary<string, string> { ["condition"] = "missing" } });

        ScreenPattern.NoticesSayOneSentence(page);
        Assert.Contains("O envio não foi feito, e nada foi gravado: corrija os campos marcados e escolha o arquivo de novo.", page, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(SubmissionScreen.Troubles.NotRecorded)]
    [InlineData(SubmissionScreen.Troubles.NotKept)]
    [InlineData(SubmissionScreen.Troubles.Collided)]
    public async Task ATroubleOfTheSendingSaysSoInOneSentenceAndWhereTheCauseIsIsFolded(SubmissionScreen.Troubles trouble)
    {
        var page = await RenderAsync(new Dictionary<string, object?> { ["Trouble"] = trouble });

        Assert.Contains("class=\"notice", page, StringComparison.Ordinal);
        ScreenPattern.NoticesSayOneSentence(page);
        ScreenPattern.IsFolded(page, "Se o envio falhar de novo, quem administra o servidor vê a causa no registro do sistema.");
    }

    [Fact]
    public async Task TheClosedGateHasNoLeadAndItsRuleIsFolded()
    {
        var page = await RenderAsync(new Dictionary<string, object?> { ["BlockedBy"] = "recovery_not_rehearsed" });

        ScreenPattern.HasNoLead(page);
        ScreenPattern.NoticesSayOneSentence(page);
        ScreenPattern.IsFolded(page, "Quem administra o servidor faz o ensaio de recuperação; depois dele, esta tela volta a oferecer o envio.");
    }

    private static Task<string> RenderAsync(IDictionary<string, object?> given) =>
        ScreenPattern.RenderAsync(typeof(SubmissionScreen), new Dictionary<string, object?>(given) { ["Action"] = "/lotes/novo", ["Offer"] = Offer });
}
