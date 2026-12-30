using System.Text.RegularExpressions;
using Core.Persistence.Content;
using Core.Persistence.ServerGuarantees;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>A read of a table of texts is free of text only when it is a query of the system and nothing in that query reaches a text of the table; anything else is still a read of a text.</summary>
public sealed class TextFreeReadsTests
{
    private const string ItemText = "content.item_text";

    // A new query that opens no text, or one that starts or stops opening it, fails here until who wrote it lists it, so that the review sees it.
    private static readonly string[] FreeOfItemText =
    [
        nameof(ContentQueries.CloseExportRequestCheck), nameof(ContentQueries.InsertExportFindings), nameof(ContentQueries.InsertSanitizationRerun), nameof(ContentQueries.ReadEpochsInUse),
        nameof(ContentQueries.ReadEveryExportRequest), nameof(ContentQueries.ReadExportFindings), nameof(ContentQueries.ReadExportItems), nameof(ContentQueries.ReadExportMaps), nameof(ContentQueries.ReadExportRequest),
        nameof(ContentQueries.ReadExportRequests), nameof(ContentQueries.ReadExportRequestsToDecide), nameof(ContentQueries.ReadExportStructure),
        nameof(ContentQueries.ReadItemBatch), nameof(ContentQueries.ReadItemHeld),
        nameof(ContentQueries.ReadItemKeysAfter), nameof(ContentQueries.ReadItemsNotEmptied), nameof(ContentQueries.ReadItemsNotEmptiedAfter),
        nameof(ContentQueries.ReadOlderItemKeys), nameof(ContentQueries.ReadRerunBatch), nameof(ContentQueries.ReadRerunPending),
        nameof(ContentQueries.ReadRerunRefusals), nameof(ContentQueries.ReadRerunSituation), nameof(ContentQueries.ReadSetDigest),
        nameof(ContentQueries.ReadVersionBackInUse), nameof(ContentQueries.RemoveBatchItemMarkers), nameof(ContentQueries.RemoveBatchItems),
        nameof(ContentQueries.RewrapItemKey),
    ];

    private static readonly string[] FreeOfReversalMap =
    [
        nameof(ContentQueries.InsertSanitizationRerun), nameof(ContentQueries.ReadEpochsInUse), nameof(ContentQueries.ReadExportMaps),
        nameof(ContentQueries.ReadMapKeysAfter), nameof(ContentQueries.ReadMapOfItem), nameof(ContentQueries.ReadOlderMapKeys),
        nameof(ContentQueries.ReadRerunBatch), nameof(ContentQueries.ReadRerunPending), nameof(ContentQueries.ReadRerunSituation),
        nameof(ContentQueries.RemoveBatchMaps), nameof(ContentQueries.RewrapMapKey),
    ];

    private static readonly string[] FreeOfBatchOrigin =
    [
        nameof(ContentQueries.ReadEpochsInUse), nameof(ContentQueries.ReadOlderOriginKeys), nameof(ContentQueries.ReadOriginKeysAfter), nameof(ContentQueries.RewrapOriginKey),
    ];

    public static TheoryData<string, string[]> FreeByTable => new()
    {
        { ItemText, FreeOfItemText },
        { "content.reversal_map", FreeOfReversalMap },
        { "content.batch_origin", FreeOfBatchOrigin },
    };

    /// <summary>Every column of a text the comparison counts the reads of, with its table.</summary>
    public static TheoryData<string, string> Texts => new()
    {
        { "item_text", "raw_text" },
        { "item_text", "sanitized_text" },
        { "item_text", "pseudonymized_text" },
        { "item_text", "occurrences" },
        { "item_text", "sanitization_trail" },
        { "reversal_map", "entries" },
        { "batch_origin", "origin" },
    };

