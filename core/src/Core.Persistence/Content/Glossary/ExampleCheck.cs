using System.Security.Cryptography;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Platform.Keys;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Glossary;

/// <summary>
/// The work of the system that looks for an example, of an entry or of a category, whole, in the original and in the pseudonymized text of every item of the domain, of the batches accepted and of the
/// ones under review, each reading recorded in the chain as the system's before the text is opened, those of many items in one transaction. Case, spacing and an accent written apart from its letter tell no two texts apart; an example
/// changed or cut from the material is not found. An example found leaves in the chain who asked for the entry and in which domain, and nothing of the example nor of the item.
/// </summary>
public sealed class ExampleCheck
{
    // Another writer of the chain is a passing conflict, and not an item that does not open.
    private static readonly RetryPlan Conflicts = RetryPlan.Fixed(3, TimeSpan.FromMilliseconds(200));

    /// <summary>How many items have their readings recorded in one transaction: whoever else writes to the chain waits for its commit and tries again while the next ones are read, which must last longer than the wait between their attempts.</summary>
    internal int ItemsTogether { get; init; } = 500;

    // The core runs with the invariant globalization, under which string.Normalize changes nothing, so the letters are joined here.
    // shortcut: only the accented letters of U+00C0 to U+00FF, which cover Portuguese; add the other blocks when a domain has material in a script that needs them.
    // Made on each call, and not once: the mutation runs the whole suite for each text of a static initializer (039).
    private static (char Mark, string Plain, string Accented)[] Letters =>
    [
        ('\u0300', "AEIOUaeiou", "ÀÈÌÒÙàèìòù"),
        ('\u0301', "AEIOUYaeiouy", "ÁÉÍÓÚÝáéíóúý"),
        ('\u0302', "AEIOUaeiou", "ÂÊÎÔÛâêîôû"),
        ('\u0303', "ANOano", "ÃÑÕãñõ"),
        ('\u0308', "AEIOUaeiouy", "ÄËÏÖÜäëïöüÿ"),
        ('\u030A', "Aa", "Åå"),
        ('\u0327', "Cc", "Çç"),
    ];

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

    /// <summary>
    /// The refusal of the example: it occurs in the material, or how many items could not be opened to say; none when every text was read and none holds it. The items seen are not looked in,
    /// and the ones looked in are seen from then on.
    /// </summary>
    // shortcut: one event and one opening per text, so whoever writes waits longer the more items the domain has; make it a queued work when that wait passes 10 s.
    internal async Task<GlossaryRecording?> RefusalAsync(int domainId, long personId, string example, HashSet<long> seen, CancellationToken cancellationToken)
    {
        var (found, unopened) = await LookAsync(domainId, seen, lostStops: true, text => OccursIn([text], example), cancellationToken).ConfigureAwait(false);
        if (found)
        {
            await RecordRefusalAsync(domainId, personId, cancellationToken).ConfigureAwait(false);
            return new GlossaryRecording(GlossaryOutcome.ExampleInTheMaterial);
        }

        return unopened == 0 ? null : new GlossaryRecording(GlossaryOutcome.MaterialNotOpened, unopened);
    }

