using Core.Persistence.Ingestion;

namespace Core.Host.Screens;

/// <summary>How the screen of the stock says how far an item is in its annotation, and the choices of its filter: never who annotated, nor how many, nor what was decided.</summary>
internal static class CollectionAnnotationTexts
{
    private const string NoneKey = "sem-anotacao";
    private const string WaitingKey = "aguarda-outra";
    private const string ClosedKey = "fechado";

    internal static readonly IReadOnlyList<Field.Option> Choices =
    [
        new(string.Empty, "Todas"), new(NoneKey, CaptionOf(CollectionAnnotation.None)), new(WaitingKey, CaptionOf(CollectionAnnotation.Waiting)),
        new(ClosedKey, CaptionOf(CollectionAnnotation.Closed)),
    ];

    /// <summary>The state the address asks for; none for any, or for a value the screen does not offer.</summary>
    internal static CollectionAnnotation? Of(string? key) => key switch
    {
        NoneKey => CollectionAnnotation.None,
        WaitingKey => CollectionAnnotation.Waiting,
        ClosedKey => CollectionAnnotation.Closed,
        _ => null,
    };

    internal static string CaptionOf(CollectionAnnotation annotation) => annotation switch
    {
        CollectionAnnotation.Closed => "Fechado",
        CollectionAnnotation.Waiting => "Aguarda outra decisão",
        _ => "Sem anotação",
    };

    internal static StateMark.Tone ToneOf(CollectionAnnotation annotation) => annotation switch
    {
        CollectionAnnotation.Closed => StateMark.Tone.Good,
        CollectionAnnotation.Waiting => StateMark.Tone.Waiting,
        _ => StateMark.Tone.Plain,
    };
}
