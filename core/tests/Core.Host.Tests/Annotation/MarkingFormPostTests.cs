using Core.Host.Endpoints;
using Core.Host.Marking;
using Core.Host.Screens;
using Core.Persistence.Content;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Core.Host.Tests.Annotation;

/// <summary>
/// What the form posted does with the draft once it records, apart from the database: the draft of the level recorded ends in the turn of the sendings, for every opening of the person on
/// the item, only once, even when the load of the form is lost on the way, and a failure while it ends goes to the log.
/// </summary>
public sealed class MarkingFormPostTests
{
    private static readonly MarkingAnswer Recorded = new(null, new AnnotationResult(AnnotationOutcome.Recorded));

    private static readonly ServedForm Target = new(1, 2, 3);

    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero));

    private readonly MarkingForms drafts;

    private readonly OpenedForms forms;

    private readonly ServedForm recorded = new(1, 2, 3);

    private readonly ServedForm other = new(1, 2, 3);

    private readonly string load;

    public MarkingFormPostTests()
    {
        (drafts, forms) = (new MarkingForms(clock), new OpenedForms(clock));
        foreach (var served in (ServedForm[])[recorded, other])
        {
            foreach (var level in (bool[])[false, true])
            {
                (served.Read.Of(level).Unkept, served.Read.Of(level).Support) = (true, "zqx-antes");
            }
        }

        load = drafts.Issue(recorded);
        _ = drafts.Issue(other);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RecordingEndsTheDraftOfItsLevelAlone(bool whole)
    {
        Sent(whole);
        Sent(!whole);

        var answer = await MarkingFormPost.EndingTheDraft(forms, drafts, Target, whole, load, null, () => Task.FromResult(Recorded))();
        await forms.KeptAsync(Target, TestContext.Current.CancellationToken);

        Assert.Equal(Recorded, answer);
        Assert.Equal((true, false), (Order(whole).Last is null, Order(!whole).Last is null));
        Assert.Equal((false, (string?)null), (other.Read.Of(whole).Unkept, other.Read.Of(whole).Support));
        Assert.Equal((true, "zqx-antes"), (other.Read.Of(!whole).Unkept, other.Read.Of(!whole).Support));
    }

    [Fact]
    public async Task WhatIsNotRecordedEndsNoDraft()
    {
        Sent(false);

        _ = await MarkingFormPost.EndingTheDraft(forms, drafts, Target, false, load, null, () => Task.FromResult(new MarkingAnswer(null, new AnnotationResult(AnnotationOutcome.ItemNotFound))))();
        await forms.KeptAsync(Target, TestContext.Current.CancellationToken);

        Assert.NotNull(Order(false).Last);
        Assert.Equal((true, "zqx-antes"), (other.Read.Of(false).Unkept, other.Read.Of(false).Support));
    }

    // The same page sent again shares the answer of the recording, and the draft another tab began since is not the one recorded.
    [Fact]
    public async Task SamePageSentAgainDoesNotEndTheDraftBegunSince()
    {
        var opened = new OpenedForm(load);
        _ = await opened.RecordOnceAsync("zqx-conteudo", MarkingFormPost.EndingTheDraft(forms, drafts, Target, false, load, null, () => Task.FromResult(Recorded)));
        await forms.KeptAsync(Target, TestContext.Current.CancellationToken);
        Sent(false);

        var again = await opened.RecordOnceAsync("zqx-conteudo", MarkingFormPost.EndingTheDraft(forms, drafts, Target, false, load, null, () => Task.FromResult(Recorded)));
        await forms.KeptAsync(Target, TestContext.Current.CancellationToken);

        Assert.Equal(Recorded, again);
        Assert.NotNull(Order(false).Last);
    }

    [Fact]
    public async Task DraftEndsWhenTheLoadIsLostWhileItRecords()
    {
        Sent(false);

        _ = await MarkingFormPost.EndingTheDraft(forms, drafts, Target, false, load, null, () =>
        {
            clock.Advance(TimeSpan.FromHours(8));
            return Task.FromResult(Recorded);
        })();
        await forms.KeptAsync(Target, TestContext.Current.CancellationToken);

        Assert.Null(drafts.Of(load, Target));
        Assert.Null(Order(false).Last);
    }

    [Fact]
    public async Task FailureWhileTheDraftEndsGoesToTheLogByItsTypeAlone()
    {
        using var log = new RecordedLog();

        await MarkingFormPost.LoggedAsync(Task.FromException(new InvalidOperationException("zqx-segredo")), log.CreateLogger("zqx"));

        var line = Assert.Single(log.Lines);
        Assert.Contains(typeof(InvalidOperationException).FullName!, line, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-segredo", line, StringComparison.Ordinal);
    }

    // Nobody waits for the end of the draft, so only the log tells that it failed.
    [Fact]
    public async Task RecordingIsAnsweredAndTheLogTellsThatItsDraftFailedToEnd()
    {
        using var log = new RecordedLog();
        var stopping = new StoppingClock { Now = clock.GetUtcNow() };
        var kept = new MarkingForms(stopping);
        var issued = kept.Issue(new ServedForm(1, 2, 3));

        var answer = await MarkingFormPost.EndingTheDraft(forms, kept, Target, false, issued, log.CreateLogger("zqx"), () =>
        {
            stopping.Now = null;
            return Task.FromResult(Recorded);
        })();
        await forms.KeptAsync(Target, TestContext.Current.CancellationToken);

        Assert.Equal(Recorded, answer);
        Assert.Contains(typeof(InvalidOperationException).FullName!, Assert.Single(log.Lines), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DraftEndedWithoutFailureWritesNothing()
    {
        using var log = new RecordedLog();

        await MarkingFormPost.LoggedAsync(Task.CompletedTask, log.CreateLogger("zqx"));

        Assert.Empty(log.Lines);
    }

    private DraftOrder Order(bool whole) => recorded.Read.Of(whole).Order;

    private void Sent(bool whole) => _ = Order(whole).Take(null, recorded.Read.Of(whole), MarkingForm.Marked.Nothing with { Whole = whole }, [7]);

    /// <summary>A clock that fails once it has no time to give.</summary>
    private sealed class StoppingClock : TimeProvider
    {
        internal DateTimeOffset? Now { get; set; }

        public override DateTimeOffset GetUtcNow() => Now ?? throw new InvalidOperationException("zqx-relogio");
    }
}
