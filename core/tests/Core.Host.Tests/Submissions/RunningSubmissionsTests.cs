using Core.Host.Submissions;
using Core.Persistence.Ingestion;

namespace Core.Host.Tests.Submissions;

/// <summary>
/// The list of the submissions the process is taking in: it tells a batch still being written from one whose submission stopped, and in doubt says it is being written, so that no batch
/// that is still being written is offered to be rejected.
/// </summary>
public sealed class RunningSubmissionsTests
{
    [Fact]
    public void ABatchThatWaitsForNoSubmissionEndedWhateverTheListHolds()
    {
        var running = new RunningSubmissions();
        using var run = running.Start();
        run.Opened(1);

        Assert.Equal(SubmissionStanding.Ended, running.Look().Of(Entry(1, unfinished: false)));
    }

    [Fact]
    public void AfterARestartTheListIsEmptyAndABatchLeftInTheMiddleIsInterrupted() =>
        Assert.Equal(SubmissionStanding.Interrupted, new RunningSubmissions().Look().Of(Entry(1)));

    [Fact]
    public void WithTwoSubmissionsAtOnceEachBatchIsBeingWrittenUntilItsOwnEnds()
    {
        var running = new RunningSubmissions();
        using var staying = running.Start();
        staying.Opened(1);
        var leaving = running.Start();
        leaving.Opened(2);
        var both = running.Look();
        leaving.Dispose();
        var one = running.Look();

        Assert.Equal((SubmissionStanding.Recording, SubmissionStanding.Recording, SubmissionStanding.Interrupted), (both.Of(Entry(1)), both.Of(Entry(2)), both.Of(Entry(3))));
        Assert.Equal((SubmissionStanding.Recording, SubmissionStanding.Interrupted), (one.Of(Entry(1)), one.Of(Entry(2))));
    }

    [Fact]
    public void WhileASubmissionHasNotSaidItsBatchNoBatchIsInterrupted()
    {
        var running = new RunningSubmissions();
        using var run = running.Start();
        var opening = running.Look();
        run.Opened(1);

        Assert.Equal(SubmissionStanding.Recording, opening.Of(Entry(2)));
        Assert.Equal(SubmissionStanding.Interrupted, running.Look().Of(Entry(2)));
    }

    [Fact]
    public void ASubmissionThatBeganAfterTheListWasTakenLeavesTheBatchInDoubtBeingWritten()
    {
        var running = new RunningSubmissions();
        var taken = running.Look();
        running.Start().Dispose();

        Assert.Equal(SubmissionStanding.Recording, taken.Of(Entry(1)));
        Assert.Equal(SubmissionStanding.Interrupted, running.Look().Of(Entry(1)));
    }

    private static BatchEntry Entry(long id, bool unfinished = true) =>
        new() { Id = id, DomainId = 1, State = BatchState.Open, SubmittedBy = 1, SubmittedAt = DateTimeOffset.UnixEpoch, Unfinished = unfinished };
}
