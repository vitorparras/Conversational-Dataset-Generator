using System.Security.Cryptography;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Platform.Keys;
using Npgsql;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Glossary;

/// <summary>
/// The work of the system that looks for the example of an entry, whole, in the original and in the pseudonymized text of every item of the domain accepted by then, each reading recorded in the chain as
/// the system's before the text is opened. Case and spacing tell no two texts apart; an example changed or cut from the material is not found.
/// </summary>
public sealed class ExampleCheck
{
    private static readonly ContentActor Checking = ContentActor.Of(SystemWork.GlossaryCheck);

    // Another writer of the chain is a passing conflict, and not an item that does not open.
    private static readonly RetryPlan Conflicts = RetryPlan.Fixed(3, TimeSpan.FromMilliseconds(200));

    private readonly NpgsqlDataSource dataSource;
    private readonly ProtectedContentReader reader;

    /// <summary>The check over the database, opening the texts through the reading that records itself.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="reader">Records each reading and opens the text.</param>
    public ExampleCheck(NpgsqlDataSource dataSource, ProtectedContentReader reader)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(reader);
        (this.dataSource, this.reader) = (dataSource, reader);
    }

    /// <summary>The refusal of the example: it occurs in the material, or how many items could not be opened to say; none when every text was read and none holds it.</summary>
    // shortcut: one event and one opening per text, so whoever writes waits longer the more items the domain has; make it a queued work when that wait passes what a page may take.
    internal async Task<GlossaryRecording?> RefusalAsync(int domainId, string example, CancellationToken cancellationToken)
    {
        var wanted = Evened(example);
        var unopened = 0;
        foreach (var item in await ItemsAsync(domainId, cancellationToken).ConfigureAwait(false))
        {
            var opened = true;
            foreach (var column in new[] { ContentColumns.RawText, ContentColumns.PseudonymizedText })
            {
                var (read, text) = await TextAsync(new ContentRead(Checking, column, domainId, item), cancellationToken).ConfigureAwait(false);
                if (text is not null && Evened(text).Contains(wanted, StringComparison.OrdinalIgnoreCase))
                {
                    return new GlossaryRecording(GlossaryOutcome.ExampleInTheMaterial);
                }

                opened &= read;
            }

            unopened += opened ? 0 : 1;
        }

        return unopened == 0 ? null : new GlossaryRecording(GlossaryOutcome.MaterialNotOpened, unopened);
    }

    // An item emptied since the list was read or that never had the text holds nothing an example could have come from; one withheld has the text, which was not looked in.
    private async Task<(bool Read, string? Text)> TextAsync(ContentRead request, CancellationToken cancellationToken)
    {
        try
        {
            var read = await ConflictRetry.RunAsync(
                () => reader.ReadAsync(request, cancellationToken), result => result.Refusal?.Outcome == CustodyOutcome.Conflict, Conflicts, cancellationToken).ConfigureAwait(false);
            return (read.Outcome is ContentReadOutcome.Read or ContentReadOutcome.Emptied or ContentReadOutcome.Empty or ContentReadOutcome.NotFound, read.Text);
        }
        catch (Exception refused) when (refused is EnvelopeRefusedException or CryptographicException)
        {
            return (false, null);
        }
    }

    private async Task<List<long>> ItemsAsync(int domainId, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, Checking, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return await RowsAsync(transaction.AsCustodyScope(), ContentQueries.ReadItemsNotEmptied, [], row => row.GetInt64(0), cancellationToken).ConfigureAwait(false);
        }
    }

    private static string Evened(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
