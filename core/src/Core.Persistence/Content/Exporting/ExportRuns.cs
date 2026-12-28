using Core.Persistence.Content.Campaigning;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Domains;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Exporting;

/// <summary>
/// The productions of the exports: who asked for an export sends it to be produced while its approval holds, and the system closes the production once, ready or stopped at a check,
/// with the event in the same transaction. While the chain is broken a production neither starts nor closes.
/// </summary>
public sealed class ExportRuns
{
    private readonly NpgsqlDataSource dataSource;
    private readonly CustodyVerifier verifier;
    private readonly RetryPlan plan;

    /// <summary>The productions over the database.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="verifier">What verifies the chain before a production.</param>
    /// <param name="time">The clock on which a write that conflicted pauses before it runs again.</param>
    public ExportRuns(NpgsqlDataSource dataSource, CustodyVerifier verifier, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(verifier);
        ArgumentNullException.ThrowIfNull(time);
        this.dataSource = dataSource;
        this.verifier = verifier;
        plan = RetryPlan.OfTheChain(time);
    }

    /// <summary>Sends the export to be produced, or answers the production of the same request that is still open, or says why not.</summary>
    /// <param name="act">Who sends it, and in which domain.</param>
    /// <param name="requestId">The request.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<ExportRunAsk> AskAsync(CampaignAct act, long requestId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        return AskingAsync(act, requestId, cancellationToken);
    }

    /// <summary>The oldest production of the domain still to be made; none when every one has ended.</summary>
    /// <param name="domainId">The domain.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<OpenExportRun?> NextAsync(int domainId, CancellationToken cancellationToken) =>
        (await ReadAsync(Conductor, domainId, ContentQueries.ReadExportRunToMake, [], row => new OpenExportRun(row.GetInt64(0), row.GetInt64(1)), cancellationToken).ConfigureAwait(false))
            .SingleOrDefault();

    /// <summary>The last production of the request; none when it was never sent to be produced or who reads does not curate the domain.</summary>
    /// <param name="act">Who reads, and in which domain.</param>
    /// <param name="requestId">The request.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<ExportRunStanding?> LastAsync(CampaignAct act, long requestId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        var found = await ReadAsync(
            ContentActor.Person(act.PersonId),
            act.DomainId,
            ContentQueries.ReadLastExportRun,
            [new("request", NpgsqlDbType.Bigint, requestId)],
            row => new ExportRunStanding(
                row.GetInt64(0),
                row.IsDBNull(1) ? null : row.GetFieldValue<DateTimeOffset>(1),
                row.IsDBNull(2) ? null : (ExportRunCheck)row.GetInt32(2),
                row.IsDBNull(3) ? null : row.GetString(3),
                row.IsDBNull(4) ? null : row.GetInt64(4)),
            cancellationToken).ConfigureAwait(false);
        return found.SingleOrDefault();
    }

    /// <summary>What keeps an open production from going on: the first of the checks of the chain, of the seal and of the request that stops it, or that it is not open; none when it may go on. Nothing closes here. The chain is verified again, and the verdict recorded.</summary>
    /// <param name="domainId">The domain.</param>
    /// <param name="run">The production.</param>
    /// <param name="selection">The digest of the set as it is now.</param>
    /// <param name="cancellationToken">Cancels the checks.</param>
    public async Task<ExportRunResult?> CheckAsync(int domainId, long run, string selection, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(selection);
        if (await verifier.VerifyAsync(cancellationToken).ConfigureAwait(false) is not { Passed: true, Blocked: false })
        {
            return StoppedBy(ExportRunCheck.Chain);
        }

        var transaction = await ContentTransaction.BeginAsync(dataSource, Conductor, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return await StopOfAsync(transaction.AsCustodyScope(), run, selection, cancellationToken).ConfigureAwait(false) switch
            {
                null => new ExportRunResult(ExportRunOutcome.NotOpen),
                0 => null,
                { } stop => StoppedBy((ExportRunCheck)stop)
            };
        }
    }

    /// <summary>Closes the production with its content ready, or stopped if the seal or the request no longer holds for the set as it closes.</summary>
    /// <param name="domainId">The domain.</param>
    /// <param name="run">The production.</param>
    /// <param name="digests">What was made.</param>
    /// <param name="versions">What made it.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<ExportRunResult> ProduceAsync(int domainId, long run, ExportRunDigests digests, ExportRunVersions versions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(digests);
        ArgumentNullException.ThrowIfNull(versions);
        return ClosingAsync(
            domainId,
            run,
            async scope => await StopOfAsync(scope, run, await SelectionAsync(scope, run, digests, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false) is not (null or 0) and var stop ? (ExportRunCheck)stop : null,
            digests.Content,
            versions,
            cancellationToken);
    }

    /// <summary>Closes the production at the check that stopped it; the one of the chain closes nothing.</summary>
    /// <param name="domainId">The domain.</param>
    /// <param name="run">The production.</param>
    /// <param name="stoppedAt">The check.</param>
    /// <param name="versions">What was making it.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<ExportRunResult> BlockAsync(int domainId, long run, ExportRunCheck stoppedAt, ExportRunVersions versions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(versions);
        if (stoppedAt <= ExportRunCheck.Chain)
        {
            throw new ArgumentOutOfRangeException(nameof(stoppedAt), stoppedAt, "The check is not one that closes a production.");
        }

        return ClosingAsync(domainId, run, _ => Task.FromResult<ExportRunCheck?>(stoppedAt), content: null, versions, cancellationToken);
    }

    /// <summary>Closes the production at the check of the residue, and keeps where it was found, to be released.</summary>
    /// <param name="domainId">The domain.</param>
    /// <param name="run">The production.</param>
    /// <param name="files">The digest of the files as they would leave.</param>
    /// <param name="found">What stops them.</param>
    /// <param name="versions">What was making it.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<ExportRunResult> BlockByResidueAsync(int domainId, long run, string files, IReadOnlyCollection<FoundStretch> found, ExportRunVersions versions, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(files);
        ArgumentNullException.ThrowIfNull(found);
        ArgumentNullException.ThrowIfNull(versions);
        const NpgsqlDbType Texts = (NpgsqlDbType)((int)NpgsqlDbType.Array + (int)NpgsqlDbType.Text), Numbers = (NpgsqlDbType)((int)NpgsqlDbType.Array + (int)NpgsqlDbType.Integer);
        Bound[] values =
        [
            new("domain", NpgsqlDbType.Integer, domainId), new("run", NpgsqlDbType.Bigint, run), new("digest", NpgsqlDbType.Text, files), new("files", Texts, found.Select(one => one.File).ToArray()),
            new("records", Numbers, found.Select(one => one.Record).ToArray()), new("parts", Numbers, found.Select(one => one.Part).ToArray()),
            new("starts", Numbers, found.Select(one => one.Start).ToArray()), new("ends", Numbers, found.Select(one => one.End).ToArray()),
            new("kinds", Texts, found.Select(one => ExportChecks.Of(one.Kind)).ToArray()), new("codes", Texts, found.Select(one => one.Code).ToArray())
        ];
        return ClosingAsync(domainId, run, KeepAsync, content: null, versions, cancellationToken);

        async Task<ExportRunCheck?> KeepAsync(CustodyScope scope)
        {
            _ = await ScalarAsync(scope, (ContentQueries.InsertExportFindings, values), cancellationToken).ConfigureAwait(false);
            return ExportRunCheck.Residue;
        }
    }

    /// <summary>What was released for the request in these very files.</summary>
    /// <param name="domainId">The domain.</param>
    /// <param name="requestId">The request.</param>
    /// <param name="files">The digest of the files as they would leave.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<IReadOnlyList<FoundStretch>> ReleasedAsync(int domainId, long requestId, string files, CancellationToken cancellationToken) => await ReadAsync(
        Conductor,
        domainId,
        ContentQueries.ReadReleasedExportFindings,
        [new("request", NpgsqlDbType.Bigint, requestId), new("digest", NpgsqlDbType.Text, files)],
        row => new FoundStretch(row.GetString(0), row.GetInt32(1), row.GetInt32(2), row.GetInt32(3), row.GetInt32(4), ExportChecks.KindOf(row.GetString(5))),
        cancellationToken).ConfigureAwait(false);

    private static ExportRunResult StoppedBy(ExportRunCheck check) => new(ExportRunOutcome.Blocked) { StoppedAt = check };

    private static ContentActor Conductor => ContentActor.Of(SystemWork.Assignment);

    private Task<List<T>> ReadAsync<T>(ContentActor actor, int domainId, string text, Bound[] values, Func<NpgsqlDataReader, T> row, CancellationToken cancellationToken) =>
        ExportListing.InDomainAsync(dataSource, actor, domainId, scope => RowsAsync(scope, text, values, row, cancellationToken), cancellationToken);

    private async Task<ExportRunAsk> AskingAsync(CampaignAct act, long requestId, CancellationToken cancellationToken)
    {
        Bound[] values = [new("domain", NpgsqlDbType.Integer, act.DomainId), new("request", NpgsqlDbType.Bigint, requestId), new("person", NpgsqlDbType.Bigint, act.PersonId)];
        try
        {
            var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(act.PersonId), act.DomainId, cancellationToken).ConfigureAwait(false);
            await using (transaction.ConfigureAwait(false))
            {
                var scope = transaction.AsCustodyScope();
                object? run;
                do
                {
                    // One that kept this from being sent may close before it is read: then it is sent again.
                    run = await ScalarAsync(scope, (ContentQueries.InsertExportRun, values), cancellationToken).ConfigureAwait(false)
                        ?? await ScalarAsync(scope, (ContentQueries.ReadOpenExportRun, values), cancellationToken).ConfigureAwait(false);
                }
                while (run is null);

                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                return new ExportRunAsk(ExportRunAskOutcome.Asked, (long)run);
            }
        }
        catch (PostgresException refused) when (refused.SqlState == CustodyStatements.ChainBrokenSqlState)
        {
            return new ExportRunAsk(ExportRunAskOutcome.ChainBroken);
        }
        catch (PostgresException refused) when (refused.ConstraintName == "export_run_by_who_asked")
        {
            return new ExportRunAsk(ExportRunAskOutcome.NotOfThisPerson);
        }
        catch (PostgresException refused) when (refused.ConstraintName == "export_run_approved")
        {
            return new ExportRunAsk(ExportRunAskOutcome.NotApproved);
        }
        catch (PostgresException refused) when (refused.SqlState == PostgresErrorCodes.InsufficientPrivilege)
        {
            // With no grant left the row policy refuses first, by the code a missing privilege also has: only the function, read again, tells them apart.
            if (await StillCuratesAsync(act, cancellationToken).ConfigureAwait(false))
            {
                throw;
            }

            return new ExportRunAsk(ExportRunAskOutcome.NotOfThisPerson);
        }
    }

    private async Task<bool> StillCuratesAsync(CampaignAct act, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(act.PersonId), act.DomainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return await DomainFunction.IsCurationAsync(transaction.AsCustodyScope(), act.PersonId, act.DomainId, cancellationToken).ConfigureAwait(false);
        }
    }

    private Task<ExportRunResult> ClosingAsync(
        int domainId, long run, Func<CustodyScope, Task<ExportRunCheck?>> stopOf, string? content, ExportRunVersions versions, CancellationToken cancellationToken) =>
        ConflictRetry.RunAsync(() => OnceAsync(domainId, run, stopOf, content, versions, cancellationToken), result => result.Refusal?.Outcome == CustodyOutcome.Conflict, plan, cancellationToken);

    private async Task<ExportRunResult> OnceAsync(
        int domainId, long run, Func<CustodyScope, Task<ExportRunCheck?>> stopOf, string? content, ExportRunVersions versions, CancellationToken cancellationToken)
    {
        ExportRunCheck? stopped = null;
        try
        {
            var recorded = await CustodyTransaction.AppendAfterAsync(
                dataSource,
                async scope =>
                {
                    await ContentTransaction.DeclareInScopeAsync(scope, Conductor, domainId, cancellationToken).ConfigureAwait(false);
                    stopped = await stopOf(scope).ConfigureAwait(false);
                    Bound[] values =
                    [
                        new("id", NpgsqlDbType.Bigint, run), new("stopped", NpgsqlDbType.Integer, (int?)stopped), new("content", NpgsqlDbType.Text, content),
                        new("core", NpgsqlDbType.Text, versions.Core), new("sanitization", NpgsqlDbType.Text, versions.Sanitization)
                    ];
                    var closed = await RowsAsync(
                        scope, ContentQueries.CloseExportRun, values, row => CustodyEvent.ExportRunEnded(row.GetInt64(0), stopped is null, row.GetString(1)), cancellationToken).ConfigureAwait(false);
                    return closed.SingleOrDefault();
                },
                cancellationToken).ConfigureAwait(false);
            return recorded switch
            {
                null => new ExportRunResult(ExportRunOutcome.NotOpen),
                { Outcome: CustodyOutcome.Appended } => new ExportRunResult(stopped is null ? ExportRunOutcome.Ready : ExportRunOutcome.Blocked) { StoppedAt = stopped },
                _ => new ExportRunResult(ExportRunOutcome.NotRecorded) { Refusal = recorded },
            };
        }
        catch (PostgresException refused) when (refused.SqlState == CustodyStatements.ChainBrokenSqlState)
        {
            return new ExportRunResult(ExportRunOutcome.NotRecorded) { Refusal = CustodyRefusals.ChainBroken() };
        }
        catch (PostgresException refused) when (refused.ConstraintName == "export_run_approved")
        {
            // The approval ran out between the check and the closing: run again, and the check stops it.
            return new ExportRunResult(ExportRunOutcome.NotRecorded) { Refusal = CustodyRefusals.Conflict() };
        }
    }

    // Read in the transaction that closes: an item emptied while it does meets it at the same link of the chain, and the set is read again.
    private static async Task<string> SelectionAsync(CustodyScope scope, long run, ExportRunDigests digests, CancellationToken cancellationToken) =>
        await ScalarAsync(scope, (ContentQueries.ReadExportRunCampaign, [new("id", NpgsqlDbType.Bigint, run)]), cancellationToken).ConfigureAwait(false) is long campaign
        && await ExportReading.InScopeAsync(scope, campaign, cancellationToken).ConfigureAwait(false) is { } facts
            ? digests.Selection(facts) ?? string.Empty
            : string.Empty;

    // None when the production is not open, and 0 when nothing stops it.
    private static async Task<int?> StopOfAsync(CustodyScope scope, long run, string selection, CancellationToken cancellationToken)
    {
        Bound[] values = [new("id", NpgsqlDbType.Bigint, run), new("selection", NpgsqlDbType.Text, selection)];
        return (int?)await ScalarAsync(scope, (ContentQueries.ReadExportRunStop, values), cancellationToken).ConfigureAwait(false);
    }
}
