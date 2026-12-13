using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;

namespace Core.Host.Endpoints;

/// <summary>
/// The refusal of a route that exists as the chain keeps it: an event of the person of the session, with the reason and the template of the route, at most one of a person, a route and a
/// reason each minute (<see cref="RefusalMinute"/>). A refusal the chain does not take leaves a line of the log with how the chain answered, and never the person.
/// </summary>
internal sealed class RefusalRecord
{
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

    /// <summary>Records the refusal, unless one of the same person, route and reason went to the chain less than a minute ago; the log is the one of the gate that refused.</summary>
    internal async Task RecordAsync(long subject, AccessRefusal reason, string route, ILogger log)
    {
        // shortcut: the minute is taken before the chain answers, so a refusal the chain does not take keeps the others of that minute out too (the log says so); mark it after the write if that loss matters.
        if (!minute.Admits(subject, route, reason, time.GetUtcNow()))
        {
            return;
        }

        // Not the token of the request: a client that drops the connection does not take its refusal out of the chain.
        var result = await ConflictRetry.RunAsync(
            () => chain.AppendAsync(CustodyEvent.AccessRefused(subject, ChainReasonOf(reason), route), CancellationToken.None),
            appended => appended.Outcome == CustodyOutcome.Conflict,
            Retries,
            CancellationToken.None).ConfigureAwait(false);
        if (result.Outcome != CustodyOutcome.Appended)
        {
            log.RefusalNotRecorded(result.Outcome, reason, route);
        }
    }

    private static CustodyReason ChainReasonOf(AccessRefusal reason) => reason switch
    {
        AccessRefusal.NotReached => CustodyReason.RouteNotReached,
        AccessRefusal.NoAccessDeclared => CustodyReason.NoAccessDeclared,
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "Only a route not reached or one that declares no access goes to the chain."),
    };
}