    /// <summary>The categories with an example that occurs in the material, each text opened once for all of them, and how many items could not be opened to say. A text whose key was declared lost
    /// opens to no one ever again, and does not count: it would refuse every version from then on.</summary>
    /// <param name="domainId">The domain of the material.</param>
    /// <param name="examples">The examples to look for.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    public async Task<CategoriesFound> CategoriesInTheMaterialAsync(int domainId, IReadOnlyList<CategoryExample> examples, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(examples);
        var found = new HashSet<string>(StringComparer.Ordinal);
        var (_, unopened) = await LookAsync(
            domainId,
            [],
            lostStops: false,
            text =>
            {
                found.UnionWith(examples.Where(example => OccursIn([text], example.Text)).Select(example => example.Category));
                return false;
            },
            cancellationToken).ConfigureAwait(false);
        return new CategoriesFound([.. examples.Select(example => example.Category).Distinct(StringComparer.Ordinal).Where(found.Contains)], unopened);
    }

    /// <summary>The version recorded before that comes back into use, or null when it was never recorded or is the one in use. The material that came in under another version was looked in only for the
    /// examples of that one, so the ones of the version that comes back are looked for when there is any since the last time.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="domainId">The domain of the version.</param>
    /// <param name="version">The version the file declares.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public static async Task<VersionBackInUse?> BackInUseAsync(NpgsqlDataSource dataSource, int domainId, string version, CancellationToken cancellationToken)
    {
        var transaction = await OpeningAsync(dataSource, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var rows = await RowsAsync(
                transaction.AsCustodyScope(),
                ContentQueries.ReadVersionBackInUse,
                [new("domain", NpgsqlDbType.Integer, domainId), new("version", NpgsqlDbType.Text, version)],
                row => new VersionBackInUse(row.GetInt64(0), row.GetInt64(1), row.GetBoolean(2)),
                cancellationToken).ConfigureAwait(false);
            return rows.SingleOrDefault();
        }
    }

    /// <summary>Records in the chain, as the system's, that the version is in use again and up to which item its examples were looked for; false when the chain did not take it.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="domainId">The domain of the version.</param>
    /// <param name="back">The version, as it was read before the examples were looked for.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public static Task<bool> RecordBackInUseAsync(NpgsqlDataSource dataSource, int domainId, VersionBackInUse back, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(back);
        return AppendedAsync(dataSource, CustodyEvent.TaxonomyExamplesChecked(domainId, back.VersionId, back.LastItem), cancellationToken);
    }

    /// <summary>Whether the example, whole, is in one of the texts, which are evened already; a blank example is in none.</summary>
    internal static bool OccursIn(IEnumerable<string> evened, string example) =>
        Evened(example) is { Length: > 0 } wanted && evened.Any(text => text.Contains(wanted, StringComparison.OrdinalIgnoreCase));

    // Opens the two texts of each item not seen yet, until one of them is the last to look in.
    private async Task<(bool Stopped, int Unopened)> LookAsync(int domainId, HashSet<long> seen, bool lostStops, Func<string, bool> isLast, CancellationToken cancellationToken)
    {
        var unopened = 0;
        foreach (var items in (await ItemsAsync(domainId, cancellationToken).ConfigureAwait(false)).Where(seen.Add).Chunk(ItemsTogether))
        {
            var closed = new HashSet<long>();
            foreach (var reading in await ReadAsync(domainId, items, cancellationToken).ConfigureAwait(false))
            {
                var text = TextOf(reading);
                if (text is not null && isLast(Evened(text)))
                {
                    return (true, unopened);
                }

                // One emptied since the list was read or that never had the text holds nothing an example could have come from; one withheld has the text, which was not looked in.
                if (text is null && reading.Outcome is not (ContentReadOutcome.Emptied or ContentReadOutcome.Empty or ContentReadOutcome.NotFound)
                    && (lostStops || reading.Outcome != ContentReadOutcome.KeyLossDeclared))
                {
                    _ = closed.Add(reading.Item);
                }
            }

            unopened += closed.Count;
        }

        return (false, unopened);
    }

    // Who asked is told the example is in the material only once the chain holds that they asked.
    private async Task RecordRefusalAsync(int domainId, long personId, CancellationToken cancellationToken)
    {
        var refused = CustodyEvent.Of(
            CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.Domain, domainId), CustodyStep.GlossaryExampleRefused, CustodyReason.AdministrativeAct);
        if (!await AppendedAsync(dataSource, refused, cancellationToken).ConfigureAwait(false))
        {
            throw new CustodyChainBrokenException("A recusa do exemplo não entrou na cadeia de custódia; nada foi gravado.");
        }
    }

    private static async Task<bool> AppendedAsync(NpgsqlDataSource dataSource, CustodyEvent recorded, CancellationToken cancellationToken)
    {
        var appended = await ConflictRetry.RunAsync(
            () => new CustodyChain(dataSource).AppendAsync(recorded, cancellationToken), result => result.Outcome == CustodyOutcome.Conflict, Conflicts, cancellationToken).ConfigureAwait(false);
        return appended.Outcome == CustodyOutcome.Appended;
    }

    private Task<IReadOnlyList<ReadingTogether>> ReadAsync(int domainId, long[] items, CancellationToken cancellationToken) =>
        reader.ReadTogetherAsync(
            () => OpeningAsync(dataSource, domainId, cancellationToken),
            domainId,
            [.. items.SelectMany(item => new[] { (item, ContentColumns.RawText), (item, ContentColumns.PseudonymizedText) })],
            Conflicts,
            cancellationToken);

    // None when the text was not read, or was changed and no longer opens.
    private static string? TextOf(ReadingTogether reading)
    {
        try
        {
            return reading.Open?.Invoke();
        }
        catch (Exception refused) when (refused is EnvelopeRefusedException or CryptographicException)
        {
            return null;
        }
    }

    private async Task<List<long>> ItemsAsync(int domainId, CancellationToken cancellationToken)
    {
        var transaction = await OpeningAsync(dataSource, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return await RowsAsync(transaction.AsCustodyScope(), ContentQueries.ReadItemsNotEmptied, [], row => row.GetInt64(0), cancellationToken).ConfigureAwait(false);
        }
    }

    // The scope that sees the items of a batch under review as well: each text is compared in memory and given to no one.
    private static Task<ContentTransaction> OpeningAsync(NpgsqlDataSource dataSource, int domainId, CancellationToken cancellationToken) =>
        ContentTransaction.BeginSystemAsync(dataSource, SystemWork.GlossaryCheck, domainId, cancellationToken);

    /// <summary>The text as it is compared: each run of spaces and line breaks as one space, and each accented letter as one character.</summary>
    internal static string Evened(string text)
    {
        var seen = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        foreach (var (mark, plain, accented) in Letters)
        {
            for (var letter = 0; letter < plain.Length && seen.Contains(mark, StringComparison.Ordinal); letter++)
            {
                seen = seen.Replace($"{plain[letter]}{mark}", $"{accented[letter]}", StringComparison.Ordinal);
            }
        }

        return seen;
    }
}
