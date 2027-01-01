using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Npgsql;

namespace Core.Persistence.Content;

/// <summary>
/// The event of who curates confirming that a text is not personal data, added in the transaction that writes the text, so that neither exists without the other. Another writer at the same
/// link of the chain is a passing conflict, and the whole writing is tried again, whichever event goes with it.
/// </summary>
internal static class FreeTextConfirmation
{
    private static readonly RetryPlan Conflicts = RetryPlan.OfTheChain();

    /// <summary>Adds the event, about the domain and by the person, with nothing of the text.</summary>
    internal static Task AppendAsync(CustodyScope scope, int domainId, long personId, CancellationToken cancellationToken) => CustodyAppend.AppendOrRefuseAsync(
        scope,
        CustodyEvent.Of(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.Domain, domainId), CustodyStep.FreeTextConfirmed, CustodyReason.AdministrativeAct),
        cancellationToken);

    /// <summary>Runs the writing, which opens its own transaction each time, until it meets no other writer of the chain.</summary>
    /// <exception cref="CustodyChainBrokenException">Every attempt met another writer, and nothing was written.</exception>
    internal static async Task<T> WritingAsync<T>(Func<Task<T>> write, CancellationToken cancellationToken)
        where T : struct
    {
        return await ConflictRetry.RunAsync(OnceAsync, written => written is null, Conflicts, cancellationToken).ConfigureAwait(false)
            ?? throw new CustodyChainBrokenException("O registro do texto não entrou na cadeia de custódia; nada foi gravado.");

        async Task<T?> OnceAsync()
        {
            try
            {
                return await write().ConfigureAwait(false);
            }
            catch (PostgresException conflict) when (IsConflict(conflict))
            {
                return null;
            }
        }
    }

    // Two writers at one link repeat its sequence as well as the previous digest, and the server names whichever it checks first. The emptying of an item holds the link and
    // waits for its doubts, which the entry that answers one holds while it waits for the link: the server ends one of the two.
    private static bool IsConflict(PostgresException refused) =>
        refused is { SqlState: PostgresErrorCodes.UniqueViolation, TableName: "custody_event" } or { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected };
}
