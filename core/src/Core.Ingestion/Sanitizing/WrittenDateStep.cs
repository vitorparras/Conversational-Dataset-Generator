using Core.Boundary.Contracts;

namespace Core.Ingestion.Sanitizing;

/// <summary>
/// Replaces by [data] the date written in the text: a day and a month, with or without the year, or a month and a year, in numbers or in words, also when an invisible character or
/// an odd separator splits it. What may be a date and may be something else, as a fraction that is also a day and a month, leaves.
/// </summary>
public sealed class WrittenDateStep : ISanitizationStep
{
    private const int CurrentVersion = 3;

    private readonly ITextBoundaries boundaries;

    /// <summary>The removal, which reads the text by the code points the boundary gives.</summary>
    /// <param name="boundaries">Splits the text into its code points.</param>
    public WrittenDateStep(ITextBoundaries boundaries)
    {
        ArgumentNullException.ThrowIfNull(boundaries);
        this.boundaries = boundaries;
    }

    /// <inheritdoc />
    public string Name => "datas";

    /// <inheritdoc />
    public int Version => CurrentVersion;

    /// <inheritdoc />
    public StepScope? Scope { get; } = new(
        "troca por [data] o dia e mês, com ou sem ano, e o mês e ano, em número ou por extenso, mesmo partidos por caractere invisível ou separador incomum, "
            + "com a ocorrência que os toca e o endereço eletrônico que não ficaria inteiro",
        "o dia da semana, a hora, o ano, o dia ou o mês sozinho, o valor em moeda, o \"24/7\" e todo o texto fora desses trechos");

    /// <inheritdoc />
    public IReadOnlyList<SanitizationEdit> Edits(StepInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var text = IdentifierPoints.Of(boundaries.CodePoints(input.Text));
        return [.. WrittenDates.Find(text).Select(span => new SanitizationEdit(span.Start, span.End, span.Marker))];
    }
}
