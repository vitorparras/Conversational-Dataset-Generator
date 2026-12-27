using System.Globalization;
using System.Text;
using Core.Ingestion.Contracts.Dating;
using Core.Ingestion.Contracts.Reversal;
using Core.Persistence.Content;
using Core.Persistence.Content.Criteria;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Content.Reversal;
using Core.Persistence.Content.Writing;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Ingestion;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// What a copy of the storage shows to whoever has it and not the key: the dump the server writes and the files of the server read as bytes. The protected columns are
/// found in the catalog by their mark, each is seeded through the path of the application with a text of its own, and the detector says which of those texts a copy shows.
/// </summary>
internal static class OpaqueStorage
{
    private const int MinimumRun = 8;
    private const byte LineBreak = 0x0a;
    private const string MarkedColumns =
        "SELECT n.nspname || '.' || c.relname || '.' || a.attname FROM pg_description d "
        + "JOIN pg_class c ON c.oid = d.objoid JOIN pg_namespace n ON n.oid = c.relnamespace "
        + "JOIN pg_attribute a ON a.attrelid = d.objoid AND a.attnum = d.objsubid "
        + "WHERE d.classoid = 'pg_class'::regclass AND d.objsubid > 0 AND d.description LIKE 'protected:%' ORDER BY 1";

    /// <summary>The column of the raw text, as the catalog names it.</summary>
    public const string RawText = "content.item_text.raw_text";

    /// <summary>The column of the sanitized text.</summary>
    public const string SanitizedText = "content.item_text.sanitized_text";

    /// <summary>The column of the trail that translates the positions of the sanitized text back to the raw one.</summary>
    public const string SanitizationTrail = "content.item_text.sanitization_trail";

    /// <summary>The column of the occurrences found in the item and the destination of each.</summary>
    public const string Occurrences = "content.item_text.occurrences";

    /// <summary>The column of the pseudonymized text, sealed with the key of the item as the other texts of it.</summary>
    public const string PseudonymizedText = "content.item_text.pseudonymized_text";

    /// <summary>The column of the entries of the reversal map.</summary>
    public const string Entries = "content.reversal_map.entries";

    /// <summary>The column of the key of the item, wrapped: what it protects is the key in clear, which no copy of the storage may show.</summary>
    public const string ItemKey = "content.item_text.dek_wrapped";

    /// <summary>The column of the key of the map, wrapped.</summary>
    public const string MapKey = "content.reversal_map.dek_wrapped";

    /// <summary>The column of the origin a submission declared, sealed as the raw text is.</summary>
    public const string Origin = "content.batch_origin.origin";

    /// <summary>The column of the key of the origin, wrapped.</summary>
    public const string OriginKey = "content.batch_origin.dek_wrapped";

    /// <summary>The column of the shift of the dates of a domain, sealed with a purpose of its own.</summary>
    public const string DateShift = "content.date_shift.shift";

    /// <summary>The column of the key of the shift, wrapped.</summary>
    public const string DateShiftKey = "content.date_shift.dek_wrapped";

    /// <summary>The column of why a request to reverse a marker asks and what for, sealed with the purpose of the map.</summary>
    public const string RequestText = "content.reversal_request.justification";

    /// <summary>The column of the key of the request, wrapped.</summary>
    public const string RequestKey = "content.reversal_request.dek_wrapped";

    /// <summary>The column of the question a decision of criterion answers.</summary>
    public const string CriterionQuestion = "content.criterion_decision.question";

    /// <summary>The column of what was decided.</summary>
    public const string CriterionDecision = "content.criterion_decision.decision";

    /// <summary>The column of why it was decided.</summary>
    public const string CriterionReason = "content.criterion_decision.rationale";

    /// <summary>The column of the key of the decision, wrapped.</summary>
    public const string CriterionKey = "content.criterion_decision.dek_wrapped";

    /// <summary>The column of the term an entry of the glossary explains.</summary>
    public const string GlossaryTerm = "content.glossary_entry.term";

    /// <summary>The column of what the term means in the domain.</summary>
    public const string GlossaryMeaning = "content.glossary_entry.meaning";

    /// <summary>The column of the context the term appears in.</summary>
    public const string GlossaryContext = "content.glossary_entry.usage_context";

