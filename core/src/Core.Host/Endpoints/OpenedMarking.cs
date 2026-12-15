using Core.Annotation.Suggesting;

namespace Core.Host.Endpoints;

/// <summary>The form of annotation of an item: the load the label is sent with, and the suggestion to show, which marks nothing.</summary>
/// <param name="Load">The load of the form, sent back with the label.</param>
/// <param name="Suggestion">The suggestion to show beside the categories, none marked; none when the mechanism suggests nothing.</param>
internal sealed record OpenedMarking(string Load, Suggestion? Suggestion);
