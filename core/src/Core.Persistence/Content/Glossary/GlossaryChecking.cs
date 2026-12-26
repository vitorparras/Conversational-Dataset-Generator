using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Content.Writing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Core.Platform.Keys;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Glossary;

/// <summary>
/// The queue of the entries whose example is still to be looked for in the material: the rows of the domain in checking, the oldest first, each moved on a step at a time. How far a check went is in
/// the row, so another process goes on from there. An entry holds once every item was looked in; one whose example is found is refused, with an event in the chain that says who wrote it and in which
/// domain, and nothing of the example nor of the item.
/// </summary>
public sealed class GlossaryChecking
{
    private static readonly RetryPlan Conflicts = RetryPlan.OfTheChain();

    private readonly NpgsqlDataSource dataSource;
    private readonly ProtectedContent protectedContent;
    private readonly ExampleCheck example;

    /// <summary>The queue over the database, which opens the example of the entry through the protected content.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="protectedContent">Opens the example with the key of its row.</param>
    /// <param name="example">Looks for the example in the material.</param>
    public GlossaryChecking(NpgsqlDataSource dataSource, ProtectedContent protectedContent, ExampleCheck example)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(protectedContent);
        ArgumentNullException.ThrowIfNull(example);
        (this.dataSource, this.protectedContent, this.example) = (dataSource, protectedContent, example);
    }

    /// <summary>Whether an entry of the domain waits for its check, which takes no key to know.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="domainId">The domain of the entries.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public static async Task<bool> IsWaitedForAsync(NpgsqlDataSource dataSource, int domainId, CancellationToken cancellationToken) =>
        await OldestAsync(dataSource, domainId, cancellationToken).ConfigureAwait(false) is not null;

    /// <summary>Looks for the example of the oldest entry in checking in the next items, and says what became of the entry; none when no entry waits.</summary>
    /// <param name="domainId">The domain of the entries.</param>
    /// <param name="cancellationToken">Cancels the step, which another one makes again.</param>
    /// <exception cref="CustodyChainBrokenException">The chain did not take the refusal, and the entry is still in checking.</exception>
    public async Task<GlossaryCheckStep?> StepAsync(int domainId, CancellationToken cancellationToken)
    {
        if (await OldestAsync(dataSource, domainId, cancellationToken).ConfigureAwait(false) is not { } entry)
        {
            return null;
        }

        var lost = await DeclaredKeyLoss.ScopesAsync(dataSource, cancellationToken).ConfigureAwait(false);
        if (SealedValueRefusal.Of(lost, protectedContent, entry.Example, entry.Key)?.Outcome == ContentReadOutcome.KeyLossDeclared)
        {
            // No one ever opens it again, and it would keep every entry after it waiting.
            return await MovedAsync(domainId, entry, entry.Before, GlossaryEntryState.Refused, cancellationToken).ConfigureAwait(false);
        }

        var text = protectedContent.Open(ContentColumns.GlossaryExample, domainId, entry.Example, entry.Key);
        var after = await example.LookOnAsync(domainId, text, entry.Before, cancellationToken).ConfigureAwait(false);
        return after is { Found: false, IsWhole: false }
            ? await MovedAsync(domainId, entry, after, GlossaryEntryState.Checking, cancellationToken).ConfigureAwait(false)
            : await ConflictRetry.RunAsync(() => EndedAsync(domainId, entry, (text, after), cancellationToken), step => step is null, Conflicts, cancellationToken).ConfigureAwait(false)
                ?? throw new CustodyChainBrokenException("A recusa do exemplo não entrou na cadeia de custódia; nada foi gravado.");
    }

    private static async Task<Waiting?> OldestAsync(NpgsqlDataSource dataSource, int domainId, CancellationToken cancellationToken)
    {
        var transaction = await OpeningAsync(dataSource, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var rows = await RowsAsync(transaction.AsCustodyScope(), ContentQueries.ReadGlossaryEntryToCheck, [], Read, cancellationToken).ConfigureAwait(false);
            return rows.SingleOrDefault();
        }
    }

    private static Waiting Read(NpgsqlDataReader row) => new(
        row.GetInt64(0),
        row.GetFieldValue<byte[]>(1),
        new ContentKey(row.GetInt32(2), row.GetFieldValue<byte[]>(3)),
        row.GetBoolean(5) ? row.GetInt64(4) : null,
        new GlossaryCheckProgress(row.GetInt64(6), row.GetInt32(7), row.GetInt32(8), row.GetInt32(9)));

    private static Task<ContentTransaction> OpeningAsync(NpgsqlDataSource dataSource, int domainId, CancellationToken cancellationToken) =>
        ContentTransaction.BeginAsync(dataSource, ContentActor.Of(SystemWork.GlossaryCheck), domainId, cancellationToken);

    // Ends the check under the turn of the domain: an item that came in meanwhile is looked in here, or found the entry and withheld its example already, and one that comes in after it does the same.
    // None when another writer was at the same link of the chain.
    private async Task<GlossaryCheckStep?> EndedAsync(int domainId, Waiting entry, (string Text, GlossaryCheckProgress After) look, CancellationToken cancellationToken)
    {
        var transaction = await OpeningAsync(dataSource, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var scope = transaction.AsCustodyScope();
            await ExampleTurn.TakeAsync(scope, domainId, cancellationToken).ConfigureAwait(false);
            var after = look.After.Found ? look.After : await example.LookOnAsync(domainId, look.Text, look.After, cancellationToken).ConfigureAwait(false);
            var withheld = await ScalarAsync(scope, (ContentQueries.ReadWithheldOfEntry, [new("entry", NpgsqlDbType.Bigint, entry.Id)]), cancellationToken).ConfigureAwait(false);
            if (after.Found || withheld is not null)
            {
                return await RefusedAsync(transaction, domainId, entry, after with { Unopened = 0 }, cancellationToken).ConfigureAwait(false);
            }

            var state = after switch
            {
                { IsWhole: false } => GlossaryEntryState.Checking,
                { Unopened: > 0 } => GlossaryEntryState.Refused,
                _ => GlossaryEntryState.Holds,
            };
            var step = await MovedAsync(scope, entry, after, state, cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return step;
        }
    }

    // The row goes before the event. The chain takes no event of who is not active any more: the row alone then says who wrote the entry and that it was refused.
    private static async Task<GlossaryCheckStep?> RefusedAsync(ContentTransaction transaction, int domainId, Waiting entry, GlossaryCheckProgress after, CancellationToken cancellationToken)
    {
        var scope = transaction.AsCustodyScope();
        try
        {
            var step = await MovedAsync(scope, entry, after, GlossaryEntryState.Refused, cancellationToken).ConfigureAwait(false);
            if (entry.ActiveWriter is { } person)
            {
                var refused = CustodyEvent.Of(
                    CustodyAuthor.Person(person), new CustodyItem(CustodyItemKind.Domain, domainId), CustodyStep.GlossaryExampleRefused, CustodyReason.AdministrativeAct);
                _ = await CustodyAppend.AppendOrRefuseAsync(scope, refused, cancellationToken).ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return step;
        }
        catch (PostgresException conflict) when (WriteRefusals.Conflicts(conflict))
        {
            return null;
        }
    }

    private async Task<GlossaryCheckStep> MovedAsync(int domainId, Waiting entry, GlossaryCheckProgress after, GlossaryEntryState state, CancellationToken cancellationToken)
    {
        var transaction = await OpeningAsync(dataSource, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var step = await MovedAsync(transaction.AsCustodyScope(), entry, after, state, cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return step;
        }
    }

    private static async Task<GlossaryCheckStep> MovedAsync(CustodyScope scope, Waiting entry, GlossaryCheckProgress after, GlossaryEntryState state, CancellationToken cancellationToken)
    {
        var moved = await ScalarAsync(
            scope,
            (ContentQueries.CloseGlossaryCheckStep,
            [
                new("entry", NpgsqlDbType.Bigint, entry.Id), new("from", NpgsqlDbType.Bigint, entry.Before.LastItem), new("to", NpgsqlDbType.Bigint, after.LastItem),
                new("state", NpgsqlDbType.Text, state.ToString().ToLowerInvariant()), new("checked", NpgsqlDbType.Integer, after.Checked),
                new("total", NpgsqlDbType.Integer, after.Total), new("unopened", NpgsqlDbType.Integer, after.Unopened),
            ]),
            cancellationToken).ConfigureAwait(false);
        return moved is null ? throw new InvalidOperationException("Another process moved the check of the entry meanwhile.") : new GlossaryCheckStep(entry.Id, state);
    }

    private sealed record Waiting(long Id, byte[] Example, ContentKey Key, long? ActiveWriter, GlossaryCheckProgress Before);
}
