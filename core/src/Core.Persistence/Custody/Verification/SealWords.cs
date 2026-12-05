namespace Core.Persistence.Custody.Verification;

/// <summary>The words of the seal for whoever operates.</summary>
internal static class SealWords
{
    internal const string NoInstallation = "O selo não traz o identificador da instalação: a origem dele não foi conferida.";

    internal const string Blocked = "A verificação gravou a falha: a escrita fica bloqueada até a restauração de uma cópia.";

    internal const string BeforeRestoration =
        "O selo é de antes da restauração registrada na cadeia e conta eventos que a cópia restaurada não tinha: fica só o aviso, sem falha gravada.";

    internal static string Of(SealProblem problem) => problem switch
    {
        SealProblem.Empty => "O texto do selo está vazio.",
        SealProblem.UnknownForm => "O texto não é um selo da forma que esta versão lê.",
        SealProblem.Incomplete => "O texto do selo está incompleto: falta um campo ou parte do código de conferência.",
        SealProblem.Moment => "A data do selo não está escrita como AAAA-MM-DDTHH:MM:SSZ.",
        SealProblem.Count => "A contagem de eventos do selo não é um número inteiro, sem sinal e sem zeros à frente.",
        SealProblem.Digest => "O resumo do selo não tem 64 dígitos hexadecimais em minúsculas.",
        SealProblem.Check => "O código de conferência não confere com o resto do texto: o selo foi alterado ou copiado errado.",
        _ => throw new ArgumentOutOfRangeException(nameof(problem)),
    };

    internal static string Of(SealOutcome outcome) => outcome switch
    {
        SealOutcome.Holds => "A cadeia tem o evento selado, com o mesmo resumo.",
        SealOutcome.CountBelowSealed => "Contagem menor que a selada: a cadeia não tem o evento da sequência selada; o fim da cadeia foi removido ou a base é outra, mais curta.",
        SealOutcome.DigestDiffers => "Resumo diferente do selado: o evento da sequência selada não é o que o selo registra; a base foi substituída por outra.",
        SealOutcome.OtherInstallation => "O selo é de outra instalação: a cadeia não foi comparada com ele. Use um selo emitido por esta instalação.",
        SealOutcome.NotAuthentic => "O selo não é autêntico: traz o identificador desta instalação, mas não foi emitido com a chave mestra dela. A cadeia não foi comparada com ele.",
        _ => throw new ArgumentOutOfRangeException(nameof(outcome)),
    };
}
