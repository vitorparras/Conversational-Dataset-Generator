using Core.Persistence.Custody.Chain.Parameters;
using Npgsql;

namespace Core.Persistence.Custody.Chain.Append;

/// <summary>
/// What is done inside the transaction: the change and the event, in the order each caller asks for, the statement that adds the event, and the commit only when the event was added.
/// The transaction itself, and what a refusal of the server means, stay in <see cref="CustodyTransaction"/>.
/// </summary>
internal static class CustodyAppend
{
    internal static async Task<CustodyResult?> AfterAsync(CustodyScope scope, Func<CustodyScope, Task<CustodyEvent?>> change, CancellationToken cancellationToken)
    {
        var pending = await change(scope).ConfigureAwait(false);
        if (pending is null)
        {
            return null;
        }

        var result = await AppendAsync(scope, pending, cancellationToken).ConfigureAwait(false);
        return await CommitIfAppendedAsync(scope, result, cancellationToken).ConfigureAwait(false);
    }

    internal static async Task<CustodyResult?> BeforeAsync(CustodyScope scope, CustodyEvent pending, Func<CustodyScope, Task<bool>> change, CancellationToken cancellationToken)
    {
        var result = await AppendAsync(scope, pending, cancellationToken).ConfigureAwait(false);
        if (result.Outcome != CustodyOutcome.Appended)
        {
            return result;
        }

        return await change(scope).ConfigureAwait(false)
            ? await CommitIfAppendedAsync(scope, result, cancellationToken).ConfigureAwait(false)
            : null;
    }

    /// <summary>Adds the events in their order and commits only when every one was added; the first refusal is the answer, and null when there was none to add.</summary>
    internal static async Task<CustodyResult?> AllAsync(CustodyScope scope, IReadOnlyList<CustodyEvent> pending, CancellationToken cancellationToken)
    {
        CustodyResult? last = null;
        foreach (var one in pending)
        {
            last = await AppendAsync(scope, one, cancellationToken).ConfigureAwait(false);
            if (last.Outcome != CustodyOutcome.Appended)
            {
                return last;
            }
        }

        return last is null ? null : await CommitIfAppendedAsync(scope, last, cancellationToken).ConfigureAwait(false);
    }

    internal static async Task<CustodyResult> CommitIfAppendedAsync(CustodyScope scope, CustodyResult result, CancellationToken cancellationToken)
    {
        if (result.Outcome == CustodyOutcome.Appended)
        {
            await scope.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        return result;
    }

    internal static async Task<CustodyResult> AppendAsync(CustodyScope scope, CustodyEvent pending, CancellationToken cancellationToken)
    {
        try
        {
            return await AppendOrRefuseAsync(scope, pending, cancellationToken).ConfigureAwait(false);
        }
        catch (PostgresException failed)
        {
            return CustodyTransaction.Refused(failed, pending);
        }
    }

    /// <summary>Adds the event and answers it appended; the refusal of the server is left to the caller, as the database raised it, for a writing that is not the chain's to judge.</summary>
    internal static async Task<CustodyResult> AppendOrRefuseAsync(CustodyScope scope, CustodyEvent pending, CancellationToken cancellationToken)
    {
        var command = scope.CreateCommand(CustodyStatements.Append);
        await using (command.ConfigureAwait(false))
        {
            CustodyParameters.Bind(command.Parameters, pending);
            return CustodyResult.Appended((long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!);
        }
    }
}
