using Core.Annotation;
using Core.Boundary.Text;
using Core.Tests.Support.Harness;
using CsCheck;

namespace Core.Tests.Properties.Annotation;

/// <summary>
/// The annotated span is the span selected (docs/requisitos/009-anotacao-de-trecho-estavel.md): the limits of the browser, recorded in code points and resolved on the same text,
/// give back the same words, whatever the writing; a limit that cuts a character in two is refused instead.
/// </summary>
public sealed class SpanRoundTripTests
{
    // Latin with and without accent, an accent that combines with the letter before it, emoji alone and joined, and writings that are not Latin, one of them outside the basic plane.
    private static readonly Gen<string> Texts =
        Gen.OneOf("a", " ", "\n", "\u00E7", "e\u0301", "\U0001F600", "\U0001F469\u200D\U0001F4BB", "\u0416", "\u4E2D", "\u0627\u0644", "\U00020000").Array[1, 30].Select(string.Concat);

    private static readonly Gen<(string Text, int Start, int End)> Selections =
        from text in Texts from start in Gen.Int[0, text.Length - 1] from end in Gen.Int[start + 1, text.Length] select (text, start, end);

    [Fact]
    [Trait("Kind", "Property")]
    public void BrowserIndexRecordedAndResolvedIsTheSameSelection() =>
        PropertyRunner.FromProcess().Check(Selections, selection => Holds(selection.Text, selection.Start, selection.End));

    private static void Holds(string text, int start, int end)
    {
        var boundaries = new TextBoundaries();
        var cutsACharacter = char.IsLowSurrogate(text[start]) || (end < text.Length && char.IsLowSurrogate(text[end]));

        var verdict = SpanRule.Judge(text, new SelectedSpan(start, end), boundaries);

        var resolved = verdict.Defect is null ? boundaries.Span(text, verdict.Start, verdict.End) : null;
        Assert.Equal(cutsACharacter ? (AnnotationDefect.SpanInsidePair, null) : ((AnnotationDefect?)null, text[start..end]), (verdict.Defect, resolved));
    }
}
