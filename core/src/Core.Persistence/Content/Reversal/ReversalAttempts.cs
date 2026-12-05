using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Npgsql;

namespace Core.Persistence.Content.Reversal;

/// <summary>Runs an act on a request in a serializable transaction with its event, again after a pause while it conflicts with another, up to three times.</summary>
internal static class ReversalAttempts
{
    /// <summary>How many times an act that conflicts with another is run, the first included.</summary>
    internal const int Attempts = 3;

    /// <summary>
    /// The wait before an act that conflicted runs again: the other writer may be finishing its commit, and while it is not yet seen a try at once meets the same conflict.
    /// </summary>
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(200);

    /// <summary>The <see cref="Attempts" /> attempts, pausing on the clock given between two.</summary>
    internal static RetryPlan Plan(TimeProvider time) => new(Attempts, cancellationToken => Task.Delay(Pause, time, cancellationToken));

    /// <summary>Runs the act until it is not a conflict with another, up to three times, pausing on the clock given between tries.</summary>
    internal static Task<ReversalResult> RetriedAsync(
        NpgsqlDataSource dataSource, Func<CustodyScope, Task<(ReversalResult, CustodyEvent?)>> act, TimeProvider time, CancellationToken cancellationToken) =>
        ConflictRetry.RunAsync(() => OnceAsync(dataSource, act, cancellationToken), result => result.Refusal?.Outcome == CustodyOutcome.Conflict, Plan(time), cancellationToken);

    /// <summary>Runs the act and records the event it asks for, which commits it; an act that asks for none writes nothing.</summary>
    private static async Task<ReversalResult> OnceAsync(
        NpgsqlDataSource dataSource, Func<CustodyScope, Task<(ReversalResult, CustodyEvent?)>> act, CancellationToken cancellationToken)
    {
        var answer = new ReversalResult(ReversalOutcome.NotRecorded);
        try
        {
            var recorded = await CustodyTransaction.RunAsync(dataSource, async scope =>
            {
                (answer, var pending) = await act(scope).ConfigureAwait(false);
                return pending is null
                    ? null
                    : await CustodyAppend.CommitIfAppendedAsync(scope, await CustodyAppend.AppendAsync(scope, pending, cancellationToken).ConfigureAwait(false), cancellationToken)
                        .ConfigureAwait(false);
            }, cancellationToken).ConfigureAwait(false);
            return recorded is null or { Outcome: CustodyOutcome.Appended } ? answer : new ReversalResult(ReversalOutcome.NotRecorded) { Refusal = recorded };
        }
        catch (PostgresException failed) when (failed.SqlState == PostgresErrorCodes.DeadlockDetected)
        {
            // Two authorizations of one request written at once each wait on the other's term; the database ends one, which runs again and meets the other committed.
            return new ReversalResult(ReversalOutcome.NotRecorded) { Refusal = CustodyRefusals.Conflict() };
        }
        catch (PostgresException failed) when (failed.SqlState == CustodyStatements.ChainBrokenSqlState)
        {
            return new ReversalResult(ReversalOutcome.NotRecorded) { Refusal = CustodyRefusals.ChainBroken() };
        }
        catch (PostgresException failed) when (RefusalOf(failed) is { } outcome)
        {
            // The database refuses what another, committed first, made otherwise, and what a writer that does not judge asks.
            return new ReversalResult(outcome);
        }
    }

    /// <summary>
    /// The outcome a refusal of the reversal by the database names, the second authorization in force met while it was still being written among them; none for any other
    /// failure, which is a defect.
    /// </summary>
    private static ReversalOutcome? RefusalOf(PostgresException failed) => (failed.SqlState, failed.ConstraintName) switch
    {
        (CustodyStatements.ReversalSqlState, "reversal_authorization_term") => ReversalOutcome.TermInThePast,
        (CustodyStatements.ReversalSqlState, "reversal_authorization_longer_than_asked") => ReversalOutcome.LongerThanAsked,
        (CustodyStatements.ReversalSqlState, "reversal_authorization_self") => ReversalOutcome.OwnRequest,
        (CustodyStatements.ReversalSqlState, "reversal_authorization_closed") => ReversalOutcome.Closed,
        (PostgresErrorCodes.ExclusionViolation, "reversal_authorization_one_in_force") => ReversalOutcome.Closed,
        (CustodyStatements.ReversalSqlState, "reversal_revelation_in_force") => ReversalOutcome.Expired,
        _ => null,
    };
}
