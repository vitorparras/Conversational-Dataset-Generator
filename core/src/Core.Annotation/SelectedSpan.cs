namespace Core.Annotation;

/// <summary>A span as the browser selected it, in its own indexes of the text: nothing but the rule of the span reads them, and they are never written.</summary>
/// <param name="Start">The index where the span begins.</param>
/// <param name="End">The index just after its last character.</param>
public sealed record SelectedSpan(int Start, int End);
