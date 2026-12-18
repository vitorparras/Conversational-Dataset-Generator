using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Npgsql;

namespace Core.Persistence.Content;

/// <summary>
/// Writes the versions of the taxonomy the start loaded, every domain in one transaction, all or none: a version already written with the same digest is left as it is,
/// so the same file loaded at every start keeps one row; the same version with another digest is refused, since a changed file must declare a new version.
/// A version recorded before the digests of the categories takes them from its own file, and the changes a new one declares go to the chain in the same transaction.
/// A version other than the one the campaign open in the domain froze is refused, since what is annotated in it is measured against that one.
/// </summary>
public sealed class TaxonomyVersions
{
    private readonly NpgsqlDataSource dataSource;

    /// <summary>The versions over the source with the credential of the application.</summary>
    /// <param name="dataSource">The source of the connection.</param>
    public TaxonomyVersions(NpgsqlDataSource dataSource)
    {
        this.dataSource = dataSource;
    }

    /// <summary>Writes the versions not yet written; says why it refused, and writes none, or null when every version is written.</summary>
    /// <param name="rows">The versions, one per domain.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public async Task<string?> RecordAsync(IReadOnlyList<TaxonomyVersionRow> rows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0)
        {
            return null;
        }

        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Of(SystemWork.Taxonomy), rows[0].DomainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            try
            {
                foreach (var row in rows)
                {
                    if (await WriteAsync(transaction, row, cancellationToken).ConfigureAwait(false) is { } refused)
                    {
                        return refused;
                    }
                }
            }
            catch (PostgresException broken) when (broken.SqlState == CustodyStatements.ChainBrokenSqlState)
            {
                return "a cadeia de custódia está quebrada, e nenhuma versão nova da taxonomia é gravada até que seja verificada";
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }
    }

    /// <summary>When the start first wrote the version of the domain, which is since when it is in force; null when it never wrote it, or the actor does not see the domain.</summary>
    /// <param name="actor">Who reads; a person sees the domain only while holding a grant in force in it.</param>
    /// <param name="domainId">The identifier of the domain.</param>
    /// <param name="version">The version the file declares.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<DateTimeOffset?> LoadedAtAsync(ContentActor actor, int domainId, string version, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(version);
        var transaction = await ContentTransaction.BeginAsync(dataSource, actor, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var read = transaction.CreateCommand(ContentQueries.ReadTaxonomyVersionLoadedAt);
            await using (read.ConfigureAwait(false))
            {
                _ = read.Parameters.AddWithValue("domain", domainId);
                _ = read.Parameters.AddWithValue("version", version);
                return await read.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is DateTime loaded ? new DateTimeOffset(loaded) : null;
            }
        }
    }

    /// <summary>The last version recorded in the domain, which the one given is compared with; null when there is none, or when the one given is recorded already.</summary>
    /// <param name="domainId">The identifier of the domain.</param>
    /// <param name="version">The version the file declares.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<PreviousTaxonomyVersion?> PreviousAsync(int domainId, string version, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(version);
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Of(SystemWork.Taxonomy), domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var read = transaction.CreateCommand(ContentQueries.ReadTaxonomyVersionBefore);
            await using (read.ConfigureAwait(false))
            {
                _ = read.Parameters.AddWithValue("domain", domainId);
                _ = read.Parameters.AddWithValue("version", version);
                var reader = await read.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                await using (reader.ConfigureAwait(false))
                {
                    if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        return null;
                    }

                    var digests = reader.IsDBNull(1) ? null : reader.GetString(1);
                    return new PreviousTaxonomyVersion(reader.GetString(0), digests, reader.GetBoolean(2));
                }
            }
        }
    }

    private static async Task<string?> WriteAsync(ContentTransaction transaction, TaxonomyVersionRow row, CancellationToken cancellationToken)
    {
        await transaction.ChangeDomainAsync(row.DomainId, cancellationToken).ConfigureAwait(false);
        if (await OfCampaignAsync(transaction, row, cancellationToken).ConfigureAwait(false) is { } frozen && frozen != row.Version)
        {
            return $"domínio '{row.DomainName}': há campanha aberta na versão '{frozen}' da taxonomia, e a versão '{row.Version}' só entra depois que ela for encerrada; volte o arquivo anterior";
        }

        if (await WrittenAsync(transaction, row, cancellationToken).ConfigureAwait(false) is { } written)
        {
            // Only when they are missing: a writing, even of no row, is refused while the chain is broken, and the same file must still start.
            if (written.Digest == row.Digest && !written.HasCategoryDigests && row.CategoryDigests is not null)
            {
                await CompleteAsync(transaction, row, cancellationToken).ConfigureAwait(false);
            }

            return RefusalOf(row, written.Digest);
        }

        if (await InsertAsync(transaction, row, cancellationToken).ConfigureAwait(false))
        {
            foreach (var change in row.DeclaredChanges?.Split('\n') ?? [])
            {
                _ = await CustodyAppend.AppendOrRefuseAsync(
                    transaction.AsCustodyScope(), CustodyEvent.TaxonomyChangeDeclared(row.DomainId, change), cancellationToken).ConfigureAwait(false);
            }

            return null;
        }

        // Another start wrote the version since it was read, and the insert wrote nothing: what is kept is read again.
        return RefusalOf(row, (await WrittenAsync(transaction, row, cancellationToken).ConfigureAwait(false))?.Digest);
    }

    /// <summary>Writes the row, and says whether it did: another start may have written the version since it was read.</summary>
    private static async Task<bool> InsertAsync(ContentTransaction transaction, TaxonomyVersionRow row, CancellationToken cancellationToken)
    {
        var insert = transaction.CreateCommand(ContentQueries.InsertTaxonomyVersion);
        await using (insert.ConfigureAwait(false))
        {
            _ = insert.Parameters.AddWithValue("domain", row.DomainId);
            _ = insert.Parameters.AddWithValue("version", row.Version);
            _ = insert.Parameters.AddWithValue("digest", row.Digest);
            _ = insert.Parameters.AddWithValue("categories", row.Categories);
            _ = insert.Parameters.AddWithValue("axis_values", (object?)row.AxisValues ?? DBNull.Value);
            _ = insert.Parameters.AddWithValue("undecided_reasons", row.UndecidedReasons);
            _ = insert.Parameters.AddWithValue("category_digests", (object?)row.CategoryDigests ?? DBNull.Value);
            _ = insert.Parameters.AddWithValue("declared_changes", (object?)row.DeclaredChanges ?? DBNull.Value);
            return await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1;
        }
    }

    private static async Task CompleteAsync(ContentTransaction transaction, TaxonomyVersionRow row, CancellationToken cancellationToken)
    {
        var complete = transaction.CreateCommand(ContentQueries.CloseTaxonomyVersionDigests);
        await using (complete.ConfigureAwait(false))
        {
            _ = complete.Parameters.AddWithValue("domain", row.DomainId);
            _ = complete.Parameters.AddWithValue("version", row.Version);
            _ = complete.Parameters.AddWithValue("digest", row.Digest);
            _ = complete.Parameters.AddWithValue("category_digests", row.CategoryDigests!);
            _ = await complete.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static string? RefusalOf(TaxonomyVersionRow row, string? written) => written == row.Digest
        ? null
        : $"domínio '{row.DomainName}': a versão '{row.Version}' já foi carregada com outro conteúdo (sha256 {written}); um arquivo mudado declara versão nova";

    private static async Task<string?> OfCampaignAsync(ContentTransaction transaction, TaxonomyVersionRow row, CancellationToken cancellationToken)
    {
        var read = transaction.CreateCommand(ContentQueries.ReadCampaignVersion);
        await using (read.ConfigureAwait(false))
        {
            _ = read.Parameters.AddWithValue("domain", row.DomainId);
            return (string?)await read.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<(string Digest, bool HasCategoryDigests)?> WrittenAsync(ContentTransaction transaction, TaxonomyVersionRow row, CancellationToken cancellationToken)
    {
        var read = transaction.CreateCommand(ContentQueries.ReadTaxonomyVersionDigest);
        await using (read.ConfigureAwait(false))
        {
            _ = read.Parameters.AddWithValue("domain", row.DomainId);
            _ = read.Parameters.AddWithValue("version", row.Version);
            var reader = await read.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? (reader.GetString(0), reader.GetBoolean(1)) : null;
            }
        }
    }
}
