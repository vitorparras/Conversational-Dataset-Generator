namespace Core.Annotation.Tests;

/// <summary>The judgment of a reading sent whole: each span with the label of its own, the empty reading and "not decided" as answers, and one defect refusing every span.</summary>
public sealed class SpanReadingCheckTests
{
    private static readonly Taxonomy Version = new(
        "ensaio-1",
        [Category("zqx-cat-a", "a"), Category("zqx-cat-b", "b")],
        [new DimensionAxis("zqx-eixo", "Eixo ZQX", [new("baixo", "Valor ZQX baixo"), new("alto", "Valor ZQX alto")])],
        [new("contexto-insuficiente", "Motivo ZQX do contexto")]);

    private static readonly Dictionary<string, string> High = new(StringComparer.Ordinal) { ["zqx-eixo"] = "alto" };

    [Fact]
    public void EachSpanHasTheLabelOfItsOwnInTheOrderSent()
    {
        var tied = new LabelledSpan(0, 4) { Categories = ["zqx-cat-b", "zqx-cat-a"], Tie = true, Axes = High };

        var verdict = SpanReadingCheck.Judge(Version, Of(Span(5, 9), tied));

        Assert.Null(verdict.Defect);
        Assert.Equal(
            [("zqx-cat-b", "zqx-cat-b", false, "zqx-eixo/alto"), ("zqx-cat-a,zqx-cat-b", "zqx-cat-a", true, "zqx-eixo/alto")],
            verdict.Labels!.Select(label => (string.Join(',', label.Categories), label.Principal, label.PrincipalDerived, string.Join(',', label.AxisValues))));
    }

    [Fact]
    public void ReadingWithNoSpanAndReadingThatDidNotDecideHaveNoLabelAndNoDefect()
    {
        AnnotationRequest[] requests = [Of(), Of() with { Undecided = "contexto-insuficiente" }];

        Assert.All(requests, request =>
        {
            var verdict = SpanReadingCheck.Judge(Version, request);
            Assert.Null(verdict.Defect);
            Assert.Empty(verdict.Labels!);
        });
    }

    [Fact]
    public void RepeatedSpanIsRefused()
    {
        var other = Span(0, 4) with { Categories = ["zqx-cat-a"], Principals = ["zqx-cat-a"] };

        Assert.Equal(new SpanReadingVerdict(null, AnnotationDefect.SpanRepeated), SpanReadingCheck.Judge(Version, Of(Span(0, 4), Span(5, 9), other)));
    }

    [Fact]
    public void SpansThatOverlapAreAccepted() => Assert.Equal(4, SpanReadingCheck.Judge(Version, Of(Span(0, 4), Span(0, 5), Span(1, 4), Span(2, 3))).Labels?.Count);

    [Fact]
    public void EachDefectRefusesTheWholeReading()
    {
        var good = Of(Span(0, 4));
        (AnnotationRequest Request, AnnotationDefect Defect)[] cases =
        [
            (good with { Corrects = 1 }, AnnotationDefect.SpanCorrected),
            (good with { Undecided = "contexto-insuficiente" }, AnnotationDefect.UndecidedWithLabels),
            (Of() with { Undecided = "contexto-insuficiente", Categories = ["zqx-cat-a"] }, AnnotationDefect.UndecidedWithLabels),
            (Of() with { Undecided = "zqx-motivo" }, AnnotationDefect.UnknownReason),
            (good with { Categories = ["zqx-cat-a"] }, AnnotationDefect.LabelOutsideSpans),
            (good with { Principals = ["zqx-cat-a"] }, AnnotationDefect.LabelOutsideSpans),
            (good with { Tie = true }, AnnotationDefect.LabelOutsideSpans),
            (Of() with { Axes = High }, AnnotationDefect.LabelOutsideSpans),
            (Of(Span(0, 4), Span(5, 9) with { Categories = ["zqx-cat-x"] }), AnnotationDefect.UnknownCategory),
            (Of(Span(0, 4), Span(5, 9) with { Categories = [] }), AnnotationDefect.NoCategory),
            (Of(Span(0, 4), Span(5, 9) with { Principals = [] }), AnnotationDefect.PrincipalMissing),
            (Of(Span(0, 4), new LabelledSpan(5, 9) { Categories = ["zqx-cat-a"], Principals = ["zqx-cat-a"] }), AnnotationDefect.AxisWithoutValue),
        ];

        Assert.All(cases, one => Assert.Equal(new SpanReadingVerdict(null, one.Defect), SpanReadingCheck.Judge(Version, one.Request)));
    }

    [Theory]
    [InlineData(500, null)]
    [InlineData(501, AnnotationDefect.TooManySpans)]
    public void ReadingHoldsABoundedNumberOfSpansAndOneMoreRefusesThemAll(int count, AnnotationDefect? defect)
    {
        var verdict = SpanReadingCheck.Judge(Version, Of([.. Enumerable.Range(0, count).Select(start => Span(start, start + 1))]));

        Assert.Equal((defect, defect is null ? (int?)count : null), (verdict.Defect, verdict.Labels?.Count));
    }

    [Fact]
    public void UnknownCategoryOfASpanIsNamed()
    {
        var reason = AnnotationCheck.UnknownCategoryReason(Version, "zqx-dominio", Of(Span(0, 4), Span(5, 9) with { Categories = ["zqx-cat-x"] }));

        Assert.Equal("a categoria 'zqx-cat-x' não está na taxonomia em vigor do domínio 'zqx-dominio'; nada foi gravado", reason);
    }

    private static AnnotationRequest Of(params LabelledSpan[] spans) => new() { Item = 1, Spans = spans };

    private static TaxonomyCategory Category(string id, string key) => new(id, "rótulo " + id, "definição " + id, [], [], key);

    private static LabelledSpan Span(int start, int end) => new(start, end) { Categories = ["zqx-cat-b"], Principals = ["zqx-cat-b"], Axes = High };
}
