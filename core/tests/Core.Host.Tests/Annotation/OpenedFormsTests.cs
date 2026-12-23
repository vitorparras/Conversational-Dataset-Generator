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

        var first = opened.RecordOnceAsync("zqx", RecordAsync);
        var second = opened.RecordOnceAsync("zqx", RecordAsync);
        Assert.False(opened.Recorded);
        held.SetResult(Recorded);

        Assert.Equal([Recorded, Recorded, Recorded], [await first, await second, await opened.RecordOnceAsync("zqx", RecordAsync)]);
        Assert.True(opened.Recorded);
        Assert.Equal(1, written);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OpeningTellsTheLevelItRecorded(bool whole)
    {
        var opened = new OpenedForm("zqx-ficha");
        var row = new AnnotationRow(2, 1, "zqx-versao", whole ? null : 3) { Scope = new(3, 3, false, 0), BatchId = whole ? 7 : null };

        _ = await opened.RecordOnceAsync("zqx", () => Task.FromResult(new MarkingAnswer(null, new AnnotationResult(AnnotationOutcome.NotRecorded)) { Row = row }));
        var before = opened.RecordedWhole;
        _ = await opened.RecordOnceAsync("zqx", () => Task.FromResult(Recorded with { Row = row }));

        Assert.Null(before);
        Assert.Equal(whole, opened.RecordedWhole);
    }

    [Fact]
    public async Task WhatWroteNothingOrFailedCanBeSentAgain()
    {
        var opened = new OpenedForm("zqx-ficha");

        _ = await opened.RecordOnceAsync("zqx", () => Task.FromResult(new MarkingAnswer(AnnotationDefect.PrincipalMissing, null)));
        _ = await opened.RecordOnceAsync("zqx", () => Task.FromResult(new MarkingAnswer(null, new AnnotationResult(AnnotationOutcome.NotRecorded))));
        _ = await Assert.ThrowsAsync<TimeoutException>(() => opened.RecordOnceAsync("zqx", () => Task.FromException<MarkingAnswer>(new TimeoutException())));
        Assert.False(opened.Recorded);

        Assert.Equal(Recorded, await opened.RecordOnceAsync("zqx", () => Task.FromResult(Recorded)));
        Assert.True(opened.Recorded);
    }

    [Fact]
    public async Task AnotherContentSharesWhatTheFirstRecordedWhichKeepsItsOwnName()
    {
        var opened = new OpenedForm("zqx-ficha");
        var held = new TaskCompletionSource<MarkingAnswer>();

        var first = opened.RecordOnceAsync("zqx-um", () => held.Task);
        var other = opened.RecordOnceAsync("zqx-dois", () => throw new InvalidOperationException("The opening recorded already."));
        held.SetResult(Recorded);

        Assert.Equal([Recorded, Recorded], [await first, await other]);
        Assert.Equal("zqx-um", opened.Content);
    }

    [Fact]
    public async Task AnotherContentRecordsItsOwnWhenTheFirstWroteNothing()
    {
        var opened = new OpenedForm("zqx-ficha");
        var held = new TaskCompletionSource<MarkingAnswer>();
        var refused = new MarkingAnswer(AnnotationDefect.PrincipalMissing, null);

        var first = opened.RecordOnceAsync("zqx-um", () => held.Task);
        var other = opened.RecordOnceAsync("zqx-dois", () => Task.FromResult(Recorded));
        held.SetResult(refused);

        Assert.Equal([refused, Recorded], [await first, await other]);
        Assert.Equal("zqx-dois", opened.Content);
    }

    [Fact]
    public async Task ThreeContentsAtOnceNeverShareTheRefusalOfTheFirst()
    {
        // Which sending goes on first is up to the runtime, so every order has many chances to happen.
        for (var round = 0; round < 2000; round++)
        {
            var opened = new OpenedForm("zqx-ficha");
            var held = new TaskCompletionSource<MarkingAnswer>();

            var first = opened.RecordOnceAsync("zqx-um", () => held.Task);
            var second = opened.RecordOnceAsync("zqx-dois", () => Task.FromResult(Recorded));
            var third = opened.RecordOnceAsync("zqx-tres", () => Task.FromResult(Recorded));
            held.SetResult(new MarkingAnswer(AnnotationDefect.PrincipalMissing, null));

            Assert.Equal([Recorded, Recorded], [await second, await third]);
            Assert.Equal(AnnotationDefect.PrincipalMissing, (await first).Defect);
        }
    }

    [Fact]
    public async Task AnotherContentRecordsItsOwnWhenTheFirstFailed()
    {
        var opened = new OpenedForm("zqx-ficha");
        var held = new TaskCompletionSource<MarkingAnswer>();

        var first = opened.RecordOnceAsync("zqx-um", () => held.Task);
        var other = opened.RecordOnceAsync("zqx-dois", () => Task.FromResult(Recorded));
        held.SetException(new TimeoutException());

        Assert.Equal(Recorded, await other);
        _ = await Assert.ThrowsAsync<TimeoutException>(() => first);
    }

    [Fact]
    public async Task OnlyTheOpeningThatRecordedSaysSoAndOnlyToItsPerson()
    {
        var forms = new OpenedForms(clock);
        var (sent, unsent) = (forms.Open(Target, "zqx-ficha"), forms.Open(Target, "zqx-outra"));
        _ = await Assert.IsType<OpenedForm>(forms.Of(sent, Target)).RecordOnceAsync("zqx-um", () => Task.FromResult(Recorded));

        Assert.True(forms.HasRecorded(sent, Target.Reader));
        Assert.False(forms.HasRecorded(sent, reader: 9));
        Assert.All(new[] { unsent, "zqx-forjada", "", null }, opening => Assert.False(forms.HasRecorded(opening, Target.Reader)));
    }

    [Fact]
    public void NoticeIsToldOnlyToItsPersonOnlyAsItselfAndUntilItExpires()
    {
        var forms = new OpenedForms(clock);
        var proof = forms.Told("zqx-aviso", Target.Reader);
        var opening = forms.Open(Target, "zqx-ficha");

        var told = forms.Tells("zqx-aviso", proof, Target.Reader);
        var others = new[] { opening, "zqx-forjada", "", null }.Select(one => forms.Tells("zqx-aviso", one, Target.Reader)).ToArray();
        var (ofAnother, another) = (forms.Tells("zqx-aviso", proof, reader: 9), forms.Tells("zqx-outro", proof, Target.Reader));
        clock.Advance(TimeSpan.FromHours(8));

        Assert.True(told);
        Assert.DoesNotContain(true, others);
        Assert.Equal((false, false), (ofAnother, another));
        Assert.False(forms.Tells("zqx-aviso", proof, Target.Reader));
    }

    [Fact]
    public async Task ItemRecordedFromAnotherOpeningIsKnownToItsPersonAlone()
    {
        var forms = new OpenedForms(clock);
        var (sent, unsent) = (forms.Open(Target, "zqx-ficha"), forms.Open(Target, "zqx-outra"));
        var before = await forms.RecordedAsync(unsent, Target);
        var recorded = new TaskCompletionSource<MarkingAnswer>();
        _ = Assert.IsType<OpenedForm>(forms.Of(sent, Target)).RecordOnceAsync("zqx-um", () => recorded.Task);

        var asked = forms.RecordedAsync(unsent, Target);
        recorded.SetResult(Recorded);

        Assert.Null(before);
        Assert.Equal(sent, await asked);
        Assert.Equal(sent, await forms.RecordedAsync("zqx-forjada", Target));
        Assert.Null(await forms.RecordedAsync(sent, Target with { Reader = 9 }));
        Assert.Null(await forms.RecordedAsync(sent, Target with { Item = 9 }));
    }

    [Fact]
    public async Task OpeningSentAgainIsTheOneThatRecordedThoughAnotherDidBefore()
    {
        var forms = new OpenedForms(clock);
        string[] openings = [forms.Open(Target, "zqx-ficha"), forms.Open(Target, "zqx-outra")];
        foreach (var opening in openings)
        {
            _ = await Assert.IsType<OpenedForm>(forms.Of(opening, Target)).RecordOnceAsync("zqx-um", () => Task.FromResult(Recorded));
        }

        Assert.Equal(openings[1], await forms.RecordedAsync(openings[1], Target));
    }

    [Fact]
    public async Task WholeMaterialRecordedFromAnotherOpeningIsNoRecordingOfTheItem()
    {
        var forms = new OpenedForms(clock);
        var (sent, unsent) = (forms.Open(Target, "zqx-ficha"), forms.Open(Target, "zqx-outra"));
        var row = new AnnotationRow(2, 1, "zqx-versao", null) { Scope = new(3, 3, false, 0), BatchId = 4 };
        _ = await Assert.IsType<OpenedForm>(forms.Of(sent, Target)).RecordOnceAsync("zqx-um", () => Task.FromResult(Recorded with { Row = row }));

        Assert.Null(await forms.RecordedAsync(unsent, Target));
        Assert.Equal(sent, await forms.RecordedAsync(sent, Target));
    }

    [Fact]
    public async Task OpeningThatRecordedSaysSoUntilItExpires()
    {
        var forms = new OpenedForms(clock);
        var sent = forms.Open(Target, "zqx-ficha");
        _ = await Assert.IsType<OpenedForm>(forms.Of(sent, Target)).RecordOnceAsync("zqx-um", () => Task.FromResult(Recorded));
        clock.Advance(TimeSpan.FromHours(8));

        Assert.False(forms.HasRecorded(sent, Target.Reader));
    }

    [Fact]
    public async Task ReadingWaitsForTheOneOfThePersonOnTheMaterialAndForNoOther()
    {
        var forms = new OpenedForms(clock);
        var (first, started) = (new TaskCompletionSource<int>(), new List<string>());
        Task<int> Started(string name, Task<int> read)
        {
            started.Add(name);
            return read;
        }

        var before = forms.ReadingAsync(1, 3, () => Started("antes", first.Task));
        var after = forms.ReadingAsync(1, 3, () => Started("depois", Task.FromResult(2)));
        _ = await forms.ReadingAsync(9, 3, () => Started("outra pessoa", Task.FromResult(0)));
        _ = await forms.ReadingAsync(1, 9, () => Started("outro material", Task.FromResult(0)));
        _ = await forms.KeepingAsync(1, 3, () => Started("rascunho", Task.FromResult(0)));
        Assert.Equal(["antes", "outra pessoa", "outro material", "rascunho"], started);

        first.SetResult(1);

        Assert.Equal((1, 2), (await before, await after));
    }
}
