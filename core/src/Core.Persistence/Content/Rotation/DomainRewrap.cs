using Core.Persistence.Content.Sealing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain.Append;
using Core.Persistence.Domains;
using Core.Platform.Keys;
using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.Content.Rotation;

/// <summary>The rewrap of a domain (issue 56): each key not emptied is wrapped again under the newest registered label not revoked, in batches that each commit with their event (0050).</summary>
public sealed class DomainRewrap
{
    private const string DomainExists = "SELECT EXISTS (SELECT 1 FROM public.domain WHERE id = @id)";
    private static readonly Table Items = new(ContentQueries.ReadItemKeysAfter, ContentQueries.RewrapItemKey);
    private static readonly Table Maps = new(ContentQueries.ReadMapKeysAfter, ContentQueries.RewrapMapKey);
    private static readonly Table Origins = new(ContentQueries.ReadOriginKeysAfter, ContentQueries.RewrapOriginKey);
    private static readonly Table Shifts = new(ContentQueries.ReadShiftKeysAfter, ContentQueries.RewrapShiftKey);
    private static readonly Table Requests = new(ContentQueries.ReadRequestKeysAfter, ContentQueries.RewrapRequestKey);
    private static readonly Table Criteria = new(ContentQueries.ReadCriterionKeysAfter, ContentQueries.RewrapCriterionKey);
    private static readonly Table Glossary = new(ContentQueries.ReadGlossaryKeysAfter, ContentQueries.RewrapGlossaryKey);
    private static readonly Table Doubts = new(ContentQueries.ReadDoubtKeysAfter, ContentQueries.RewrapDoubtKey);
    private static readonly Table Exports = new(ContentQueries.ReadExportRequestKeysAfter, ContentQueries.RewrapExportRequestKey);

    private readonly NpgsqlDataSource dataSource;
    private readonly int batch;

