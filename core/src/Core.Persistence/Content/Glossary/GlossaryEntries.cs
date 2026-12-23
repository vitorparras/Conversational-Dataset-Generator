using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Domains;
using Core.Platform.Keys;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Glossary;

/// <summary>The glossary of a domain: it only grows, its texts are sealed, and an entry whose example occurs in the material is not written.</summary>
public sealed class GlossaryEntries
{
    private const int EpochColumn = 8;
    private const int WrappedColumn = 9;
    private const int ReplacesColumn = 10;
    private const int ReplacedByColumn = 12;
    private const int WithheldColumn = 14;

    // Where each text of a row is, in the order it is read.
    private static readonly ProtectedColumn[] Texts =
    [
        ContentColumns.GlossaryTerm, ContentColumns.GlossaryMeaning, ContentColumns.GlossaryContext, ContentColumns.GlossaryExample,
        ContentColumns.GlossaryCommonMeaning, ContentColumns.GlossaryDistinction
    ];

    private readonly NpgsqlDataSource dataSource;
    private readonly ProtectedContent protectedContent;
    private readonly ExampleCheck example;

    /// <summary>The glossary over the database, sealed and opened through the protected content.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="protectedContent">Seals and opens the texts with the key of their row.</param>
    /// <param name="example">Looks for the example of an entry in the material before it is written.</param>
    public GlossaryEntries(NpgsqlDataSource dataSource, ProtectedContent protectedContent, ExampleCheck example)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(protectedContent);
        ArgumentNullException.ThrowIfNull(example);
        (this.dataSource, this.protectedContent, this.example) = (dataSource, protectedContent, example);
    }

    /// <summary>
    /// Records the entry of the person in the domain, in force from now on, once its example was looked for in the material, and closes every doubt it answers with it, or says why not.
    /// </summary>
    /// <param name="domainId">The domain the entry is for.</param>
    /// <param name="personId">Who writes it.</param>
    /// <param name="draft">What was typed.</param>
    /// <param name="cancellationToken">Cancels the recording.</param>
    /// <exception cref="CustodyChainBrokenException">The chain is broken, and no content is written.</exception>
    public Task<GlossaryRecording> RecordAsync(int domainId, long personId, GlossaryDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return draft.IsComplete ? RecordCompleteAsync(domainId, personId, draft, cancellationToken) : Task.FromResult(new GlossaryRecording(GlossaryOutcome.Incomplete));
    }

    /// <summary>
    /// Every entry of the domain, the newest first; the ones in force are the ones nothing replaced. None when one of them cannot be opened, since a glossary with an entry missing would
    /// say a term is not in it. An example withheld is not given.
    /// </summary>
    /// <param name="actor">Who reads.</param>
    /// <param name="domainId">The domain of the entries.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<IReadOnlyList<GlossaryEntry>?> ReadAsync(ContentActor actor, int domainId, CancellationToken cancellationToken)
    {
        var rows = await StoredAsync(actor, domainId, cancellationToken).ConfigureAwait(false);
        var lost = await DeclaredKeyLoss.ScopesAsync(dataSource, cancellationToken).ConfigureAwait(false);
        try
        {
            return rows.Exists(row => SealedValueRefusal.Of(lost, protectedContent, row.Sealed[0]!, row.Key) is not null) ? null : rows.ConvertAll(row => Opened(domainId, row));
        }
        catch (EnvelopeRefusedException)
        {
            return null;
        }
    }

    // Who does not curate the domain has nothing of it opened; the insertion asks again, since the function may change while the material is read.
    private async Task<GlossaryRecording> RecordCompleteAsync(int domainId, long personId, GlossaryDraft draft, CancellationToken cancellationToken)
    {
        var allowed = await AsCurationAsync(domainId, personId, writing: null, cancellationToken).ConfigureAwait(false);
        if (allowed.Outcome != GlossaryOutcome.Recorded)
        {
            return allowed;
        }

        var seen = new HashSet<long>();
        if (await example.RefusalAsync(domainId, personId, draft.Example!, seen, cancellationToken).ConfigureAwait(false) is { } refusal)
        {
            return refusal;
        }

        try
        {
            return await FreeTextConfirmation.WritingAsync(() => AsCurationAsync(domainId, personId, (draft, seen), cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        catch (PostgresException refused) when (refused.SqlState == PostgresErrorCodes.InsufficientPrivilege)
        {
            // With no grant left the row policy refuses first, by the code a missing privilege also has: only the function, read again, tells them apart.
            if ((await AsCurationAsync(domainId, personId, writing: null, cancellationToken).ConfigureAwait(false)).Outcome == GlossaryOutcome.Recorded)
            {
                throw;
            }

            return new GlossaryRecording(GlossaryOutcome.NotCuration);
        }
    }

    // Writes the entry while the person curates the domain; without one to write, only says whether they do. The items that came in since the first look are looked in under the turn of the
    // domain, so that an example is in no item committed before it, and the material that comes in after it finds it written.
    private async Task<GlossaryRecording> AsCurationAsync(int domainId, long personId, (GlossaryDraft Draft, HashSet<long> Seen)? writing, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(personId), domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            if (!await DomainFunction.IsCurationAsync(transaction.AsCustodyScope(), personId, domainId, cancellationToken).ConfigureAwait(false))
            {
                return new GlossaryRecording(GlossaryOutcome.NotCuration);
            }

            if (writing is not var (draft, seen))
            {
                return new GlossaryRecording(GlossaryOutcome.Recorded);
            }

            await ExampleTurn.TakeAsync(transaction.AsCustodyScope(), domainId, cancellationToken).ConfigureAwait(false);
            return await example.RefusalAsync(domainId, personId, draft.Example!, seen, cancellationToken).ConfigureAwait(false)
                ?? new GlossaryRecording(await InsertedAsync(transaction, (domainId, personId), draft, cancellationToken).ConfigureAwait(false));
        }
    }

    private async Task<GlossaryOutcome> InsertedAsync(ContentTransaction transaction, (int Domain, long Person) by, GlossaryDraft draft, CancellationToken cancellationToken)
    {
        if (draft is { Replaces: null, Answers.Count: 0 } && await IsRecordedAsync(transaction.AsCustodyScope(), by, draft, cancellationToken).ConfigureAwait(false))
        {
            return GlossaryOutcome.AlreadyRecorded;
        }

        try
        {
            var entry = Sealed(by.Domain, by.Person, draft);
            var scope = transaction.AsCustodyScope();
            var written = await ScalarAsync(scope, (ContentQueries.InsertGlossaryEntry, entry), cancellationToken).ConfigureAwait(false);
            var closed = await RowsAsync(
                scope, ContentQueries.CloseGlossaryDoubts, [.. entry, new("entry", NpgsqlDbType.Bigint, written)], row => row.GetInt64(0), cancellationToken).ConfigureAwait(false);
            if (closed.Count < draft.Answers.Count)
            {
                // Nothing is committed. Who left the curation reads no doubt, so the function tells them apart from a doubt that is not open.
                return await DomainFunction.IsCurationAsync(scope, by.Person, by.Domain, cancellationToken).ConfigureAwait(false) ? GlossaryOutcome.DoubtNotOpen : GlossaryOutcome.NotCuration;
            }

            if (draft.Confirmed)
            {
                await FreeTextConfirmation.AppendAsync(scope, by.Domain, by.Person, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (PostgresException refused) when (refused.SqlState == CustodyStatements.ChainBrokenSqlState)
        {
            throw new CustodyChainBrokenException();
        }
        catch (PostgresException refused) when (refused.ConstraintName?.StartsWith("glossary_entry_replace", StringComparison.Ordinal) is true)
        {
            return GlossaryOutcome.NotInForce;
        }
        catch (PostgresException refused) when (refused.ConstraintName is "glossary_entry_written_by_the_curation" or "glossary_doubt_answered_by_the_curation")
        {
            // The person holds another function in the domain since the check above, and the database is the one that saw it.
            return GlossaryOutcome.NotCuration;
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return GlossaryOutcome.Recorded;
    }

    // The same new entry sent twice by the person is recorded once; one that replaces another or answers doubts is already refused the second time by what it closes.
    private async Task<bool> IsRecordedAsync(CustodyScope scope, (int Domain, long Person) by, GlossaryDraft draft, CancellationToken cancellationToken)
    {
        await NewTextTurn.TakeAsync(scope, by.Domain, by.Person, cancellationToken).ConfigureAwait(false);
        var rows = await RowsAsync(scope, ContentQueries.ReadGlossaryEntriesInForceOf, [new("person", NpgsqlDbType.Bigint, by.Person)], Stored, cancellationToken).ConfigureAwait(false);
        string?[] typed = [draft.Term, draft.Meaning, draft.Context, draft.Example, draft.CommonMeaning, draft.Distinction];
        return rows.Exists(row => Says(by.Domain, row, Array.ConvertAll(typed, Written)));
    }

    // An entry that cannot be opened is not known to say the same, and the one sent is recorded.
    private bool Says(int domainId, StoredEntry row, string?[] written)
    {
        try
        {
            return OpenedTexts(domainId, row).SequenceEqual(written, StringComparer.Ordinal);
        }
        catch (EnvelopeRefusedException)
        {
            return false;
        }
    }

    // What of the typed is recorded: nothing when blank, and no space around it.
    private static string? Written(string? typed) => string.IsNullOrWhiteSpace(typed) ? null : typed.Trim();

    private Bound[] Sealed(int domainId, long personId, GlossaryDraft draft)
    {
        using var sealing = protectedContent.Begin(ContentColumns.GlossaryKey, domainId);
        return
        [
            new("domain", NpgsqlDbType.Integer, domainId), new("person", NpgsqlDbType.Bigint, personId), new("replaces", NpgsqlDbType.Bigint, draft.Replaces),
            new("doubts", AssignmentWriting.IdentifierArray, draft.Answers.ToArray()),
            Text("term", ContentColumns.GlossaryTerm, draft.Term), Text("meaning", ContentColumns.GlossaryMeaning, draft.Meaning),
            Text("context", ContentColumns.GlossaryContext, draft.Context), Text("example", ContentColumns.GlossaryExample, draft.Example),
            Text("common", ContentColumns.GlossaryCommonMeaning, draft.CommonMeaning), Text("distinction", ContentColumns.GlossaryDistinction, draft.Distinction),
            new("epoch", NpgsqlDbType.Integer, sealing.Stored.Epoch), new("wrapped", NpgsqlDbType.Bytea, sealing.Stored.Wrapped.ToArray()),
        ];

        Bound Text(string name, ProtectedColumn column, string? typed) =>
            new(name, NpgsqlDbType.Bytea, Written(typed) is { } written ? sealing.Seal(column, written).Envelope.ToArray() : null);
    }

    private async Task<List<StoredEntry>> StoredAsync(ContentActor actor, int domainId, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, actor, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return await RowsAsync(transaction.AsCustodyScope(), ContentQueries.ReadGlossaryEntries, [], Stored, cancellationToken).ConfigureAwait(false);
        }
    }

    private static StoredEntry Stored(NpgsqlDataReader row) =>
        new(
            Reference(row, 0)!,
            Array.ConvertAll(Texts, column => row.IsDBNull(TextAt(column)) ? null : row.GetFieldValue<byte[]>(TextAt(column))),
            new ContentKey(row.GetInt32(EpochColumn), row.GetFieldValue<byte[]>(WrappedColumn)))
        {
            Replaces = Reference(row, ReplacesColumn),
            ReplacedBy = Reference(row, ReplacedByColumn),
            ExampleWithheld = row.GetBoolean(WithheldColumn),
        };

    // The texts come after the identifier and the moment.
    private static int TextAt(ProtectedColumn column) => Array.IndexOf(Texts, column) + 2;

    private static GlossaryReference? Reference(NpgsqlDataReader row, int column) =>
        row.IsDBNull(column) ? null : new GlossaryReference(row.GetInt64(column), row.GetFieldValue<DateTimeOffset>(column + 1));

    private string?[] OpenedTexts(int domainId, StoredEntry row) =>
        [.. Texts.Zip(row.Sealed, (column, envelope) => envelope is null ? null : protectedContent.Open(column, domainId, envelope, row.Key))];

    private GlossaryEntry Opened(int domainId, StoredEntry row)
    {
        var texts = OpenedTexts(domainId, row);
        return new GlossaryEntry(row.Itself.Id, row.Itself.WrittenAt, texts[0]!, texts[1]!, texts[2]!, row.ExampleWithheld ? string.Empty : texts[3]!)
        {
            CommonMeaning = texts[4],
            Distinction = texts[5],
            Replaces = row.Replaces,
            ReplacedBy = row.ReplacedBy,
            ExampleWithheld = row.ExampleWithheld,
        };
    }

    private sealed record StoredEntry(GlossaryReference Itself, byte[]?[] Sealed, ContentKey Key)
    {
        public GlossaryReference? Replaces { get; init; }

        public GlossaryReference? ReplacedBy { get; init; }

        public bool ExampleWithheld { get; init; }
    }
}
