using System.Globalization;
using System.Runtime.CompilerServices;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Verification;
using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.ServerGuarantees.Restore;

/// <summary>Puts a copy back in a new database with the application's credential, by the functions of the 0027 only (#64, CA-5), confers the chain and the guarantees, records it.</summary>
public sealed class RestoreLoader
{
    private const string Chain = "public.custody_event";
    private const string Tip = "SELECT sequence || ':' || pg_catalog.encode(digest, 'hex') FROM public.custody_event ORDER BY sequence DESC LIMIT 1";
    private const string Version = "SELECT coalesce(pg_catalog.max(version), 0) FROM public.schema_version";

    /// <summary>
    /// The tables in the order they come back: the keys and their revocations, the people, their grants and the custodians, sign-in attempts and changes of configuration, the chain, then the content
    /// (the batches first, the versions of the sanitization before the texts, the list, clearances and maps after texts, emptied after both), the markers (each held before the items that hold it), the rerun
    /// (each request before its items), the shift of the dates, the reversal (each request before its authorizations, each authorization before its revelation), the versions of the taxonomy, the readings by spans, and the annotations
    /// after the versions and the readings they name (each correction after what it corrects, by the order of the identifiers), then the marks of the stale ones, the spans of their support,
    /// the decisions of criterion and the entries of the glossary (each after the one it replaces, by the order of the identifiers), the reports of personal data,
    /// the doubts after the entries that answered them, and the divergences after the annotations they are between, each before its resolution, and the requests to export before the decisions on them, the productions of them and the deliveries of those.
    /// </summary>
    private static readonly IEnumerable<string> Tables = Enumerable.Repeat("public.domain", 1).Append("public.derivation_label").Append("public.derivation_label_revocation")
        .Append("public.person").Append("public.person_credential").Append("public.person_change").Append("public.domain_grant").Append("public.custodian")
        .Append("public.sign_in_attempt").Append("public.configuration_change").Append(Chain)
        .Append("content.ingestion_batch").Append("content.batch_origin").Append("content.sanitization_version").Append("content.item_text")
        .Append("content.item_listing").Append("content.item_cleared").Append("content.reversal_map").Append("content.item_emptied")
        .Append("content.replication_occurrence").Append("content.replication_mark")
        .Append("content.marker_in_use").Append("content.item_marker").Append("content.sanitization_rerun").Append("content.sanitization_rerun_item")
        .Append("content.date_shift").Append("content.reversal_request").Append("content.reversal_authorization").Append("content.reversal_revelation")
        .Append("content.taxonomy_version").Append("content.campaign").Append("content.campaign_person").Append("content.campaign_item")
        .Append("content.span_reading").Append("content.annotation").Append("content.annotation_stale").Append("content.measurement").Append("content.published_count").Append("content.readiness_opinion").Append("content.annotation_support").Append("content.assignment")
        .Append("content.criterion_decision").Append("content.glossary_entry").Append("content.personal_data_report")
        .Append("content.glossary_doubt").Append("content.divergence").Append("content.resolution").Append("content.example_withheld").Append("content.export_request").Append("content.export_decision").Append("content.export_run").Append("content.export_finding").Append("content.export_delivery");

    private readonly NpgsqlDataSource dataSource;
    private readonly GuaranteeVerifier guarantees;
    private readonly TimeProvider time;

    /// <summary>The load runs through the data source built with the application's credential and confers the guarantees with the verifier it is given.</summary>
    public RestoreLoader(NpgsqlDataSource dataSource, GuaranteeVerifier guarantees, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(guarantees);
        ArgumentNullException.ThrowIfNull(time);
        this.dataSource = dataSource;
        this.guarantees = guarantees;
        this.time = time;
    }

    /// <summary>Loads the copy and concludes; it never repairs anything.</summary>
    public Task<RestoreResult> LoadAsync(RestoreCopy copy, RestoreTip tip, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(copy);
        ArgumentNullException.ThrowIfNull(tip);
        return LoadingAsync(copy, tip, cancellationToken);
    }

    private async Task<RestoreResult> LoadingAsync(RestoreCopy copy, RestoreTip tip, CancellationToken cancellationToken)
    {
        var version = Convert.ToInt32(await ScalarAsync(Version, cancellationToken).ConfigureAwait(false), CultureInfo.InvariantCulture);
        if (copy.SchemaVersion != version || !Tables.All(copy.Has))
        {
            return new RestoreResult(RestoreOutcome.CopyRefused, $"a cópia: versão {copy.SchemaVersion}, {Tables.Count(copy.Has)} das {Tables.Count()} tabelas; o banco: versão {version}");
        }

        if (await RefusalOfOpeningAsync(cancellationToken).ConfigureAwait(false) is { } refusal)
        {
            return new RestoreResult(RestoreOutcome.NotEmpty, refusal);
        }

        var (rows, refused) = await PutBackAsync(copy, cancellationToken).ConfigureAwait(false);
        if (refused is not null)
        {
            return refused;
        }

        var last = await LastEventAsync(cancellationToken).ConfigureAwait(false);
        var matches = tip.Matches(last);
        var unconferred = matches ? await UnconferredAsync(cancellationToken).ConfigureAwait(false) : null;
        _ = await CloseAsync(matches && unconferred is null, cancellationToken).ConfigureAwait(false);
        if (unconferred is not null)
        {
            return unconferred;
        }

        return matches
            ? await ConferAsync(copy, tip, rows, cancellationToken).ConfigureAwait(false)
            : new RestoreResult(RestoreOutcome.TipDiffers, $"o último evento da cópia é o {last?.Sequence ?? 0}:{last?.Digest} e o topo anotado fora é o {tip.Sequence}:{tip.Digest}");
    }

