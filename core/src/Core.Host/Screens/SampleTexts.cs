using System.Globalization;
using Core.Persistence.Ingestion;

namespace Core.Host.Screens;

/// <summary>
/// The words of the review by sample (#610): the version of the text an item shows and the kinds of personal data, credential or secret a finding names. A finding is recorded by its kind alone,
/// never by what was found, so that the register of the review holds none of it either.
/// </summary>
internal static class SampleTexts
{
    private static readonly ChoiceGroup.Option[] Kinds =
    [
        new("nome", "Nome de pessoa"),
        new("documento", "Número de documento"),
        new("contato", "Contato: telefone, e-mail ou perfil"),
        new("endereco", "Endereço ou localização de uma pessoa"),
        new("sensivel", "Dado sensível: saúde, religião, origem ou orientação"),
        new("credencial", "Credencial ou segredo: senha ou chave"),
        new("outro", "Outro dado que identifica uma pessoa"),
    ];

    /// <summary>The kinds a finding names, with the code the register keeps.</summary>
    internal static IReadOnlyList<ChoiceGroup.Option> Findings => Kinds;

    /// <summary>Why an item of the sample shows no text: the review shows only the pseudonymized text, and an item without it is not marked as reviewed.</summary>
    internal const string Absent = "Este item não tem texto pseudonimizado, e por isso não é mostrado nem pode ser marcado como revisado.";

    /// <summary>Why a withheld item of the sample shows no text: it was not cleared for the version of the sanitizer it holds, and no text of it is read.</summary>
    internal const string Withheld = "O texto deste item não foi liberado para a versão vigente do sanitizador e não é mostrado.";

    /// <summary>What the item at which the review refused the batch was, by the finding the refusal keeps: withheld, or without the pseudonymized text.</summary>
    internal static string RefusalOf(string finding) =>
        finding == SampleRefusals.WithheldFinding ? "estava retido, sem texto liberado para a versão vigente do sanitizador" : "não tinha texto pseudonimizado";

    /// <summary>What refusing the batch at an item of the sample does, at a withheld item or at one without the pseudonymized text: the whole batch goes, and the file is sent again.</summary>
    internal static string RefusingAt(int position, bool withheld)
    {
        var place = position.ToString(CultureInfo.InvariantCulture);
        return withheld
            ? $"O item {place} da amostra está retido: o texto dele não foi liberado para a versão vigente do sanitizador, e o lote não pode ser aprovado com ele. "
                + "O lote inteiro é descartado, com todo o material enviado, e precisa ser reenviado."
            : $"O item {place} da amostra não tem texto pseudonimizado, e o lote não pode ser aprovado com ele. Recusar apaga todos os itens do lote: nenhum entra no acervo. "
                + "Para aproveitar o material, o arquivo precisa ser reenviado, e ele volta num lote novo.";
    }

    /// <summary>Which version of the text the item shows: the pseudonymized one, with the version of the list of steps that sanitized it when it is known.</summary>
    internal static string VersionOf(string? version = null) =>
        version is { } steps ? $"Texto pseudonimizado, sanitizado pela versão {steps} da lista de passos." : "Texto pseudonimizado.";

    /// <summary>The kind of a finding in words; one the screen does not know is said by its name.</summary>
    internal static string FindingOf(string code) => Array.Find(Kinds, kind => kind.Value == code)?.Caption ?? $"Achado registrado: {code}";
}