    /// <summary>The column of the example of an entry.</summary>
    public const string GlossaryExample = "content.glossary_entry.example";

    /// <summary>The column of what the term means in common use.</summary>
    public const string GlossaryCommonMeaning = "content.glossary_entry.common_meaning";

    /// <summary>The column of what tells the two meanings apart.</summary>
    public const string GlossaryDistinction = "content.glossary_entry.distinction";

    /// <summary>The column of the key of the entry, wrapped.</summary>
    public const string GlossaryKey = "content.glossary_entry.dek_wrapped";

    /// <summary>The word a doubt is about.</summary>
    public const string DoubtTerm = "content.glossary_doubt.term";

    /// <summary>The key of the term of a doubt.</summary>
    public const string DoubtKey = "content.glossary_doubt.dek_wrapped";

    /// <summary>The column of who receives what is exported.</summary>
    public const string ExportRecipient = "content.export_request.recipient";

    /// <summary>The column of the reference of the contract an export is asked for under.</summary>
    public const string ExportContract = "content.export_request.contract";

    /// <summary>The key of the recipient and of the contract of a request to export.</summary>
    public const string ExportRequestKey = "content.export_request.dek_wrapped";

    private static readonly string[] Seedable =
    [
        RawText, SanitizedText, SanitizationTrail, Occurrences, PseudonymizedText, Entries, Origin, RequestText, CriterionQuestion, CriterionDecision, CriterionReason,
        GlossaryTerm, GlossaryMeaning, GlossaryContext, GlossaryExample, GlossaryCommonMeaning, GlossaryDistinction, DoubtTerm, ExportRecipient, ExportContract,
    ];

    private static readonly string[] KeyColumns = [ItemKey, MapKey, OriginKey, DateShiftKey, RequestKey, CriterionKey, GlossaryKey, DoubtKey, ExportRequestKey];

    /// <summary>
    /// The columns whose value is drawn, not chosen, so no text of the seeding can be searched for in them: a few digits would be found by chance anywhere in a copy. They are
    /// filled through the path of the application all the same, and the test of the shift searches them in the forms a copy could show.
    /// </summary>
    private static readonly string[] Drawn = [DateShift];

    /// <summary>The columns the seeding fills with a text of its own, which a test may write in clear.</summary>
    public static IReadOnlyList<string> TextColumns => Seedable;

    /// <summary>The columns of the wrapped keys the seeding fills, whose key in clear a test may write.</summary>
    public static IReadOnlyList<string> KeyColumnsWrapped => KeyColumns;

    /// <summary>The columns the catalog marks as protected, as schema.table.column; the marks are the ones the migrations write.</summary>
    public static Task<IReadOnlyList<string>> MarkedColumnsAsync(ContentWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return ReadMarkedColumnsAsync(world.Database.OwnerConnectionString);
    }

    private static async Task<IReadOnlyList<string>> ReadMarkedColumnsAsync(string connectionString)
    {
        await using var connection = await Sql.OpenAsync(connectionString);
        await using var command = new NpgsqlCommand(MarkedColumns, connection);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var columns = new List<string>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            columns.Add(reader.GetString(0));
        }

