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

        var first = markings.RecordOnceAsync(Row, () => WriteAsync(held.Task));
        var second = markings.RecordOnceAsync(Row with { }, () => WriteAsync(held.Task));
        held.SetResult(Recorded);

        Assert.Equal([Recorded, Recorded, Recorded], [await first, await second, await markings.RecordOnceAsync(Row, () => WriteAsync(held.Task))]);
        Assert.Equal(1, written);
    }

    [Fact]
    public async Task SameAnnotationSentAfterMoreWasReadIsWrittenOnce()
    {
        _ = await markings.RecordOnceAsync(Row, () => WriteAsync(Task.FromResult(Recorded)));
        var again = await markings.RecordOnceAsync(Row with { Scope = new(3, 6, true, 5) }, () => WriteAsync(Task.FromResult(Recorded)));

        Assert.Equal((Recorded, 1), (again, written));
    }

    [Fact]
    public async Task AnotherContentIsAnotherAnnotation()
    {
        _ = await markings.RecordOnceAsync(Row, () => WriteAsync(Task.FromResult(Recorded)));
        _ = await markings.RecordOnceAsync(Row with { Categories = "zqx-cat-b" }, () => WriteAsync(Task.FromResult(Recorded)));

        Assert.Equal(2, written);
    }

    [Fact]
    public async Task WhatWroteNothingOrFailedCanBeSentAgain()
    {
        var unwritten = new MarkingAnswer(null, new AnnotationResult(AnnotationOutcome.NotRecorded));

        var refused = await markings.RecordOnceAsync(Row, () => WriteAsync(Task.FromResult(unwritten)));
        _ = await Assert.ThrowsAsync<TimeoutException>(() => markings.RecordOnceAsync(Row, () => WriteAsync(Task.FromException<MarkingAnswer>(new TimeoutException()))));
        var recorded = await markings.RecordOnceAsync(Row, () => WriteAsync(Task.FromResult(Recorded)));

        Assert.Equal((unwritten, Recorded, 3), (refused, recorded, written));
    }

    private Task<MarkingAnswer> WriteAsync(Task<MarkingAnswer> answer)
    {
        _ = Interlocked.Increment(ref written);
        return answer;
    }
}
