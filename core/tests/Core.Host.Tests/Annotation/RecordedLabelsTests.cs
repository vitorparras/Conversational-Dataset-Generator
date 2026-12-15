using Core.Host.Marking;
using Core.Persistence.Content;

namespace Core.Host.Tests.Annotation;

/// <summary>What one load of the form recorded: one annotation for each content, whoever sends it first, and nothing kept of what wrote nothing.</summary>
public sealed class RecordedLabelsTests
{
    private static readonly AnnotationRow Row = new(2, 1, "zqx-versao", 3) { Categories = "zqx-cat-a" };

    private static readonly MarkingAnswer Recorded = new(null, new AnnotationResult(AnnotationOutcome.Recorded) { Id = 7 });

    private readonly RecordedLabels labels = new();

    private int written;

    [Fact]
    public async Task SameAnnotationAtOnceAndAfterIsWrittenOnce()
    {
        var held = new TaskCompletionSource<MarkingAnswer>();

        var first = labels.RecordOnceAsync(Row, () => WriteAsync(held.Task));
        var second = labels.RecordOnceAsync(Row with { }, () => WriteAsync(held.Task));
        held.SetResult(Recorded);

        Assert.Equal([Recorded, Recorded, Recorded], [await first, await second, await labels.RecordOnceAsync(Row, () => WriteAsync(held.Task))]);
        Assert.Equal(1, written);
    }

    [Fact]
    public async Task AnotherContentIsAnotherAnnotation()
    {
        _ = await labels.RecordOnceAsync(Row, () => WriteAsync(Task.FromResult(Recorded)));
        _ = await labels.RecordOnceAsync(Row with { Categories = "zqx-cat-b" }, () => WriteAsync(Task.FromResult(Recorded)));

        Assert.Equal(2, written);
    }

    [Fact]
    public async Task WhatWroteNothingOrFailedCanBeSentAgain()
    {
        var unwritten = new MarkingAnswer(null, new AnnotationResult(AnnotationOutcome.NotRecorded));

        var refused = await labels.RecordOnceAsync(Row, () => WriteAsync(Task.FromResult(unwritten)));
        _ = await Assert.ThrowsAsync<TimeoutException>(() => labels.RecordOnceAsync(Row, () => WriteAsync(Task.FromException<MarkingAnswer>(new TimeoutException()))));
        var recorded = await labels.RecordOnceAsync(Row, () => WriteAsync(Task.FromResult(Recorded)));

        Assert.Equal((unwritten, Recorded, 3), (refused, recorded, written));
    }

    private Task<MarkingAnswer> WriteAsync(Task<MarkingAnswer> answer)
    {
        _ = Interlocked.Increment(ref written);
        return answer;
    }
}