    /// <summary>The rewrap reads and writes through the data source of the owner credential, in batches of <paramref name="batch"/> rows (a test makes them small to stop a run between two).</summary>
    public DomainRewrap(NpgsqlDataSource dataSource, int batch)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batch);
        this.dataSource = dataSource;
        this.batch = batch;
    }

    /// <summary>Wraps again the keys of the domain that are behind, and says how many; a key that cannot be opened stops the run, and the batches already committed stay.</summary>
    public Task<int> RewrapAsync(int domainId, ItemKeys keys, DerivationLabels loaded, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domainId);
        ArgumentNullException.ThrowIfNull(loaded);
        return RewrapPlannedAsync(domainId, keys, loaded, cancellationToken);
    }

    /// <summary>How many keys of the rows not emptied are under the newest generation not revoked, and how many are behind; it only reads.</summary>
    public Task<RewrapStatus> StatusAsync(int domainId, DerivationLabels loaded, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domainId);
        ArgumentNullException.ThrowIfNull(loaded);
        return StatusPlannedAsync(domainId, loaded, cancellationToken);
    }

    private async Task<int> RewrapPlannedAsync(int domainId, ItemKeys keys, DerivationLabels loaded, CancellationToken cancellationToken)
    {
        var plan = await PlanAsync(domainId, loaded, cancellationToken).ConfigureAwait(false);
        var items = await RewrapTableAsync(plan, keys, Items, cancellationToken).ConfigureAwait(false);
        var maps = await RewrapTableAsync(plan, keys, Maps, cancellationToken).ConfigureAwait(false);
        var origins = await RewrapTableAsync(plan, keys, Origins, cancellationToken).ConfigureAwait(false);
        var shifts = await RewrapTableAsync(plan, keys, Shifts, cancellationToken).ConfigureAwait(false);
        var requests = await RewrapTableAsync(plan, keys, Requests, cancellationToken).ConfigureAwait(false);
        var criteria = await RewrapTableAsync(plan, keys, Criteria, cancellationToken).ConfigureAwait(false);
        var glossary = await RewrapTableAsync(plan, keys, Glossary, cancellationToken).ConfigureAwait(false);
        var doubts = await RewrapTableAsync(plan, keys, Doubts, cancellationToken).ConfigureAwait(false);
        return items + maps + origins + shifts + requests + criteria + glossary + doubts + await RewrapTableAsync(plan, keys, Exports, cancellationToken).ConfigureAwait(false);
    }

    private async Task<RewrapStatus> StatusPlannedAsync(int domainId, DerivationLabels loaded, CancellationToken cancellationToken)
    {
        var plan = await PlanAsync(domainId, loaded, cancellationToken).ConfigureAwait(false);
        var (itemsCurrent, itemsBehind) = await CountTableAsync(plan, Items, cancellationToken).ConfigureAwait(false);
        var (mapsCurrent, mapsBehind) = await CountTableAsync(plan, Maps, cancellationToken).ConfigureAwait(false);
        var (originsCurrent, originsBehind) = await CountTableAsync(plan, Origins, cancellationToken).ConfigureAwait(false);
        var (shiftsCurrent, shiftsBehind) = await CountTableAsync(plan, Shifts, cancellationToken).ConfigureAwait(false);
        var (requestsCurrent, requestsBehind) = await CountTableAsync(plan, Requests, cancellationToken).ConfigureAwait(false);
        var (criteriaCurrent, criteriaBehind) = await CountTableAsync(plan, Criteria, cancellationToken).ConfigureAwait(false);
        var (glossaryCurrent, glossaryBehind) = await CountTableAsync(plan, Glossary, cancellationToken).ConfigureAwait(false);
        var (doubtsCurrent, doubtsBehind) = await CountTableAsync(plan, Doubts, cancellationToken).ConfigureAwait(false);
        var (exportsCurrent, exportsBehind) = await CountTableAsync(plan, Exports, cancellationToken).ConfigureAwait(false);
        return new RewrapStatus(
            itemsCurrent + mapsCurrent + originsCurrent + shiftsCurrent + requestsCurrent + criteriaCurrent + glossaryCurrent + doubtsCurrent + exportsCurrent,
            itemsBehind + mapsBehind + originsBehind + shiftsBehind + requestsBehind + criteriaBehind + glossaryBehind + doubtsBehind + exportsBehind);
    }

    private async Task<Plan> PlanAsync(int domainId, DerivationLabels loaded, CancellationToken cancellationToken)
    {
        await EnsureDomainAsync(domainId, cancellationToken).ConfigureAwait(false);
        var registered = await RegisteredLabels.ReadAsync(dataSource, cancellationToken).ConfigureAwait(false);
        var revoked = await LabelRevocations.ReadAsync(dataSource, cancellationToken).ConfigureAwait(false);
        return new Plan(domainId, loaded, DerivationLabels.Of(registered), text => !revoked.Contains(text));
    }

    private async Task EnsureDomainAsync(int domainId, CancellationToken cancellationToken)
    {
        var command = dataSource.CreateCommand(DomainExists);
        await using (command.ConfigureAwait(false))
        {
            _ = command.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Integer) { Value = domainId });
            if (!(bool)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!)
            {
                throw new InvalidOperationException($"The domain {domainId} does not exist.");
            }
        }
    }

    private async Task<int> RewrapTableAsync(Plan plan, ItemKeys keys, Table table, CancellationToken cancellationToken)
    {
        var (rewrapped, after) = (0, 0L);
        while (true)
        {
            var (last, read, changed) = await RewrapBatchAsync(plan, keys, table, after, cancellationToken).ConfigureAwait(false);
            rewrapped += changed;
            if (read < batch)
            {
                return rewrapped;
            }

            after = last;
        }
    }

    private async Task<(long Last, int Read, int Changed)> RewrapBatchAsync(Plan plan, ItemKeys keys, Table table, long after, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginSystemAsync(dataSource, SystemWork.Rewrap, plan.DomainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var rows = await ReadAsync(transaction, (table, after), cancellationToken).ConfigureAwait(false);
            var changed = await ChangeAsync(transaction, plan, keys, table, rows, cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return (rows.Count == 0 ? after : rows[^1].Id, rows.Count, changed);
        }
    }

    private static async Task<int> ChangeAsync(
        ContentTransaction transaction, Plan plan, ItemKeys keys, Table table, List<(long Id, int Epoch, byte[] Wrapped)> rows, CancellationToken cancellationToken)
    {
        var behind = rows.Where(row => plan.IsBehind(row.Wrapped)).ToList();
        if (behind.Count == 0)
        {
            return 0;
        }

        var result = await CustodyAppend.AppendAsync(transaction.AsCustodyScope(), CustodyEvent.DomainRewrapped(plan.DomainId), cancellationToken).ConfigureAwait(false);
        _ = result.Outcome == CustodyOutcome.Appended ? 0 : throw new InvalidOperationException($"The custody chain did not take the event of the rewrap: {result.Outcome}.");
        var changed = 0;
        foreach (var (id, epoch, wrapped) in behind)
        {
            var again = keys.Rewrap(epoch, wrapped, epoch, plan.Target(wrapped));
            changed += await ReplaceAsync(transaction, table, id, epoch, again, cancellationToken).ConfigureAwait(false);
        }

        return changed;
    }

    private async Task<(int Current, int Behind)> CountTableAsync(Plan plan, Table table, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginSystemAsync(dataSource, SystemWork.Rewrap, plan.DomainId, cancellationToken).ConfigureAwait(false);
        await using var scope = transaction.ConfigureAwait(false);
        var (current, behind, after) = (0, 0, 0L);
        while (true)
        {
            var rows = await ReadAsync(transaction, (table, after), cancellationToken).ConfigureAwait(false);
            var late = rows.Count(row => plan.IsBehind(row.Wrapped));
            (current, behind) = (current + rows.Count - late, behind + late);
            if (rows.Count < batch)
            {
                return (current, behind);
            }

            after = rows[^1].Id;
        }
    }

    private async Task<List<(long Id, int Epoch, byte[] Wrapped)>> ReadAsync(ContentTransaction transaction, (Table Table, long After) page, CancellationToken cancellationToken)
    {
        var command = transaction.CreateCommand(page.Table.Read);
        await using (command.ConfigureAwait(false))
        {
            _ = command.Parameters.Add(new NpgsqlParameter("after", NpgsqlDbType.Bigint) { Value = page.After });
            _ = command.Parameters.Add(new NpgsqlParameter("batch", NpgsqlDbType.Integer) { Value = batch });
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                return await EpochRotation.CollectOlderAsync(reader, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static async Task<int> ReplaceAsync(ContentTransaction transaction, Table table, long id, int epoch, byte[] wrapped, CancellationToken cancellationToken)
    {
        var command = transaction.CreateCommand(table.Replace);
        await using (command.ConfigureAwait(false))
        {
            _ = command.Parameters.Add(new NpgsqlParameter("epoch", NpgsqlDbType.Integer) { Value = epoch });
            _ = command.Parameters.Add(new NpgsqlParameter("wrapped", NpgsqlDbType.Bytea) { Value = wrapped });
            _ = command.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Bigint) { Value = id });
            return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed record Table(string Read, string Replace);

    private sealed record Plan(int DomainId, DerivationLabels Loaded, DerivationLabels Wanted, Func<string, bool> Usable)
    {
        internal bool IsBehind(byte[] wrapped) => EnvelopeCipher.LabelOf(wrapped) != Target(wrapped);

        internal string Target(byte[] wrapped)
        {
            var carried = DerivationLabel.TryParse(EnvelopeCipher.LabelOf(wrapped), out var label) && label.DomainId == DomainId
                ? label
                : throw new EnvelopeRefusedException("The label in the header of a key is not a derivation label of the domain.");
            var wanted = ProtectedContent.NewestOf(Wanted, Usable, carried.Purpose, DomainId).Text;
            return Loaded.Holds(wanted) ? wanted : throw new EnvelopeRefusedException($"The label {wanted} is the newest registered and not revoked, and the file of labels does not hold it.");
        }
    }
}
