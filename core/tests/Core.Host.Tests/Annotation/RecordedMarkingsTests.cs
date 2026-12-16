using Core.Annotation;
using Core.Host.Marking;
using Core.Persistence.Content;

namespace Core.Host.Tests.Annotation;

/// <summary>What one load of the form recorded: one annotation for each content, whoever sends it first, and nothing kept of what wrote nothing.</summary>
public sealed class RecordedMarkingsTests
{
    private static readonly AnnotationRow Row = new(2, 1, "zqx-versao", 3) { Categories = "zqx-cat-a", Scope = new(3, 6, false, 0) };

    private static readonly MarkingAnswer Recorded = new(null, new AnnotationResult(AnnotationOutcome.Recorded) { Id = 7 });

    private readonly RecordedMarkings markings = new();

    private int written;

    [Fact]
    public async Task SameAnnotationAtOnceAndAfterIsWrittenOnce()
    {
        var held = new TaskCompletionSource<MarkingAnswer>();

        var first = markings.RecordOnceAsync(Row, null, () => WriteAsync(held.Task));
        var second = markings.RecordOnceAsync(Row with { }, null, () => WriteAsync(held.Task));
        held.SetResult(Recorded);

        Assert.Equal([Recorded, Recorded, Recorded], [await first, await second, await markings.RecordOnceAsync(Row, null, () => WriteAsync(held.Task))]);
        Assert.Equal(1, written);
    }

    [Fact]
    public async Task SameAnnotationSentAfterMoreWasReadIsWrittenOnce()
    {
        _ = await markings.RecordOnceAsync(Row, null, () => WriteAsync(Task.FromResult(Recorded)));
        var again = await markings.RecordOnceAsync(Row with { Scope = new(3, 6, true, 5) }, null, () => WriteAsync(Task.FromResult(Recorded)));

        Assert.Equal((Recorded, 1), (again, written));
    }

    [Fact]
    public async Task AnotherContentIsAnotherAnnotation()
    {
        _ = await markings.RecordOnceAsync(Row, null, () => WriteAsync(Task.FromResult(Recorded)));
        _ = await markings.RecordOnceAsync(Row with { Categories = "zqx-cat-b" }, null, () => WriteAsync(Task.FromResult(Recorded)));

        Assert.Equal(2, written);
    }

    [Fact]
    public async Task WhatWroteNothingOrFailedCanBeSentAgain()
    {
        var unwritten = new MarkingAnswer(null, new AnnotationResult(AnnotationOutcome.NotRecorded));

        var refused = await markings.RecordOnceAsync(Row, null, () => WriteAsync(Task.FromResult(unwritten)));
        _ = await Assert.ThrowsAsync<TimeoutException>(() => markings.RecordOnceAsync(Row, null, () => WriteAsync(Task.FromException<MarkingAnswer>(new TimeoutException()))));
        var recorded = await markings.RecordOnceAsync(Row, null, () => WriteAsync(Task.FromResult(Recorded)));

        Assert.Equal((unwritten, Recorded, 3), (refused, recorded, written));
    }

    [Fact]
    public async Task AnotherSelectionIsAnotherAnnotation()
    {
        _ = await markings.RecordOnceAsync(Row, new SelectedSpan(0, 3), () => WriteAsync(Task.FromResult(Recorded)));
        _ = await markings.RecordOnceAsync(Row, new SelectedSpan(0, 4), () => WriteAsync(Task.FromResult(Recorded)));
        _ = await markings.RecordOnceAsync(Row, new SelectedSpan(0, 3), () => WriteAsync(Task.FromResult(Recorded)));

        Assert.Equal(2, written);
    }

    [Fact]
    public async Task PastTheLimitTheOldestRecordedIsForgottenAndNeverTheOneUnderWay()
    {
        var held = new TaskCompletionSource<MarkingAnswer>();
        var underWay = markings.RecordOnceAsync(Numbered(0), null, () => WriteAsync(held.Task));
        foreach (var number in Enumerable.Range(1, 99))
        {
            _ = await markings.RecordOnceAsync(Numbered(number), null, () => WriteAsync(Task.FromResult(Recorded)));
        }

        Assert.NotNull(markings.Of(Numbered(1), null));
        _ = await markings.RecordOnceAsync(Numbered(100), null, () => WriteAsync(Task.FromResult(Recorded)));

        Assert.Equal([1], Enumerable.Range(0, 101).Where(number => markings.Of(Numbered(number), null) is null));
        held.SetResult(Recorded);
        Assert.Equal(Recorded, await underWay);
    }

    private static AnnotationRow Numbered(int number) => Row with { Categories = $"zqx-cat-{number}" };

    private Task<MarkingAnswer> WriteAsync(Task<MarkingAnswer> answer)
    {
        _ = Interlocked.Increment(ref written);
        return answer;
    }
}
