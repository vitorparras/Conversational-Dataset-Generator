using Core.Persistence.Content.Arbitrating;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Custody.Chain;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Exporting.ExportReading;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Exporting;

/// <summary>Reads, in the snapshot of the gathering, everything of it but the texts, and exchanges the number of each item for its code.</summary>
internal static class ExportRecords
{
    /// <summary>What leaves without the texts, and the items whose texts are still to be read, each with its number. An item that leaves whole has to hold its text.</summary>
    internal static async Task<(GatheredContent Content, IReadOnlyList<(long Id, GatheredItem Item)> Untold)> ReadAsync(
        CustodyScope scope, long campaign, ExportFacts facts, ExportChoice choice, CancellationToken cancellationToken)
    {
        var codes = facts.Items.ToDictionary(item => item.Standing.Id, item => item.Code);
        var whole = choice.Items.ToHashSet(StringComparer.Ordinal);
        var inFiles = choice.Undecidable.Concat(whole).ToHashSet(StringComparer.Ordinal);
        Bound[] of = [new("campaign", NpgsqlDbType.Bigint, campaign)];
        Bound[] asked = [new("items", AssignmentWriting.IdentifierArray, codes.Where(item => inFiles.Contains(item.Value)).Select(item => item.Key).ToArray())];

        var items = await RowsAsync(scope, ContentQueries.ReadExportStructure, asked, row => (Id: row.GetInt64(0), Batch: row.GetInt64(1), Item: whole.Contains(codes[row.GetInt64(0)]) ? ItemOf(row, codes) : null), cancellationToken).ConfigureAwait(false);
        var batches = items.ToDictionary(item => codes[item.Id], item => item.Batch, StringComparer.Ordinal);
        var materials = items.Where(item => item.Item is not null).Select(item => (long?)item.Batch).ToHashSet();
        var readings = await RowsAsync(scope, ContentQueries.ReadExportReadings, of, row => (Reading: ReadingOf(row, codes), Stale: row.GetInt32(19)), cancellationToken).ConfigureAwait(false);
        var kept = readings.Where(one => one.Reading.Item is { } item ? inFiles.Contains(item) : materials.Contains(one.Reading.Batch)).ToList();
        var resolutions = await RowsAsync(scope, ContentQueries.ReadExportResolutions, of, row => ResolutionOf(row, codes), cancellationToken).ConfigureAwait(false);
        var content = new GatheredContent
        {
            Domain = facts.Domain,
            Batches = batches,
            Readings = [.. kept.Select(one => one.Reading)],
            WholeReadingsLeftOut = readings.Count(one => one.Reading is { Item: null, Batch: { } batch } && !materials.Contains(batch)),
            StaleSupports = kept.Sum(one => one.Stale),
            Resolutions = [.. resolutions.Where(resolution => inFiles.Contains(resolution.Item))],
            Campaign = await CampaignAsync(scope, facts.Version, of, codes, cancellationToken).ConfigureAwait(false),
        };
        return (content, [.. items.Where(item => item.Item is not null).Select(item => (item.Id, item.Item!))]);
    }

    private static async Task<GatheredCampaign> CampaignAsync(CustodyScope scope, string version, Bound[] of, Dictionary<long, string> codes, CancellationToken cancellationToken)
    {
        var declared = (await RowsAsync(scope, ContentQueries.ReadExportRules, of, RulesOf, cancellationToken).ConfigureAwait(false)).Single();
        var seeds = await RowsAsync(scope, ContentQueries.ReadCampaignDraws, of, row => row.GetString(0), cancellationToken).ConfigureAwait(false);
        return declared with
        {
            LaterSeeds = seeds[1..],
            People = await RowsAsync(scope, ContentQueries.ReadExportPeople, of, row => new GatheredPerson(row.GetString(0), row.GetBoolean(1)), cancellationToken).ConfigureAwait(false),
            Drawn = await RowsAsync(
                scope,
                ContentQueries.ReadExportDrawn,
                of,
                row => new GatheredDrawnItem(codes[row.GetInt64(0)], row.GetFieldValue<string[]>(1), row.GetBoolean(2)),
                cancellationToken).ConfigureAwait(false),
            Withheld = await RowsAsync(
                scope, ContentQueries.ReadCategoriesWithheld, [new("version", NpgsqlDbType.Text, version)], row => row.GetString(0), cancellationToken).ConfigureAwait(false)
        };
    }

