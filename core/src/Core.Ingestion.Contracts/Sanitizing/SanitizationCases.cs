namespace Core.Ingestion.Contracts.Sanitizing;

/// <summary>
/// The synthetic set that shows each step of the sanitization at work, which leaves with every export and is held against the steps by their tests. Every value is made up, and what has the
/// look of a document, a telephone or an address is not valid: the check digits are wrong, the area code 00 does not exist, the domain .invalid is reserved and .invalid2 is made up. An output
/// is written by hand, never copied from what the code gives.
/// </summary>
public static class SanitizationCases
{
    /// <summary>The cases, in the order the steps run, made at each reading: whoever goes over them more than once keeps the list.</summary>
    public static IReadOnlyList<SanitizationCase> All =>
    [
        new("codificacao", "Isso n\u00C3\u00A3o chegou aqui ainda.", "Isso n\u00E3o chegou aqui ainda."),
        new("artefatos", "p\u00E1gina 1 de 3\na entrega chegou.\fp\u00E1gina 2 de 3\nfalta conferir.\fp\u00E1gina 3 de 3\ntudo certo.", "a entrega chegou.\ffalta conferir.\ftudo certo."),
        new("identificadores", "O documento é 123.456.789-00, pode anotar.", "O documento é [documento], pode anotar."),
        new("identificadores", "O telefone novo é (00) 90000-0000.", "O telefone novo é [contato]."),
        new("identificadores", "O endereço novo é zqxabc@exemplo.invalid.", "O endereço novo é [contato]."),
        new("identificadores", "O endereço novo é zqxabc@exemplo.invalid2.", "O endereço novo é [contato]."),
        new("identificadores", "O endereço novo é zqxabc@exemplo.invalid...pode anotar.", "O endereço novo é [contato]...pode anotar."),
        new("identificadores", "O endereço novo é zqxabc@exemplo\uFF0Einvalid.", "O endereço novo é [contato].") { Occurrences = [new(18, 40, "LOCATION", "PROPN", "ROOT")] },
        new("identificadores", "Pode usar zqxabc\uFF20exemplo.invalid mesmo.", "Pode usar [contato] mesmo."),
        new("identificadores", "Pode usar zqxabc@exemplo.invalid.2 mesmo.", "Pode usar [contato].2 mesmo."),
        new("datas", "A reunião ficou para 12/03/2031.", "A reunião ficou para [data]."),
        new("datas", "A reunião ficou para 8h30 - 3/2031.", "A reunião ficou para 8h30 - [data]."),
        new("datas", "O prazo vai até 7 de março.", "O prazo vai até [data]."),
        new("destinos", "Passei na Prefeitura agora cedo.", "Passei na [dado] agora cedo.") { Occurrences = [new(10, 20, "LOCATION", "NOUN", "obl")] }
    ];

    /// <summary>The steps no case shows, in the order given.</summary>
    /// <param name="steps">The names of the steps the installation runs.</param>
    public static IReadOnlyList<string> StepsWithoutACase(IEnumerable<string> steps) =>
        [.. steps.Except(All.Select(one => one.Step), StringComparer.Ordinal)];
}