        return columns;
    }

    /// <summary>
    /// Writes one text of its own into every marked column and a marker held in clear, all through the writer of the application. A marked column the writer
    /// cannot seed fails the test by name, as does a column the writer seeds that the catalog does not mark: neither is skipped.
    /// </summary>
    public static Task<Material> SeedAsync(ContentWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return SeedMarkedAsync(world);
    }

    private static async Task<Material> SeedMarkedAsync(ContentWorld world)
    {
        var seededFrom = await (await PostgresFixture.SharedAsync()).MomentAsync();
        var marked = await MarkedColumnsAsync(world);
        string[] known = [.. Seedable, .. KeyColumns, .. Drawn];
        Assert.Empty(marked.Except(known, StringComparer.Ordinal));
        Assert.Empty(known.Except(marked, StringComparer.Ordinal));
        var texts = Seedable.ToDictionary(column => column, column => $"zqx-{Guid.NewGuid():N}", StringComparer.Ordinal);
        var marker = ItemTexts.Marker();
        ItemOccurrence[] occurrences = [new(0, 1, texts[Occurrences], OccurrenceDestination.Remove)];
        var written = new NewItemText(texts[RawText], texts[PseudonymizedText], occurrences)
        {
            Sanitization = ItemTexts.Sanitization(texts[SanitizedText]) with { Trail = texts[SanitizationTrail] },
            Map = [new NewMapEntry(marker, texts[Entries], false, OccurrenceDestination.Pseudonymize)],
        };
        var item = await world.Writer.AddPseudonymizedItemAsync(1, written, TestContext.Current.CancellationToken);
        await AskForTheReversalAsync(world, (item, marker), texts[RequestText]);
        await OpenWithOriginAsync(world, texts[Origin]);
        Assert.Equal(
            CriterionOutcome.Recorded,
            await world.Criteria.RecordAsync(1, 3, new(texts[CriterionQuestion], texts[CriterionDecision], texts[CriterionReason]), TestContext.Current.CancellationToken));
        var entry = new GlossaryDraft(texts[GlossaryTerm], texts[GlossaryMeaning], texts[GlossaryContext], texts[GlossaryExample])
        {
            CommonMeaning = texts[GlossaryCommonMeaning],
            Distinction = texts[GlossaryDistinction],
        };
        Assert.Equal(GlossaryOutcome.Recorded, (await world.Glossary.RecordAsync(1, 3, entry, TestContext.Current.CancellationToken)).Outcome);
        await SeededAssignments.EveryoneAsync(world.Database, 1);
        _ = await world.RaiseDoubtAsync(texts[DoubtTerm], item);
        _ = await SeededExportRequests.AskAsync(world, texts[ExportRecipient], texts[ExportContract]);
        Assert.Equal(DateShiftOutcome.Kept, (await world.DateShifts.EstablishAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, TestContext.Current.CancellationToken)).Outcome);
        await AssertEveryMarkedColumnHoldsSomethingAsync(world, marked);
        return new Material(texts, marker) { Keys = await KeysInClearAsync(world), SeededFrom = seededFrom };
    }

    /// <summary>Asks, as the curator of the world, for the reversal of the marker of the item, with the text given as why; the storage seals it in a row of its own with a key of its own.</summary>
    private static async Task AskForTheReversalAsync(ContentWorld world, (long Item, string Marker) of, string reason)
    {
        var draft = new ReversalRequestDraft { Item = of.Item.ToString(CultureInfo.InvariantCulture), Marker = of.Marker, Term = "30", Reason = reason, Use = "zqx-uso" };
        var asked = await world.ReversalRequests.AskAsync(1, 3, draft, TestContext.Current.CancellationToken);
        Assert.Equal(ReversalOutcome.Recorded, asked.Outcome);
    }

    /// <summary>Opens a batch whose submission declared an origin, which the application seals in a row of its own with a key of its own.</summary>
    private static async Task OpenWithOriginAsync(ContentWorld world, string origin)
    {
        var receipt = new SubmissionReceipt("0123456789abcdef0123456789abcdef", 1, new string('0', 64));
        var opening = new BatchOpening(IngestionWorld.Domain, IngestionWorld.Person, null, new SubmissionOpening(receipt, OriginDeclaration.Declared(world.Content, IngestionWorld.Domain, origin)));
        var opened = await IngestionWorld.BatchesOf(world).OpenAsync(opening, TestContext.Current.CancellationToken);
        Assert.Equal(BatchOutcome.Opened, opened.Outcome);
    }

    /// <summary>
    /// The positive control of the seeding: a marked column the writer did not fill would be read as hidden by a search that had nothing to find in it,
    /// so each marked column must hold a value, and the one that does not fails the test by name.
    /// </summary>
    private static async Task AssertEveryMarkedColumnHoldsSomethingAsync(ContentWorld world, IReadOnlyList<string> marked)
    {
        var empty = new List<string>();
        foreach (var column in marked)
        {
            var parts = column.Split('.');
            // nosemgrep: sql-concatenation-csharp interpolates the names of a column read from the catalog of a throwaway database, never input.
            var filled = await world.AsSuperuserInDomainAsync(1, $"SELECT count(*) FROM {parts[0]}.{parts[1]} WHERE {parts[2]} IS NOT NULL");
            if ((long)filled! == 0)
            {
                empty.Add(column);
            }
        }

        Assert.Empty(empty);
    }

    /// <summary>
    /// The dump of the database and the places in the files of the server where any of the texts or of the extra needles are, with the files forced to disk first. The texts,
    /// the marker and the keys are drawn by the seeding, so with no extra needle the search reads the files written since it began; an extra needle may be one no test draws,
    /// as the synthetic key is, which a file written before could hold, so with any the search reads every file.
    /// </summary>
    public static Task<Observation> ObserveAsync(ContentWorld world, Material material, params byte[][] extraNeedles)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(material);
        var texts = material.Texts.Values.Append(material.Marker);
        return ObserveNeedlesAsync(world, material, [.. texts.Select(Encoding.UTF8.GetBytes), .. extraNeedles], extraNeedles.Length == 0);
    }

    /// <summary>The key of the row of each table in clear, unwrapped the way the path of the application does: this is what a copy of the storage must never show.</summary>
    private static async Task<IReadOnlyDictionary<string, byte[]>> KeysInClearAsync(ContentWorld world)
    {
        var keys = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var column in KeyColumns)
        {
            var table = column[..column.LastIndexOf('.')];
            // nosemgrep: sql-concatenation-csharp interpolates the name of a table fixed above, never input.
            var epoch = (int)(await world.AsSuperuserInDomainAsync(1, $"SELECT dek_epoch FROM {table} ORDER BY id DESC LIMIT 1"))!;
            // nosemgrep: sql-concatenation-csharp interpolates the name of a table fixed above, never input.
            var wrapped = (byte[])(await world.AsSuperuserInDomainAsync(1, $"SELECT dek_wrapped FROM {table} ORDER BY id DESC LIMIT 1"))!;
            using var key = world.Keys.Unwrap(epoch, wrapped);
            keys[column] = key.AsSpan().ToArray();
        }

        return keys;
    }

    private static async Task<Observation> ObserveNeedlesAsync(ContentWorld world, Material material, byte[][] needles, bool allDrawn)
    {
        var fixture = await PostgresFixture.SharedAsync();
        Task<IReadOnlyList<PostgresFixture.FileMatch>> Search(byte[][] sought) =>
            allDrawn ? fixture.ServerFilesWrittenSinceHoldingAsync(material.SeededFrom, sought) : fixture.ServerFilesHoldingAsync(sought);
        var files = await Search(needles);
        var keysInFiles = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (column, key) in material.Keys)
        {
            if ((await Search(KeyNeedles(key))).Count > 0)
            {
                _ = keysInFiles.Add(column);
            }
        }

        return new Observation(await world.Database.DumpAsync(), files) { KeysInFiles = keysInFiles };
    }

    /// <summary>
    /// What the search of the files takes for a key, all together so that a match names its column: the bytes raw, as the server writes a bytea into its files, and the two
    /// ways of writing them as hex, which never hold a line break. The search reads line by line, so a key that holds line breaks is searched by every run without one that is
    /// long enough not to match by chance, and a key whose runs are all too short is searched by its hex alone: what is drawn for the key never stops the test, and no needle is
    /// shorter than the minimum.
    /// </summary>
    internal static byte[][] KeyNeedles(byte[] key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return
        [
            .. RunsWithoutLineBreak(key).Where(run => run.Length >= MinimumRun),
            Encoding.ASCII.GetBytes(Convert.ToHexStringLower(key)),
            Encoding.ASCII.GetBytes(Convert.ToHexString(key)),
        ];
    }

    private static IEnumerable<byte[]> RunsWithoutLineBreak(byte[] key)
    {
        var start = 0;
        for (var index = 0; index <= key.Length; index++)
        {
            if (index == key.Length || key[index] == LineBreak)
            {
                yield return key[start..index];
                start = index + 1;
            }
        }
    }

    /// <summary>The columns, among those given, whose text the observation shows, in the dump as text or as the hex a bytea is dumped in, or in any file of the server.</summary>
    public static IReadOnlyList<string> ColumnsShown(Observation observation, Material material, params string[] columns)
    {
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(material);
        return [.. columns.Where(column => ShownBy(observation, material, column)).Order(StringComparer.Ordinal)];
    }

    private static bool ShownBy(Observation observation, Material material, string column) =>
        material.Keys.TryGetValue(column, out var key)
            ? observation.Dump.Contains(Convert.ToHexStringLower(key), StringComparison.Ordinal) || observation.KeysInFiles.Contains(column)
            : observation.ShowsInDump(material.Texts[column]) || observation.ShowsInFiles(material.Texts[column]);

    /// <summary>The synthetic key in the ways a dump or a record writes bytes: hex in both cases, with dashes, and base64 with or without padding and in its URL form.</summary>
    public static IReadOnlyList<string> KeyAsText()
    {
        var key = SyntheticCustody.KeyBytes();
        var base64 = Convert.ToBase64String(key);
        return
        [
            Convert.ToHexString(key),
            Convert.ToHexStringLower(key),
            BitConverter.ToString(key),
            base64,
            base64.TrimEnd('='),
            base64.TrimEnd('=').Replace('+', '-').Replace('/', '_'),
        ];
    }

    /// <summary>
    /// The synthetic key as the search of the files takes it: raw, and each of its written forms. The search reads line by line, so a key with a line break could not be found
    /// whole, which is a reason to stop and not to search for less.
    /// </summary>
    public static IReadOnlyList<byte[]> KeyAsNeedles()
    {
        var key = SyntheticCustody.KeyBytes();
        return key.Contains((byte)'\n')
            ? throw new InvalidOperationException("The synthetic key holds a line break, which the search of the files cannot match.")
            : [key, .. KeyAsText().Select(Encoding.UTF8.GetBytes)];
    }

    /// <summary>The texts seeded: one per marked column, by the name of the column, and the marker left in clear.</summary>
    /// <param name="Texts">The text of each protected column; the one of the entries is the original the marker stands for.</param>
    /// <param name="Marker">The marker the item holds, kept in clear on purpose, since it keeps nothing of the original.</param>
    internal sealed record Material(IReadOnlyDictionary<string, string> Texts, string Marker)
    {
        /// <summary>The key of each row in clear, by the column that wraps it.</summary>
        public IReadOnlyDictionary<string, byte[]> Keys { get; init; } = new Dictionary<string, byte[]>();

        /// <summary>The moment by the clock of the server before the seeding drew anything: no file left as it was before it can hold what was drawn.</summary>
        public required PostgresFixture.ServerMoment SeededFrom { get; init; }

        /// <summary>Every marked column the seeding filled.</summary>
        public IEnumerable<string> Columns => Texts.Keys.Concat(Keys.Keys);

        /// <summary>What the column would hold if it were written in clear.</summary>
        public byte[] InClear(string column) => Keys.TryGetValue(column, out var key) ? key : Encoding.UTF8.GetBytes(Texts[column]);
    }

    /// <summary>What the copy of the storage shows: the dump of the database and the matches in the files of the server.</summary>
    /// <param name="Dump">What pg_dump wrote, with the data as inserts.</param>
    /// <param name="Files">Where the files of the server hold any needle, and what matched.</param>
    internal sealed record Observation(string Dump, IReadOnlyList<PostgresFixture.FileMatch> Files)
    {
        /// <summary>The columns whose key the search of the files found, raw or as hex.</summary>
        public IReadOnlySet<string> KeysInFiles { get; init; } = new HashSet<string>();

        /// <summary>Whether the dump holds the text, written as text or as the hex of its bytes, which is how a bytea column is dumped.</summary>
        public bool ShowsInDump(string text) =>
            Dump.Contains(text, StringComparison.Ordinal) || Dump.Contains(Convert.ToHexStringLower(Encoding.UTF8.GetBytes(text)), StringComparison.Ordinal);

        /// <summary>Whether any file of the server holds the text.</summary>
        public bool ShowsInFiles(string text) => Files.Any(match => string.Equals(match.Text, text, StringComparison.Ordinal));

        /// <summary>The matches in the files that are none of the texts seeded: what a search for the key found, if it found anything.</summary>
        public IEnumerable<PostgresFixture.FileMatch> FilesBeyond(Material material) =>
            Files.Where(match => !string.Equals(match.Text, material.Marker, StringComparison.Ordinal) && !material.Texts.Values.Contains(match.Text, StringComparer.Ordinal));

        /// <summary>Whether the dump holds any of the forms.</summary>
        public bool DumpShowsAny(IEnumerable<string> forms) => forms.Any(form => Dump.Contains(form, StringComparison.OrdinalIgnoreCase));
    }
}
