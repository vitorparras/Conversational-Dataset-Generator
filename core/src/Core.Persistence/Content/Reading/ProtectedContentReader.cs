using System.Data.Common;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Core.Persistence.Domains;
using Core.Platform.Keys;
using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.Content.Reading;

/// <summary>
/// The one way protected content is read: the chain records who read which item, at which step, and only then is the content opened.
/// A reading the chain does not record returns no text, and a reading that finds nothing records nothing, because nothing was read.
/// The event names the item and the step and never the content. A reading of what is sealed under a key whose loss was declared, or under a label not loaded, is refused first and records nothing.
/// A person reads a text, its occurrences or an origin only under the grant valid in the domain at that instant, which the event names; without one nothing is read nor recorded.
/// </summary>
public sealed class ProtectedContentReader
{
    private const int EpochColumn = 2;
    private const int WrappedColumn = 3;
    private const int FormColumn = 4;
    private const int LossesColumn = 5;
    private const int WithheldColumn = 6;

    private readonly NpgsqlDataSource dataSource;
    private readonly ProtectedContent protectedContent;
    private readonly CustodyChain chain;

    /// <summary>The reader over the database, the sealing of the installation and the chain that records each reading.</summary>
    /// <param name="dataSource">The database the content is read from.</param>
    /// <param name="protectedContent">Opens what is sealed.</param>
    /// <param name="chain">Records the reading before the content is opened.</param>
    public ProtectedContentReader(NpgsqlDataSource dataSource, ProtectedContent protectedContent, CustodyChain chain)
    {
        this.dataSource = dataSource;
        this.protectedContent = protectedContent;
        this.chain = chain;
    }

