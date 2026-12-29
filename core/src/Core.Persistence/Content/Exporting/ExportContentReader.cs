using System.Data;
using System.Security.Cryptography;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Reading;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Npgsql;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Exporting;

/// <summary>
/// Gathers what the files of a campaign are made of, all of it from one snapshot, so that nothing written meanwhile mixes two states. The texts are opened block by block, each block only after the chain took
/// one event for each of its texts, all in one writing.
/// </summary>
public sealed class ExportContentReader
{
    private const int Block = 500;

    private static readonly RetryPlan Conflicts = RetryPlan.OfTheChain();

    private static readonly string NoText = Convert.ToHexStringLower(SHA256.HashData([]));

    // Static, so it lives with the process and is never disposed: a gathering holds a connection for as long as it lasts, and what it read in memory.
    private static readonly SemaphoreSlim Gathering = new(1, 1);

    private readonly NpgsqlDataSource dataSource;
    private readonly ProtectedContentReader texts;

    /// <summary>The reader over the database and the texts it keeps sealed.</summary>
    /// <param name="dataSource">The source with the credential of the application.</param>
    /// <param name="texts">Records each reading and opens the text.</param>
    public ExportContentReader(NpgsqlDataSource dataSource, ProtectedContentReader texts)
    {
        this.dataSource = dataSource;
        this.texts = texts;
    }

    /// <summary>Gathers the campaign, in the name of the system, one at a time in the process: who waits holds no connection. Who asks has to be judged before.</summary>
    /// <param name="domainId">The domain of the campaign.</param>
    /// <param name="campaign">The campaign.</param>
    /// <param name="choosing">Says what leaves, from what is recorded at the moment of the snapshot.</param>
    /// <param name="cancellationToken">Cancels the gathering.</param>
    public async Task<ExportGathering> GatherAsync(int domainId, long campaign, ExportChoosing choosing, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(choosing);
        await Gathering.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Of(SystemWork.Assignment), domainId, IsolationLevel.RepeatableRead, cancellationToken).ConfigureAwait(false);
            await using (transaction.ConfigureAwait(false))
            {
                return await GatheredAsync(transaction, domainId, campaign, choosing, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _ = Gathering.Release();
        }
    }

    private async Task<ExportGathering> GatheredAsync(ContentTransaction transaction, int domainId, long campaign, ExportChoosing choosing, CancellationToken cancellationToken)
    {
        var scope = transaction.AsCustodyScope();
        if (await ExportReading.InScopeAsync(scope, campaign, cancellationToken).ConfigureAwait(false) is not { } facts || choosing(facts) is not { } choice)
        {
            return new ExportGathering();
        }

        if (WithoutText(facts, choice) is { } stopped)
        {
            return stopped;
        }

        var (content, untold) = await ExportRecords.ReadAsync(scope, campaign, facts, choice, cancellationToken).ConfigureAwait(false);
        if (choice.KeepsTextsClosed)
        {
            return new ExportGathering { Content = await NamedAsync([.. untold.Select(one => one.Item)], choice.OpensNamesOf).ConfigureAwait(false) };
        }

        var items = new List<GatheredItem>(untold.Count);
        foreach (var block in untold.Chunk(Block))
        {
            var read = await texts.ReadTogetherAsync(
                transaction, domainId, [.. block.Select(item => (item.Id, ContentColumns.PseudonymizedText))], Conflicts, cancellationToken).ConfigureAwait(false);
            foreach (var (item, reading) in block.Select(one => one.Item).Zip(read))
            {
                if (reading.TextOrNone() is not { } text)
                {
                    return new ExportGathering { Unread = item.Code, Reason = reading.Outcome };
                }

                items.Add(item with { Text = text });
            }
        }

        return new ExportGathering { Content = await NamedAsync(items, _ => true).ConfigureAwait(false) };

        async Task<GatheredContent> NamedAsync(IReadOnlyList<GatheredItem> gathered, Func<string, bool> opens)
        {
            var inFiles = facts.Items.Where(item => content.Batches.ContainsKey(item.Code) && opens(item.Code)).ToDictionary(item => item.Standing.Id, item => item.Code);
            return content with { Items = gathered, Names = await NamesAsync(transaction, domainId, inFiles, cancellationToken).ConfigureAwait(false) };
        }
    }

    // The messages of a material are one conversation, and what one of them names another may repeat; a comment answers only for itself.
    private async Task<IReadOnlyDictionary<string, IReadOnlyCollection<string>>> NamesAsync(
        ContentTransaction transaction, int domainId, Dictionary<long, string> inFiles, CancellationToken cancellationToken)
    {
        var maps = await RowsAsync(
            transaction.AsCustodyScope(),
            ContentQueries.ReadExportMaps,
            [new("items", AssignmentWriting.IdentifierArray, inFiles.Keys.ToArray())],
            row => (Item: row.GetInt64(0), Together: (row.GetBoolean(1), row.GetInt64(2)), Map: row.IsDBNull(3) ? (long?)null : row.GetInt64(3)),
            cancellationToken).ConfigureAwait(false);
        var opened = await OpenedAsync(transaction, domainId, [.. maps.Select(row => row.Map).OfType<long>()], cancellationToken).ConfigureAwait(false);
        var names = new Dictionary<string, IReadOnlyCollection<string>>(StringComparer.Ordinal);
        foreach (var together in maps.GroupBy(row => row.Together))
        {
            var found = together.Where(row => row.Map is not null).Select(row => opened[row.Map!.Value]).ToList();
            if (found.Contains(null))
            {
                continue;
            }

            var originals = found.SelectMany(entries => entries!).ToHashSet(StringComparer.Ordinal);
            foreach (var row in together.Where(row => inFiles.ContainsKey(row.Item)))
            {
                names.Add(inFiles[row.Item], originals);
            }
        }

        return names;
    }

    /// <summary>The originals of each map, none for one that does not open.</summary>
    private async Task<Dictionary<long, List<string>?>> OpenedAsync(ContentTransaction transaction, int domainId, IReadOnlyList<long> maps, CancellationToken cancellationToken)
    {
        var opened = new Dictionary<long, List<string>?>(maps.Count);
        foreach (var block in maps.Chunk(Block))
        {
            var read = await texts.ReadTogetherAsync(transaction, domainId, [.. block.Select(map => (map, ContentColumns.Entries))], Conflicts, cancellationToken).ConfigureAwait(false);
            if (read.Any(reading => reading.Outcome == ContentReadOutcome.NotRecorded))
            {
                throw new CustodyChainBrokenException("A leitura dos mapas não entrou na cadeia de custódia; nenhum foi aberto.");
            }

            foreach (var reading in read)
            {
                opened[reading.Item] = reading.TextOrNone() is { } entries ? [.. MapEntryJson.Read(entries).Select(entry => entry.Original)] : null;
            }
        }

        return opened;
    }

    // This refusal, by the state of the items, comes before any event. One in a later block, or a cancelling there, leaves the events of the blocks before it.
    private static ExportGathering? WithoutText(ExportFacts facts, ExportChoice choice) => facts.Items.IntersectBy(choice.Items, item => item.Code, StringComparer.Ordinal)
        .Select(item => new ExportGathering { Unread = item.Code, Reason = MissingOf(item) }).FirstOrDefault(stopped => stopped.Reason is not null);

    private static ContentReadOutcome? MissingOf(ExportedItem item) => item switch
    {
        { Standing.Emptied: true } => ContentReadOutcome.Emptied,
        { } when item.TextDigest == NoText => ContentReadOutcome.Empty,
        { Held: true } => ContentReadOutcome.Withheld,
        _ => null,
    };
}
