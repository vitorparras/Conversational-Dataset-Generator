using Core.Persistence.Ingestion;

namespace Core.Host.Screens;

/// <summary>How the screen of the stock says how far an item is in its annotation, whether its readings differ included, and the choices of its filter: never who annotated, nor how many, nor what each one marked.</summary>
internal static class CollectionMarkingTexts
{
    private const string NoneKey = "sem-anotacao";
    private const string WaitingKey = "aguarda-outra";
    private const string ClosedKey = "fechado";
    private const string InDivergenceKey = "em-divergencia";
    private const string ResolvedKey = "resolvido";
    private const string UndecidableKey = "nao-decidivel";

    internal static readonly IReadOnlyList<Field.Option> Choices =
    [
        new(string.Empty, "Todas"), new(NoneKey, CaptionOf(CollectionAnnotation.None)), new(WaitingKey, CaptionOf(CollectionAnnotation.Waiting)),
        new(ClosedKey, CaptionOf(CollectionAnnotation.Closed)), new(InDivergenceKey, CaptionOf(CollectionAnnotation.InDivergence)),
        new(ResolvedKey, CaptionOf(CollectionAnnotation.Resolved)), new(UndecidableKey, CaptionOf(CollectionAnnotation.Undecidable)),
    ];

    /// <summary>The state the address asks for; none for any, or for a value the screen does not offer.</summary>
    internal static CollectionAnnotation? Of(string? key) => key switch
    {
        NoneKey => CollectionAnnotation.None,
        WaitingKey => CollectionAnnotation.Waiting,
        ClosedKey => CollectionAnnotation.Closed,
        InDivergenceKey => CollectionAnnotation.InDivergence,
        ResolvedKey => CollectionAnnotation.Resolved,
        UndecidableKey => CollectionAnnotation.Undecidable,
        _ => null,
    };

    internal static string CaptionOf(CollectionAnnotation marking) => marking switch
    {
        CollectionAnnotation.Closed => "Fechado",
        CollectionAnnotation.Waiting => "Aguarda outra decisão",
        CollectionAnnotation.InDivergence => "Em divergência",
        CollectionAnnotation.Resolved => "Resolvido",
        CollectionAnnotation.Undecidable => "Não decidível",
        _ => "Sem anotação",
    };

    internal static StateMark.Tone ToneOf(CollectionAnnotation marking) => marking switch
    {
        CollectionAnnotation.Closed or CollectionAnnotation.Resolved => StateMark.Tone.Good,
        CollectionAnnotation.Waiting or CollectionAnnotation.InDivergence => StateMark.Tone.Waiting,
        CollectionAnnotation.Undecidable => StateMark.Tone.Bad,
        _ => StateMark.Tone.Plain,
    };
}