    /// <summary>Reads the column of the row under the domain, recording the reading before the content is opened.</summary>
    /// <param name="request">Who reads, which column of which row, in which domain.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<ContentReadResult> ReadAsync(ContentRead request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ReadingAsync(request, first: false, held: null, cancellationToken);
    }

    /// <summary>
    /// Reads the column of the first row of the domain that holds a value and comes after the row given, in one statement and one event, so that the server's log and the chain count it alike.
    /// </summary>
    /// <param name="after">Who reads, which column, in which domain, and the row after which to look: the <see cref="ContentRead.RowId" />, 0 for the first row of the domain.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<ContentReadResult> ReadFirstAsync(ContentRead after, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(after);
        return ReadingAsync(after, first: true, held: null, cancellationToken);
    }

    /// <summary>Reads the sanitized text, cleared or not, of the item while the hold given lasts by the clock, recorded as every reading of it. Only the rerun calls it, to compare.</summary>
    internal Task<ContentReadResult> ReadHeldSanitizedAsync(int domainId, long itemId, long entry, DateTimeOffset until, DateTimeOffset now, CancellationToken cancellationToken) =>
        ReadingAsync(new ContentRead(ContentActor.Of(SystemWork.SanitizationRerun), ContentColumns.SanitizedText, domainId, itemId), first: false, new Lookup(ContentQueries.ReadHeldSanitizedText, itemId, First: false, [
            new NpgsqlParameter("entry", entry), new NpgsqlParameter("held", until), new NpgsqlParameter("now", now)]), cancellationToken);

    /// <summary>
    /// Reads the columns of the items in the transaction the caller opens, and records the readings together in another, so that the other writers of the chain meet them once and not at every text; an answer for
    /// each column asked, in the order asked, whose text opens only when asked for, and none of them when the chain does not take the events. Only the check of the examples calls it, which finds the
    /// item whatever the state of its batch and gives no text to anyone. The transaction ends before the chain is written, so that no connection is held while another is waited for.
    /// </summary>
    internal async Task<IReadOnlyList<ReadingTogether>> ReadTogetherAsync(
        Func<Task<ContentTransaction>> opening, int domainId, IReadOnlyList<(long Item, ProtectedColumn Column)> asked, RetryPlan conflicts, CancellationToken cancellationToken)
    {
        List<StoredTogether> values;
        var transaction = await opening().ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            values = await StoredTogetherAsync(transaction, asked, cancellationToken).ConfigureAwait(false);
        }

        return await RecordedTogetherAsync(domainId, values, conflicts, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The same reading in a transaction that stays open, for who reads block after block of one moment: closed between two of them, a later block could be of another. Only the gathering of an
    /// export calls it, one at a time, since it holds a connection while the chain is written by another.
    /// </summary>
    internal async Task<IReadOnlyList<ReadingTogether>> ReadTogetherAsync(
        ContentTransaction open, int domainId, IReadOnlyList<(long Item, ProtectedColumn Column)> asked, RetryPlan conflicts, CancellationToken cancellationToken) =>
        await RecordedTogetherAsync(domainId, await StoredTogetherAsync(open, asked, cancellationToken).ConfigureAwait(false), conflicts, cancellationToken).ConfigureAwait(false);

    private async Task<IReadOnlyList<ReadingTogether>> RecordedTogetherAsync(int domainId, List<StoredTogether> values, RetryPlan conflicts, CancellationToken cancellationToken)
    {
        var lost = await DeclaredKeyLoss.ScopesAsync(dataSource, cancellationToken).ConfigureAwait(false);
        var answers = new List<ReadingTogether>(values.Count);
        var events = new List<CustodyEvent>(values.Count);
        foreach (var (item, column, reading, stored) in values)
        {
            if (!stored.Found || stored.Envelope is null || stored.Withheld)
            {
                answers.Add(new ReadingTogether(item, Unread(stored)));
            }
            else if (RefusalTogether(lost, stored) is { } refused)
            {
                answers.Add(new ReadingTogether(item, refused));
            }
            else
            {
                events.Add(CustodyEvent.Of(CustodyAuthor.System, new CustodyItem(reading.Kind, item), reading.Step, reading.Reason));
                answers.Add(new ReadingTogether(item, ContentReadOutcome.Read) { Open = () => protectedContent.Open(column, domainId, stored.Envelope, stored.Key!) });
            }
        }

        var recorded = await ConflictRetry.RunAsync(
            () => CustodyTransaction.RunAsync(dataSource, scope => CustodyAppend.AllAsync(scope, events, cancellationToken), cancellationToken),
            result => result?.Outcome == CustodyOutcome.Conflict,
            conflicts,
            cancellationToken).ConfigureAwait(false);
        return recorded is null or { Outcome: CustodyOutcome.Appended }
            ? answers
            : [.. answers.Select(answer => answer.Open is null ? answer : new ReadingTogether(answer.Item, ContentReadOutcome.NotRecorded))];
    }

    // An envelope whose header was changed names no label, and must not stop the reading of the others.
    private ContentReadOutcome? RefusalTogether(IReadOnlySet<string> lost, StoredValue stored)
    {
        try
        {
            return SealedValueRefusal.Of(lost, protectedContent, stored.Envelope!, stored.Key!)?.Outcome;
        }
        catch (EnvelopeRefusedException)
        {
            return ContentReadOutcome.LabelMissing;
        }
    }

    private static async Task<List<StoredTogether>> StoredTogetherAsync(
        ContentTransaction transaction, IReadOnlyList<(long Item, ProtectedColumn Column)> asked, CancellationToken cancellationToken)
    {
        var values = new List<StoredTogether>(asked.Count);
        foreach (var (item, column) in asked)
        {
            var reading = ReadingOf(column) ?? throw new ArgumentException("The column is not a protected column of the content.", nameof(asked));
            values.Add(new StoredTogether(item, column, reading, await ReadStoredAsync(transaction, new Lookup(reading.Query, item, First: false), cancellationToken).ConfigureAwait(false)));
        }

        return values;
    }

    private async Task<ContentReadResult> ReadingAsync(ContentRead request, bool first, Lookup? held, CancellationToken cancellationToken)
    {
        var reading = ReadingOf(request.Column) ?? throw new ArgumentException("The column is not a protected column of the content.", nameof(request));
        var statement = first ? reading.First ?? throw new ArgumentException("The column has no first reading.", nameof(request)) : reading.Query;
        var stored = await FetchAsync(request, reading, held ?? new Lookup(statement, request.RowId, first), cancellationToken).ConfigureAwait(false);
        if (!stored.Found || stored.Envelope is null || stored.Withheld)
        {
            return new ContentReadResult { Outcome = Unread(stored) };
        }

        if (await RefusedBeforeRecordingAsync(stored, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused with { RowId = stored.RowId };
        }

        var pending = CustodyEvent.Of(request.Actor.Author, new CustodyItem(reading.Kind, stored.RowId), reading.Step, reading.Reason);
        var recorded = await chain.AppendAsync(stored.Grant is { } grant ? pending.UnderGrant(grant) : pending, cancellationToken).ConfigureAwait(false);
        return recorded.Outcome == CustodyOutcome.Appended
            ? new ContentReadResult
            {
                Outcome = ContentReadOutcome.Read,
                Text = protectedContent.Open(request.Column, request.DomainId, stored.Envelope, stored.Key!),
                RowId = stored.RowId,
                Accommodation = stored.Accommodation,
                Term = stored.Term,
            }
            : new ContentReadResult { Outcome = ContentReadOutcome.NotRecorded, Refusal = recorded, RowId = stored.RowId };
    }

    /// <summary>What a reading is told before anything is recorded: the loss of the key it is sealed under, which was declared, or a label the installation does not hold.</summary>
    private Task<ContentReadResult?> RefusedBeforeRecordingAsync(StoredValue stored, CancellationToken cancellationToken) =>
        SealedValueRefusal.OfAsync(dataSource, protectedContent, stored.Envelope!, stored.Key!, cancellationToken);

    // The grant is looked up before the content, so that a person without one leaves no reading of the table in the server's log.
    private async Task<StoredValue> FetchAsync(ContentRead request, ColumnReading reading, Lookup lookup, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, request.Actor, request.DomainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var reader = reading.UnderGrant ? request.Actor.Author.PersonId : null;
            var grant = reader is { } person ? await DomainGrantRegistry.InForceWithTermAsync(transaction.CreateCommand, person, request.DomainId, cancellationToken).ConfigureAwait(false) : null;
            return reader is not null && grant is null
                ? StoredValue.WithoutGrant
                : (await ReadStoredAsync(transaction, lookup, cancellationToken).ConfigureAwait(false)) with { Grant = grant?.Id, Term = grant?.Term };
        }
    }

    private static async Task<StoredValue> ReadStoredAsync(ContentTransaction transaction, Lookup lookup, CancellationToken cancellationToken)
    {
        var command = Command(transaction, lookup);
        await using (command.ConfigureAwait(false))
        {
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                return await StoredOfAsync(reader, lookup, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    // The id is the row to read, or, for the first reading, the row after which to look.
    private static NpgsqlCommand Command(ContentTransaction transaction, Lookup lookup)
    {
        var command = transaction.CreateCommand(lookup.Statement);
        _ = command.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Bigint) { Value = lookup.Id });
        command.Parameters.AddRange(lookup.Bound ?? []);
        return command;
    }

    // The first reading selects (id, value) among the rows not emptied; the reading of one row selects (value, emptied).
    private static async Task<StoredValue> StoredOfAsync(DbDataReader reader, Lookup lookup, CancellationToken cancellationToken)
    {
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return StoredValue.NotFound;
        }

        var first = lookup.First;
        var valueAt = first ? 1 : 0;
        var held = !await reader.IsDBNullAsync(valueAt, cancellationToken).ConfigureAwait(false);
        return new StoredValue(
            Found: true,
            first ? reader.GetInt64(0) : lookup.Id,
            held ? (byte[])reader.GetValue(valueAt) : null,
            Emptied: !first && reader.GetBoolean(1),
            held ? new ContentKey(reader.GetInt32(EpochColumn), (byte[])reader.GetValue(WrappedColumn)) : null,
            await AccommodationOfAsync(reader, cancellationToken).ConfigureAwait(false))
        {
            Withheld = reader.FieldCount > WithheldColumn && reader.GetBoolean(WithheldColumn),
        };
    }

    // The reading of an item selects, after its key, the form it received and the codes of its losses; the reading of a map or of an origin selects neither.
    private static async Task<ItemAccommodation?> AccommodationOfAsync(DbDataReader reader, CancellationToken cancellationToken)
    {
        if (reader.FieldCount <= LossesColumn || await reader.IsDBNullAsync(FormColumn, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return new ItemAccommodation(reader.GetString(FormColumn), reader.GetString(LossesColumn).Split(','));
    }

    // One arm per column, built only when that column is read: a mutant of an arm is covered only by the tests that read its column, not by every test that builds a reader.
    private static ColumnReading? ReadingOf(ProtectedColumn column) => column switch
    {
        _ when column == ContentColumns.RawText => new(CustodyItemKind.ItemText, CustodyStep.RawTextRead, ContentQueries.ReadRawText, ContentQueries.ReadFirstRawText) { UnderGrant = true },
        _ when column == ContentColumns.SanitizedText => new(CustodyItemKind.ItemText, CustodyStep.SanitizedTextRead, ContentQueries.ReadSanitizedText) { UnderGrant = true },
        _ when column == ContentColumns.PseudonymizedText => new(CustodyItemKind.ItemText, CustodyStep.PseudonymizedTextRead, ContentQueries.ReadPseudonymizedText) { UnderGrant = true },
        _ when column == ContentColumns.Occurrences => new(CustodyItemKind.ItemText, CustodyStep.OccurrencesRead, ContentQueries.ReadOccurrences) { UnderGrant = true },
        _ when column == ContentColumns.Entries => new(CustodyItemKind.ReversalMap, CustodyStep.ReversalEntriesRead, ContentQueries.ReadReversalEntries, ContentQueries.ReadFirstEntries),
        _ when column == ContentColumns.Origin => new(CustodyItemKind.IngestionBatch, CustodyStep.OriginRead, ContentQueries.ReadBatchOrigin) { UnderGrant = true },
        _ when column == ContentColumns.ReversalRequestText => new(CustodyItemKind.ReversalRequest, CustodyStep.ReversalRequestRead, ContentQueries.ReadReversalRequestText)
        {
            Reason = CustodyReason.AdministrativeAct,
        },
        _ => null,
    };

    private static ContentReadOutcome Unread(StoredValue stored) => stored switch
    {
        { LacksGrant: true } => ContentReadOutcome.WithoutGrant,
        { Found: false } => ContentReadOutcome.NotFound,
        { Emptied: true } => ContentReadOutcome.Emptied,
        { Withheld: true, Envelope: not null } => ContentReadOutcome.Withheld,
        _ => ContentReadOutcome.Empty,
    };

    private sealed record ColumnReading(CustodyItemKind Kind, CustodyStep Step, string Query, string? First = null)
    {
        public CustodyReason Reason { get; init; } = CustodyReason.ContentRead;

        /// <summary>Whether a person reads it only under a grant valid in the domain.</summary>
        public bool UnderGrant { get; init; }
    }

    private sealed record StoredTogether(long Item, ProtectedColumn Column, ColumnReading Reading, StoredValue Stored);

    private sealed record Lookup(string Statement, long Id, bool First, NpgsqlParameter[]? Bound = null);

    private sealed record StoredValue(bool Found, long RowId, byte[]? Envelope, bool Emptied = false, ContentKey? Key = null, ItemAccommodation? Accommodation = null)
    {
        /// <summary>Whether the item is not cleared for the version it holds, which only the reading of the sanitized text asks.</summary>
        public bool Withheld { get; init; }

        /// <summary>The grant the person reads under; null for the system.</summary>
        public long? Grant { get; init; }

        /// <summary>The reference of the term of that grant; null for the system or for a grant that declared none.</summary>
        public string? Term { get; init; }

        /// <summary>Whether the person who reads holds no grant valid in the domain, so nothing was looked up.</summary>
        public bool LacksGrant { get; init; }

        // Computed, not initialized once: the mutation reuses the test process, and a static initializer that already ran is never mutated.
        public static StoredValue NotFound => new(Found: false, 0, null);

        public static StoredValue WithoutGrant => NotFound with { LacksGrant = true };
    }
}
