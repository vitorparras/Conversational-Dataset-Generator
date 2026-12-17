using Xunit.Sdk;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>What should be waiting and has ended fails the test with the reason, and what still runs does not.</summary>
public sealed class ChainContentionTests
{
    [Fact]
    public void WhatEndedIsToldByItsStatus()
    {
        var failure = Assert.Throws<FailException>(() => ChainContention.FailIfEnded(Task.CompletedTask));

        Assert.Equal("It ended without waiting: RanToCompletion", failure.Message);
    }

    [Fact]
    public void WhatFailedIsToldByItsFailure()
    {
        var failure = Assert.Throws<FailException>(() => ChainContention.FailIfEnded(Task.FromException(new InvalidOperationException("zqx-recusa"))));

        Assert.Contains("zqx-recusa", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WhatStillRunsIsLeftRunning()
    {
        var running = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Assert.Null(Record.Exception(() => ChainContention.FailIfEnded(running.Task)));
    }
}