    private static GatheredItem ItemOf(NpgsqlDataReader row, Dictionary<long, string> codes) => new(codes[row.GetInt64(0)], row.GetString(2))
    {
        Position = NumberOf(row, 3),
        RepliesTo = NumberOf(row, 4),
        SaidAt = row.IsDBNull(5) ? null : row.GetFieldValue<DateTimeOffset>(5),
        AuthorMarker = WordOf(row, 6),
        SanitizationVersion = row.GetString(7),
        ModelVersion = WordOf(row, 8),
        RepeatedContent = row.IsDBNull(9) ? null : row.GetInt64(9),
    };

    private static GatheredReading ReadingOf(NpgsqlDataReader row, Dictionary<long, string> codes) => new(CodeOf(row, 0, codes), row.IsDBNull(1) ? null : row.GetInt64(1), row.GetString(2))
    {
        IsSecondPass = row.GetBoolean(3),
        IsIndependent = !row.GetBoolean(4),
        HadSuggestion = row.GetBoolean(5),
        Categories = LinesOf(row, 6),
        Principal = WordOf(row, 7),
        IsPrincipalDerived = row.GetBoolean(8),
        AxisValues = LinesOf(row, 9),
        UndecidedReason = WordOf(row, 10),
        IsSupportedByTheWhole = row.GetBoolean(11),
        Scope = new GatheredScope(CodeOf(row, 12, codes), CodeOf(row, 13, codes), row.IsDBNull(14) ? null : row.GetBoolean(14), NumberOf(row, 15)),
        Support = row.IsDBNull(16) ? [] : SupportOf(row.GetFieldValue<long[]>(16), row.GetFieldValue<int[]>(17), row.GetFieldValue<int[]>(18), codes),
    };

    // An item out of the campaign has no code here: no file could name it.
    private static List<GatheredSupport> SupportOf(long[] items, int[] starts, int[] ends, Dictionary<long, string> codes) =>
        [.. items.Index().Where(span => codes.ContainsKey(span.Item)).Select(span => new GatheredSupport(codes[span.Item], starts[span.Index], ends[span.Index]))];

    private static GatheredResolution ResolutionOf(NpgsqlDataReader row, Dictionary<long, string> codes)
    {
        var motive = row.GetString(2);
        return Enum.GetValues<ResolutionMotive>().Any(known => Divergences.CodeOf(known) == motive)
            ? new GatheredResolution(codes[row.GetInt64(0)], WordOf(row, 1), motive, WordOf(row, 3))
            : throw new InvalidOperationException("The motive of a resolution is not one of the list.");
    }

    private static GatheredCampaign RulesOf(NpgsqlDataReader row) => new()
    {
        Form = row.GetString(0),
        PairPercent = row.GetInt32(1),
        RepeatPercent = row.GetInt32(2),
        RepeatDays = row.GetInt32(3),
        FloorPercent = row.GetInt32(4),
        CountsCategories = row.GetBoolean(5),
        CountsPrincipal = row.GetBoolean(6),
        CountsAxes = row.GetBoolean(7),
        BoundaryTolerance = row.GetInt32(8),
        Credit = row.GetString(9),
        Distance = row.GetString(10),
        Arbitration = row.GetString(11),
        HasSuggestion = row.GetBoolean(12),
        Stop = row.GetString(13),
        Seed = row.GetString(14),
        IsDrawnByCode = row.GetBoolean(15),
        Taxonomy = row.GetString(16),
    };

    private static string? CodeOf(NpgsqlDataReader row, int column, Dictionary<long, string> codes) => row.IsDBNull(column) ? null : codes.GetValueOrDefault(row.GetInt64(column));

    private static string? WordOf(NpgsqlDataReader row, int column) => row.IsDBNull(column) ? null : row.GetString(column);

    private static int? NumberOf(NpgsqlDataReader row, int column) => row.IsDBNull(column) ? null : row.GetInt32(column);
}