    [Theory]
    [MemberData(nameof(FreeByTable))]
    public void QueriesOfTheSystemFreeOfTheTextOfTheTableAreTheseAndNoOther(string table, string[] expected)
    {
        var free = ContentQueries.All.Where(query => TextFreeReads.Holds(table, Logged(query.Value))).Select(query => query.Key);

        Assert.Equal(expected.Order(StringComparer.Ordinal), free.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void QueryIsKnownWithItsParametersNumberedAsTheServerLogsThemAndNotByTheirNames()
    {
        const string Query = ContentQueries.CloseExportRequestCheck;
        var logged = Query
            .Replace("@outcome", "$1", StringComparison.Ordinal).Replace("@codes", "$2", StringComparison.Ordinal)
            .Replace("@kinds", "$3", StringComparison.Ordinal).Replace("@id", "$4", StringComparison.Ordinal);

        Assert.True(TextFreeReads.Holds(ItemText, logged));
        Assert.False(TextFreeReads.Holds(ItemText, Query));
        Assert.False(TextFreeReads.Holds(ItemText, logged.Replace("$4", "@id", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("SELECT position FROM content.item_text WHERE id = $1")]
    [InlineData("<not logged>")]
    [InlineData("<previously logged>")]
    [InlineData("")]
    public void StatementThatIsNoQueryOfTheSystemIsNotFreeOfTextWhateverItTakes(string statement) => Assert.False(TextFreeReads.Holds(ItemText, statement));

    [Fact]
    public void QueryOfTheSystemCutShortOrWithSomethingAddedIsNotFreeOfText()
    {
        var query = Logged(ContentQueries.ReadExportStructure);

        Assert.True(TextFreeReads.Holds(ItemText, query));
        Assert.False(TextFreeReads.Holds(ItemText, query[..^1]));
        Assert.False(TextFreeReads.Holds(ItemText, query + " /* added */"));
    }

    [Fact]
    public void QueryFreeOfTheTextOfOneTableIsNotFreeOfTheTextOfAnotherItDoesNotRead() =>
        Assert.False(TextFreeReads.Holds("content.batch_origin", Logged(ContentQueries.ReadExportStructure)));

    [Theory]
    [MemberData(nameof(Texts))]
    public void TextReachedInAnyPartOfTheQueryIsTaken(string table, string column)
    {
        string[] queries =
        [
            $"SELECT {column} FROM content.{table}",
            $"SELECT t.{column} FROM content.{table} t",
            $"SELECT t.id FROM content.{table} t WHERE t.{column} IS NOT NULL",
            $"SELECT t.id FROM content.{table} t JOIN content.ingestion_batch b ON b.code = t.{column}",
            $"SELECT t.id FROM content.{table} t ORDER BY t.{column}",
            $"SELECT b.id FROM content.ingestion_batch b WHERE EXISTS (SELECT 1 FROM content.{table} t WHERE t.{column} = @value)",
            $"SELECT pg_catalog.length(t.{column}::text) FROM content.{table} t",
        ];

        Assert.All(queries, query => Assert.False(TextFreeReads.TakesNoText(table, query)));
    }

    [Theory]
    [MemberData(nameof(Texts))]
    public void DigestOfTheSealedValueIsNotTheTextButTheValueBesideItOrADigestOfSomethingElseMadeOfItIs(string table, string column)
    {
        var digest = $"pg_catalog.sha256(pg_catalog.convert_to(t.{column}::text, 'UTF8'))";
        var ofAPart = $"pg_catalog.sha256(pg_catalog.convert_to(pg_catalog.lower(t.{column}::text), 'UTF8'))";

        Assert.True(TextFreeReads.TakesNoText(table, $"SELECT {digest} FROM content.{table} t"));
        Assert.False(TextFreeReads.TakesNoText(table, $"SELECT {digest}, t.{column} FROM content.{table} t"));
        Assert.False(TextFreeReads.TakesNoText(table, $"SELECT {ofAPart} FROM content.{table} t"));
    }

    [Theory]
    [InlineData("SELECT t.position FROM content.item_text t")]
    [InlineData("SELECT count(*) FROM content.item_text")]
    [InlineData("SELECT t.id, m.id FROM content.item_text AS t JOIN content.reversal_map AS m ON m.item_id = t.id")]
    [InlineData("SELECT t.dek_epoch, t.DEK_WRAPPED FROM content.item_text t")]
    [InlineData("select T.Position from content.item_text as t")]
    [InlineData("SELECT t.id FROM content.item_text t WHERE t.position IN (1, 2)")]
    [InlineData("SELECT t.id FROM content.item_text t WHERE t.id IN (SELECT a.item_id FROM content.annotation a JOIN content.ingestion_batch b ON b.id = a.batch_id)")]
    [InlineData("SELECT t.id FROM content.item_text t, (SELECT 1 AS one) o JOIN content.ingestion_batch b ON b.id = o.one")]
    public void QueryThatTakesOnlyWhatIsKeptInClearOrAKeyTakesNoText(string query) => Assert.True(TextFreeReads.TakesNoText("item_text", query));

    [Theory]
    [InlineData("SELECT * FROM content.item_text")]
    [InlineData("SELECT t.* FROM content.item_text t")]
    [InlineData("SELECT t FROM content.item_text t")]
    [InlineData("SELECT pg_catalog.to_jsonb(t) FROM content.item_text  AS  t")]
    [InlineData("SELECT pg_catalog.to_jsonb(item_text) FROM content.item_text")]
    [InlineData("SELECT t.id FROM content.item_text t WHERE t IS NOT NULL")]
    [InlineData("SELECT t.unknown_column FROM content.item_text t")]
    [InlineData("SELECT t.item_id FROM content.item_text t")]
    [InlineData("SELECT t.entries FROM content.item_text t")]
    [InlineData("SELECT b FROM content.item_text AS t(a, b)")]
    [InlineData("SELECT t.id FROM content.item_text t NATURAL JOIN content.ingestion_batch b")]
    [InlineData("TABLE content.item_text")]
    [InlineData("SELECT t.id FROM content.item_text t -- note")]
    [InlineData("SELECT t.id /* note */ FROM content.item_text t")]
    [InlineData("SELECT t.\"id\" FROM content.item_text t")]
    [InlineData("SELECT \"T\" FROM content.item_text \"T\"")]
    [InlineData("select t from content.item_text as t")]
    [InlineData("SELECT T FROM content.item_text T")]
    [InlineData("SELECT _t FROM content.item_text _t")]
    [InlineData("SELECT RAW_TEXT FROM content.item_text")]
    [InlineData("SELECT t.id FROM content.item_text t ORDER BY RAW_TEXT")]
    [InlineData("SELECT t.id, pg_catalog.to_jsonb(U) FROM content.item_text t JOIN CONTENT.ITEM_TEXT U ON U.id = t.id")]
    [InlineData("SELECT w.b FROM (content.item_text CROSS JOIN content.ingestion_batch) AS w(a, b)")]
    [InlineData("SELECT pg_catalog.to_jsonb(w) FROM (content.item_text t JOIN content.ingestion_batch b ON b.id = t.batch_id) AS w")]
    [InlineData("SELECT pg_catalog.to_jsonb(w) FROM (chosen JOIN content.item_text t ON t.id = chosen.id) AS w")]
    [InlineData("SELECT w.b FROM content.ingestion_batch g LEFT JOIN (unnest(@items::bigint[]) AS i (id) JOIN content.item_text t ON t.id = i.id) AS w (a, b) ON w.a = g.id")]
    [InlineData("SELECT w FROM content.ingestion_batch g CROSS JOIN ((SELECT 1 AS one) AS o CROSS JOIN content.item_text) AS w")]
    [InlineData("SELECT pg_catalog.to_jsonb(w) FROM content.ingestion_batch g, ((SELECT a.item_id FROM content.annotation a) AS c JOIN content.item_text t ON t.id = c.item_id) AS w")]
    [InlineData("SELECT _text_of (t.id) FROM content.item_text t")]
    [InlineData("SELECT pg_catalog.table_to_xml('content.item_text', true, false, '') FROM content.item_text t")]
    [InlineData("SELECT TEXT_OF(t.id) FROM content.item_text t")]
    [InlineData("SELECT public.text_of(t.id) FROM content.item_text t")]
    [InlineData("SELECT content.text_of(t.id) FROM content.item_text t")]
    [InlineData("SELECT text_of(t.id) FROM content.item_text t")]
    [InlineData("SELECT t.id FROM content.item_text t JOIN public.item_condition c ON c.item_id = t.id")]
    [InlineData("SELECT l.id FROM content.item_listing l")]
    public void QueryWhoseFormHidesWhatItTakesIsHeldToTakeTheText(string query) => Assert.False(TextFreeReads.TakesNoText("item_text", query));

    /// <summary>The query as the server logs it, with a number in the place of each name.</summary>
    internal static string Logged(string query) => Regex.Replace(query, @"@\w+", "$$1", RegexOptions.None, TimeSpan.FromSeconds(1));
}