    private async Task<RestoreResult?> UnconferredAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await ScalarAsync("SELECT coalesce(public.restore_export_unconferred(), public.restore_rows_unconferred())", cancellationToken).ConfigureAwait(false) is string table
                ? new RestoreResult(RestoreOutcome.RowsRefused, $"a tabela {table} não confere com os eventos da cadeia")
                : null;
        }
        catch (NpgsqlException failure)
        {
            return new RestoreResult(RestoreOutcome.CopyRefused, $"as linhas não puderam ser conferidas com os eventos da cadeia ({failure.GetType().Name})");
        }
    }

    private async Task<(long Rows, RestoreResult? Refused)> PutBackAsync(RestoreCopy copy, CancellationToken cancellationToken)
    {
        var current = new StrongBox<string>(string.Empty);
        try
        {
            return await LoadTablesAsync(copy, current, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception unreadable) when (unreadable is IOException or UnauthorizedAccessException or NpgsqlException)
        {
            _ = await CloseAsync(approved: false, cancellationToken).ConfigureAwait(false);
            return (0, new RestoreResult(RestoreOutcome.CopyRefused, $"a tabela {current.Value} não pôde ser carregada ({unreadable.GetType().Name})"));
        }
    }

    private async Task<(long Rows, RestoreResult? Refused)> LoadTablesAsync(RestoreCopy copy, StrongBox<string> current, CancellationToken cancellationToken)
    {
        long rows = 0;
        var batches = Tables.SelectMany(table =>
        {
            current.Value = table;
            return copy.BatchesOf(table).Select(batch => (Table: table, Batch: batch));
        });
        foreach (var (table, batch) in batches)
        {
            var answer = await LoadBatchAsync(table, batch, cancellationToken).ConfigureAwait(false);
            if (answer < 0)
            {
                return (rows, new RestoreResult(RestoreOutcome.RowsRefused, table == Chain ? $"o evento {-answer} não voltou como a cópia o tem" : $"o banco recusou a tabela {table}"));
            }
            rows += answer;
        }
        return (rows, null);
    }

    private async Task<RestoreResult> ConferAsync(RestoreCopy copy, RestoreTip tip, long rows, CancellationToken cancellationToken)
    {
        var verified = await new CustodyVerifier(dataSource, time).VerifyAsync(cancellationToken).ConfigureAwait(false);
        if (verified.FirstInconsistent is { } broken)
        {
            return new RestoreResult(RestoreOutcome.ChainBroken, $"o evento {broken.Sequence} da cadeia restaurada não confere ({broken.Kind})");
        }

        var conferred = await guarantees.VerifyAsync(cancellationToken).ConfigureAwait(false);
        var after = (await LastEventAsync(cancellationToken).ConfigureAwait(false))?.Sequence ?? 0;
        var held = conferred.Missing == GuaranteeKinds.None;
        var recorded = await new CustodyChain(dataSource)
            .AppendAsync(CustodyEvent.Restored(rows, held, $"copy={copy.Name};before={tip.Sequence};after={after}"), cancellationToken).ConfigureAwait(false);
        if (!held)
        {
            return new RestoreResult(RestoreOutcome.GuaranteesMissing, $"faltam as garantias {conferred.Missing}");
        }
        return recorded.Outcome == CustodyOutcome.Appended
            ? new RestoreResult(RestoreOutcome.Restored, string.Empty)
            : new RestoreResult(RestoreOutcome.ChainBroken, "a cadeia não aceitou o evento da restauração");
    }

    private async Task<long> LoadBatchAsync(string table, string rows, CancellationToken cancellationToken)
    {
        var rowsParameter = new NpgsqlParameter("rows", NpgsqlDbType.Jsonb) { Value = rows };
        var answer = table == Chain
            ? await ScalarAsync("SELECT public.restore_events(@rows)", cancellationToken, rowsParameter).ConfigureAwait(false)
            : await ScalarAsync("SELECT public.restore_load(@table, @rows)", cancellationToken, new NpgsqlParameter("table", table), rowsParameter).ConfigureAwait(false);
        return Convert.ToInt64(answer, CultureInfo.InvariantCulture);
    }

    private async Task<string?> RefusalOfOpeningAsync(CancellationToken cancellationToken)
    {
        try
        {
            _ = await ScalarAsync("SELECT public.restore_open()", cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (PostgresException refused) when (refused.SqlState == "CE005")
        {
            return refused.MessageText;
        }
    }

    private Task<object?> CloseAsync(bool approved, CancellationToken cancellationToken) =>
        ScalarAsync("SELECT public.restore_close(@approved)", cancellationToken, new NpgsqlParameter("approved", approved));

    private async Task<RestoreTip?> LastEventAsync(CancellationToken cancellationToken)
    {
        var tip = (string?)await ScalarAsync(Tip, cancellationToken).ConfigureAwait(false);
        return tip?.Split(':') is [var sequence, var digest] ? new RestoreTip(long.Parse(sequence, CultureInfo.InvariantCulture), digest) : null;
    }

    private async Task<object?> ScalarAsync(string statement, CancellationToken cancellationToken, params NpgsqlParameter[] parameters)
    {
        var command = dataSource.CreateCommand(statement);
        await using (command.ConfigureAwait(false))
        {
            command.Parameters.AddRange(parameters);
            var result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return result is DBNull ? null : result;
        }
    }
}
