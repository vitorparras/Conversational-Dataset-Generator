using Core.Annotation;
using Core.Host.Endpoints;
using Core.Host.Marking;
using Core.Persistence.Content;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Time.Testing;

namespace Core.Host.Tests.Annotation;

/// <summary>The openings of the form on the screen: each of the person, domain and item it was shown to, known for a working day, and recording at most one annotation.</summary>
public sealed class OpenedFormsTests
{
    private static readonly ServedForm Target = new(1, 2, 3);

    private static readonly MarkingAnswer Recorded = new(null, new AnnotationResult(AnnotationOutcome.Recorded) { Id = 7 });

    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero));

    [Fact]
    public void OpeningIsKnownUntilItsTermAndNeverAfter()
    {
        var forms = new OpenedForms(clock);
        var opening = forms.Open(Target, "zqx-ficha");

        clock.Advance(TimeSpan.FromHours(8) - TimeSpan.FromSeconds(1));
        var before = forms.Of(opening, Target);
        clock.Advance(TimeSpan.FromSeconds(1));
        var after = forms.Of(opening, Target);

        Assert.Equal("zqx-ficha", before?.Load);
        Assert.Null(after);
    }

    [Theory]
    [InlineData(9, 2, 3)]
    [InlineData(1, 9, 3)]
    [InlineData(1, 2, 9)]
    public void OpeningOfAnotherPersonDomainOrItemIsUnknown(long reader, int domain, long item)
    {
        var forms = new OpenedForms(clock);

        Assert.Null(forms.Of(forms.Open(Target, "zqx-ficha"), new ServedForm(reader, domain, item)));
    }

    [Fact]
    public void OpeningPastTheLimitDropsTheOldestOfThePersonAlone()
    {
        var forms = new OpenedForms(clock);
        var another = new ServedForm(9, 2, 3);
        var ofAnother = forms.Open(another, "zqx-ficha");

        string[] openings = [.. Enumerable.Range(0, 101).Select(_ => forms.Open(Target, "zqx-ficha"))];

        Assert.Equal([openings[0]], openings.Where(opening => forms.Of(opening, Target) is null));
        Assert.NotNull(forms.Of(ofAnother, another));
    }

    [Fact]
    public async Task PageWaitsForTheDraftOfItsItemBeingKeptAndForNoOther()
    {
        var forms = new OpenedForms(clock);
        var kept = new TaskCompletionSource<int>();

        var keeping = forms.KeepingAsync(1, 3, () => kept.Task);
        var page = forms.KeptAsync(Target, TestContext.Current.CancellationToken);
        var ofAnother = forms.KeptAsync(Target with { Item = 9 }, TestContext.Current.CancellationToken);

        Assert.Equal((false, true), (page.IsCompleted, ofAnother.IsCompleted));
        kept.SetResult(7);
        await page;
        Assert.Equal(7, await keeping);
        Assert.True(forms.KeptAsync(Target, TestContext.Current.CancellationToken).IsCompleted);
    }

    [Fact]
    public async Task PageGoesOnWhenTheDraftItWaitsForFails()
    {
        var forms = new OpenedForms(clock);
        var kept = new TaskCompletionSource<int>();
        var keeping = forms.KeepingAsync(1, 3, () => kept.Task);
        var page = forms.KeptAsync(Target, TestContext.Current.CancellationToken);

        kept.SetException(new InvalidOperationException("zqx"));

        await page;
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => keeping);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DraftIsKeptOnlyAfterTheOneOfItsItemThatCameBeforeIt(bool failed)
    {
        var forms = new OpenedForms(clock);
        var (first, started) = (new TaskCompletionSource<int>(), new List<string>());
        Task<int> Started(string name, Task<int> keep)
        {
            started.Add(name);
            return keep;
        }

        var before = forms.KeepingAsync(1, 3, () => Started("antes", first.Task));
        var after = forms.KeepingAsync(1, 3, () => Started("depois", Task.FromResult(2)));
        _ = await forms.KeepingAsync(1, 9, () => Started("outro", Task.FromResult(9)));

        Assert.Equal(["antes", "outro"], started);
        if (failed)
        {
            first.SetException(new InvalidOperationException("zqx"));
            _ = await Assert.ThrowsAsync<InvalidOperationException>(() => before);
        }
        else
        {
            first.SetResult(1);
        }

        Assert.Equal(2, await after);
        Assert.Equal(["antes", "outro", "depois"], started);
    }

    [Fact]
    public async Task DraftWaitsForTheOneBeforeItAfterAnEarlierOneEnds()
    {
        var forms = new OpenedForms(clock);
        var (first, second) = (new TaskCompletionSource<int>(), new TaskCompletionSource<int>());
        var earlier = forms.KeepingAsync(1, 3, () => first.Task);
        var before = forms.KeepingAsync(1, 3, () => second.Task);
        first.SetResult(1);
        _ = await earlier;

        var last = forms.KeepingAsync(1, 3, () => Task.FromResult(second.Task.IsCompleted));
        second.SetResult(2);

        Assert.Equal(2, await before);
        Assert.True(await last);
    }

    [Fact]
    public async Task PageWaitsAlsoForTheDraftThatComesWhileItWaits()
    {
        var forms = new OpenedForms(clock);
        var (first, second) = (new TaskCompletionSource<int>(), new TaskCompletionSource<int>());
        var earlier = forms.KeepingAsync(1, 3, () => first.Task);
        var page = forms.KeptAsync(Target, TestContext.Current.CancellationToken);
        var later = forms.KeepingAsync(1, 3, () => second.Task);

        first.SetResult(1);
        _ = await earlier;

        _ = await Assert.ThrowsAsync<TimeoutException>(() => page.WaitAsync(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken));
        second.SetResult(2);
        _ = await later;
        await page;
    }

    [Fact]
    public async Task DraftThePageGaveUpWhileItWaitedIsNotKept()
    {
        var sources = new MarkingSources(Opened: new OpenedForms(clock));
        var before = new TaskCompletionSource<int>();
        using var page = new CancellationTokenSource();
        _ = sources.Opened!.KeepingAsync(1, 3, () => before.Task);
        var givenUp = MarkingDraftEndpoint.KeepSentAsync(sources, Target, FormCollection.Empty, page.Token);

        await page.CancelAsync();
        before.SetResult(1);

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => givenUp);
    }

    [Fact]
    public void OpeningNeverTellsTheLoad()
    {
        var forms = new OpenedForms(clock);

        Assert.DoesNotContain("zqx-ficha", forms.Open(Target, "zqx-ficha"), StringComparison.Ordinal);
        Assert.Null(forms.Of("zqx-ficha", Target));
        Assert.Null(forms.Of(null, Target));
    }

    [Fact]
    public async Task TwoSendingsAtOnceAndOneAfterRecordOnce()
    {
        var opened = new OpenedForm("zqx-ficha");
        var written = 0;
        var held = new TaskCompletionSource<MarkingAnswer>();
        Task<MarkingAnswer> RecordAsync()
        {
            written++;
            return held.Task;
        }

        var first = opened.RecordOnceAsync(RecordAsync);
        var second = opened.RecordOnceAsync(RecordAsync);
        Assert.False(opened.Recorded);
        held.SetResult(Recorded);

        Assert.Equal([Recorded, Recorded, Recorded], [await first, await second, await opened.RecordOnceAsync(RecordAsync)]);
        Assert.True(opened.Recorded);
        Assert.Equal(1, written);
    }

    [Fact]
    public async Task WhatWroteNothingOrFailedCanBeSentAgain()
    {
        var opened = new OpenedForm("zqx-ficha");

        _ = await opened.RecordOnceAsync(() => Task.FromResult(new MarkingAnswer(AnnotationDefect.PrincipalMissing, null)));
        _ = await opened.RecordOnceAsync(() => Task.FromResult(new MarkingAnswer(null, new AnnotationResult(AnnotationOutcome.NotRecorded))));
        _ = await Assert.ThrowsAsync<TimeoutException>(() => opened.RecordOnceAsync(() => Task.FromException<MarkingAnswer>(new TimeoutException())));
        Assert.False(opened.Recorded);

        Assert.Equal(Recorded, await opened.RecordOnceAsync(() => Task.FromResult(Recorded)));
        Assert.True(opened.Recorded);
    }
}
