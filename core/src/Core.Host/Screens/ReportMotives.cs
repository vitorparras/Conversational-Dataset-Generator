using Core.Persistence.Content.Reporting;

namespace Core.Host.Screens;

/// <summary>The motives of a report of personal data as the screens offer and show them: the value the form sends and the words a person reads, a closed list with no text of one's own.</summary>
internal static class ReportMotives
{
    internal static IReadOnlyList<ChoiceGroup.Option> Options { get; } =
        Array.ConvertAll(Enum.GetValues<ReportMotive>(), motive => new ChoiceGroup.Option(ValueOf(motive), CaptionOf(motive)));

    internal static string CaptionOf(ReportMotive motive) => motive switch
    {
        ReportMotive.Name => "Nome ou apelido",
        ReportMotive.Place => "Lugar descrito",
        ReportMotive.Context => "Identifica pelo contexto",
        ReportMotive.Contact => "Contato (telefone, e-mail)",
        ReportMotive.Credential => "Credencial ou segredo (senha, chave)",
        ReportMotive.Other => "Outro dado pessoal",
        _ => throw new ArgumentOutOfRangeException(nameof(motive), motive, "The motive has no words on the screens."),
    };

    /// <summary>The motive the form sent; none when it sent nothing or something no motive is.</summary>
    internal static ReportMotive? Parse(string? value) =>
        Enum.GetValues<ReportMotive>().Cast<ReportMotive?>().FirstOrDefault(motive => string.Equals(ValueOf(motive!.Value), value, StringComparison.Ordinal));

    private static string ValueOf(ReportMotive motive) => motive switch
    {
        ReportMotive.Name => "nome",
        ReportMotive.Place => "lugar",
        ReportMotive.Context => "contexto",
        ReportMotive.Contact => "contato",
        ReportMotive.Credential => "credencial",
        ReportMotive.Other => "outro",
        _ => throw new ArgumentOutOfRangeException(nameof(motive), motive, "The motive has no value on the screens."),
    };
}
