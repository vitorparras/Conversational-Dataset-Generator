using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;

namespace Core.Host.Endpoints;

/// <summary>
/// The refusal of a route that exists as the chain keeps it: an event of the person of the session, with the reason and the template of the route, at most one of a person, a route and a
/// reason each minute (<see cref="RefusalMinute"/>). A refusal the chain does not take leaves a line of the log with how the chain answered, and never the person.
/// </summary>
internal sealed class RefusalRecord
{
    /// <summary>How long a refusal waits on the writing of another of the same person, route and reason before it gives up and goes only to the log.</summary>
    internal static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    private static readonly RetryPlan Retries = new(3, _ => Task.CompletedTask);

    private readonly CustodyChain chain;
    private readonly RefusalMinute minute;
    private readonly TimeProvider time;

    internal RefusalRecord(CustodyChain chain, RefusalMinute minute, TimeProvider time)
    {
        this.chain = chain;
        this.minute = minute;
        this.time = time;
    }

    /// <summary>
    /// Records the refusal, unless one of the same person, route and reason went to the chain less than a minute ago; the log is the one of the gate that refused. A refusal the chain
    /// did not take, or that failed to reach it, leaves its minute to the one that waits on it, or to the next.
    /// </summary>
    internal async Task RecordAsync(long subject, AccessRefusal reason, string route, ILogger log)
    {
        // The minute is held while the chain writes, so two refusals at once do not both go; the one that waits goes if the chain did not take this one, and gives up after WaitLimit.
        var now = time.GetUtcNow();
        using var deadline = new CancellationTokenSource(WaitLimit, time);
        if (!await minute.AdmitsAsync(subject, route, reason, now, deadline.Token).ConfigureAwait(false))
        {
            return;
        }

        var appended = false;
        try
        {
            // Not the token of the request: a client that drops the connection does not take its refusal out of the chain.
            var result = await ConflictRetry.RunAsync(
                () => chain.AppendAsync(CustodyEvent.AccessRefused(subject, ChainReasonOf(reason), route), CancellationToken.None),
                attempt => attempt.Outcome == CustodyOutcome.Conflict,
                Retries,
                CancellationToken.None).ConfigureAwait(false);
            appended = result.Outcome == CustodyOutcome.Appended;
            if (!appended)
            {
                log.RefusalNotRecorded(result.Outcome, reason, route);
            }
        }
        finally
        {
            minute.Settle(subject, route, reason, now, appended);
        }
    }

    private static CustodyReason ChainReasonOf(AccessRefusal reason) => reason switch
    {
        AccessRefusal.NotReached => CustodyReason.RouteNotReached,
        AccessRefusal.NoAccessDeclared => CustodyReason.NoAccessDeclared,
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "Only a route not reached or one that declares no access goes to the chain."),
    };
}
