namespace Core.Annotation;

/// <summary>A piece of an item a person may mark as the support of a label: the whole message, or one sentence of it.</summary>
/// <param name="Number">Zero for the whole message, and the place of the sentence in it, from one, for a sentence.</param>
/// <param name="Start">Where the piece starts in the text, in code points.</param>
/// <param name="End">Where the piece ends in the text, in code points, not included.</param>
public sealed record SupportUnit(int Number, int Start, int End)
{
    /// <summary>The number of the piece that is the whole message.</summary>
    public const int Whole = 0;
}
