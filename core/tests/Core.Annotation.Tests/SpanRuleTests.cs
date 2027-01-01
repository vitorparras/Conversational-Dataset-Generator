using Core.Boundary.Text;

namespace Core.Annotation.Tests;

/// <summary>
/// The judgment of the target and of the span: the limits of the browser written in code points, each limit out of its place refused naming what is wrong, and the span
/// admitted only in the labeled sequence. The text of the tests holds an emoji, which is two indexes of the browser and one code point.
/// </summary>
public sealed class SpanRuleTests
{
    private const string Text = "ab\U0001F600cd";

    private static readonly TextBoundaries Boundaries = new();

    [Theory]
    [InlineData(0, 6, 0, 5)]
    [InlineData(2, 4, 2, 3)]
    [InlineData(4, 6, 3, 5)]
    public void TheSpanIsWrittenInCodePoints(int start, int end, int writtenStart, int writtenEnd) =>
        Assert.Equal(new SpanVerdict(writtenStart, writtenEnd, null), SpanRule.Judge(Text, new SelectedSpan(start, end), Boundaries));

    [Theory]
    [InlineData(-1, 2, AnnotationDefect.SpanOutside)]
    [InlineData(1, -1, AnnotationDefect.SpanOutside)]
    [InlineData(1, 7, AnnotationDefect.SpanOutside)]
    [InlineData(7, 6, AnnotationDefect.SpanOutside)]
    [InlineData(2, 1, AnnotationDefect.SpanInverted)]
    [InlineData(2, 2, AnnotationDefect.SpanInverted)]
    [InlineData(0, 0, AnnotationDefect.SpanInverted)]
    [InlineData(6, 6, AnnotationDefect.SpanInverted)]
    [InlineData(3, 5, AnnotationDefect.SpanInsidePair)]
    [InlineData(0, 3, AnnotationDefect.SpanInsidePair)]
    public void ALimitOutOfItsPlaceIsNamed(int start, int end, AnnotationDefect defect) =>
        Assert.Equal(defect, SpanRule.Judge(Text, new SelectedSpan(start, end), Boundaries).Defect);

    [Theory]
    [InlineData("labeled_sequence", true)]
    [InlineData("conversation", false)]
    [InlineData("comment", false)]
    [InlineData("document", false)]
    [InlineData(null, false)]
    public void OnlyTheLabeledSequenceAdmitsASpan(string? form, bool admitted) => Assert.Equal(admitted, SpanRule.Admits(form));

    [Fact]
    public void TheTargetIsOneItemItsSpansOrOneConversation()
    {
        AnnotationRequest[] targets = [new() { Item = 1 }, new() { Item = 1, Spans = [new LabelledSpan(0, 1)] }, new() { Item = 1, Spans = [] }, new() { Conversation = 1 }];

        Assert.All(targets, target => Assert.Null(AnnotationCheck.TargetDefect(target)));
    }

    [Fact]
    public void ATargetMissingOrDoubledIsRefused()
    {
        LabelledSpan[] spans = [new(0, 1)];
        AnnotationRequest[] targets =
        [
            new(), new() { Item = 1, Conversation = 1 }, new() { Spans = spans }, new() { Conversation = 1, Spans = spans }, new() { Conversation = 1, Spans = [] },
            new() { Item = 1, Spans = [spans[0], null!] },
        ];

        Assert.All(targets, target => Assert.Equal(AnnotationDefect.TargetUnclear, AnnotationCheck.TargetDefect(target)));
    }
}
