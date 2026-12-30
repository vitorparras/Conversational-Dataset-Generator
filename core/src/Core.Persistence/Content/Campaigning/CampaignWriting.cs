using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Domains;
using Npgsql;

namespace Core.Persistence.Content.Campaigning;

/// <summary>An act of the curation on a campaign, written with its event in one transaction and tried again when it met another writing.</summary>
internal sealed class CampaignWriting
{
    private readonly NpgsqlDataSource dataSource;
    private readonly RetryPlan plan;

    /// <summary>The writing over the source with the credential of the application.</summary>
    /// <param name="dataSource">The source of the connections.</param>
    /// <param name="time">The clock the pause before another attempt is measured by.</param>
    internal CampaignWriting(NpgsqlDataSource dataSource, TimeProvider time)
    {
        this.dataSource = dataSource;
        plan = RetryPlan.OfTheChain(time);
    }

    /// <summary>Runs the act in the name of the person, who must curate the domain; the write answers the event of the act or, having nothing to record, null, and then what the caller says of it.</summary>
    internal Task<CampaignResult> RunAsync(CampaignAct act, Func<CustodyScope, Task<CustodyEvent?>> write, Func<CampaignResult> unwritten, CancellationToken cancellationToken) =>
        ConflictRetry.RunAsync(() => OnceAsync(act, write, unwritten, cancellationToken), result => result.Refusal?.Outcome == CustodyOutcome.Conflict, plan, cancellationToken);

    private async Task<CampaignResult> OnceAsync(CampaignAct act, Func<CustodyScope, Task<CustodyEvent?>> write, Func<CampaignResult> unwritten, CancellationToken cancellationToken)
    {
        var curates = false;
        try
        {
            var recorded = await CustodyTransaction.AppendAfterAsync(
                dataSource,
                async scope =>
                {
                    await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Person(act.PersonId), act.DomainId, cancellationToken).ConfigureAwait(false);
                    curates = await DomainFunction.IsCurationAsync(scope, act.PersonId, act.DomainId, cancellationToken).ConfigureAwait(false);
                    return curates ? await write(scope).ConfigureAwait(false) : null;
                },
                cancellationToken).ConfigureAwait(false);
            return recorded switch
            {
                null => curates ? unwritten() : new CampaignResult(CampaignOutcome.NotCuration),
                { Outcome: CustodyOutcome.Appended } => new CampaignResult(CampaignOutcome.Done),
                _ => new CampaignResult(CampaignOutcome.NotRecorded) { Refusal = recorded },
            };
        }
        catch (PostgresException failed) when (failed.SqlState == CustodyStatements.ChainBrokenSqlState)
        {
            return new CampaignResult(CampaignOutcome.NotRecorded) { Refusal = CustodyRefusals.ChainBroken() };
        }
        catch (PostgresException failed) when (failed.ConstraintName == "campaign_open_once")
        {
            return new CampaignResult(CampaignOutcome.Defective) { Defects = [CampaignDefect.AnotherOpen] };
        }
        catch (PostgresException failed) when (failed.ConstraintName == "export_request_of_closed_campaign")
        {
            return new CampaignResult(CampaignOutcome.NotClosed);
        }
        catch (PostgresException failed) when (failed.ConstraintName == "export_decision_once")
        {
            return new CampaignResult(CampaignOutcome.AlreadyDecided);
        }
        catch (PostgresException failed) when (failed.ConstraintName == "export_finding_by_who_approved")
        {
            return new CampaignResult(CampaignOutcome.NotApprover);
        }
        catch (PostgresException failed) when (failed.ConstraintName == "export_delivery_by_who_asked")
        {
            return new CampaignResult(CampaignOutcome.NotRequester);
        }
        catch (PostgresException failed) when (failed.ConstraintName == "export_delivery_approved")
        {
            return new CampaignResult(CampaignOutcome.NotApproved);
        }
        catch (PostgresException failed) when (failed.ConstraintName == "export_delivery_as_produced")
        {
            return new CampaignResult(CampaignOutcome.Outdated);
        }
        catch (PostgresException failed) when (failed.ConstraintName == "export_delivery_once")
        {
            return new CampaignResult(CampaignOutcome.AlreadyDelivered);
        }
        catch (PostgresException failed) when (failed.ConstraintName == "export_delivery_mark_once")
        {
            return new CampaignResult(CampaignOutcome.MarkTaken);
        }
    }
}
