using System.Data;
using System.Security.Cryptography;
using Core.Persistence.Content.Reading;
using Core.Persistence.Custody;
using Npgsql;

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

    /// <summary>Gathers the campaign, in the name of the system. Who asks has to be judged before.</summary>
    /// <param name="domainId">The domain of the campaign.</param>
    /// <param name="campaign">The campaign.</param>
    /// <param name="choosing">Says what leaves, from what is recorded at the moment of the snapshot.</param>
    /// <param name="cancellationToken">Cancels the gathering.</param>
    public async Task<ExportGathering> GatherAsync(int domainId, long campaign, ExportChoosing choosing, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(choosing);
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Of(SystemWork.Assignment), domainId, IsolationLevel.RepeatableRead, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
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

            return new ExportGathering { Content = content with { Items = items } };
        }
    }

    // Only this refusal, by the state of the items, leaves the chain without events: one in a later block, or a cancelling there, leaves the events of the blocks before it.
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
