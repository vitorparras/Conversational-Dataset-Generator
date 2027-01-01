using System.Data.Common;
using System.Text;
using Core.Persistence.Content;

namespace Core.Persistence.ServerGuarantees;

/// <summary>The tables of the copy, in the fixed order of the load of the 005, and the writing of each as a file of rows, one on each line, from the snapshot one transaction holds.</summary>
internal static class CopyTables
{
    private const string DomainIds = "SELECT id FROM public.domain ORDER BY id";

    private static readonly IEnumerable<int> NoDomain = Enumerable.Repeat(0, 1);

    internal static Table[] All { get; } = TablesOf();

    internal static async Task<List<int>> DomainsAsync(ContentTransaction transaction, CancellationToken cancellationToken)
    {
        var command = transaction.CreateCommand(DomainIds);
        await using (command.ConfigureAwait(false))
        {
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                return await CollectDomainsAsync(reader, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Writes the file of the table in the folder, reading it through the transaction of the snapshot.</summary>
    internal static async Task WriteAsync(Table table, Snapshot snapshot, CancellationToken cancellationToken)
    {
        var writer = new StreamWriter(Path.Combine(snapshot.Folder, table.Name + ".jsonl"), append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { NewLine = "\n" };
        await using (writer.ConfigureAwait(false))
        {
            foreach (var domain in table.InDomain ? snapshot.Domains : NoDomain)
            {
                await DeclareDomainAsync(snapshot.Transaction, table, domain, cancellationToken).ConfigureAwait(false);
                await WriteLinesAsync(snapshot.Transaction, table.Statement, writer, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static Table[] TablesOf()
    {
        var tables = new[]
        {
            new Table("public.domain", "SELECT pg_catalog.to_jsonb(t)::text FROM public.domain t ORDER BY id", InDomain: false),
            new Table("public.derivation_label", "SELECT pg_catalog.to_jsonb(t)::text FROM public.derivation_label t ORDER BY label", InDomain: false),
            new Table("public.derivation_label_revocation", "SELECT pg_catalog.to_jsonb(t)::text FROM public.derivation_label_revocation t ORDER BY label", InDomain: false),
            new Table("public.person", "SELECT pg_catalog.to_jsonb(t)::text FROM public.person t ORDER BY id", InDomain: false),
            new Table("public.person_credential", "SELECT pg_catalog.to_jsonb(t)::text FROM public.person_credential t ORDER BY person_id", InDomain: false),
            new Table("public.person_change", "SELECT pg_catalog.to_jsonb(t)::text FROM public.person_change t ORDER BY id", InDomain: false),
            new Table("public.domain_grant", "SELECT pg_catalog.to_jsonb(t)::text FROM public.domain_grant t ORDER BY id", InDomain: false),
            new Table("public.custodian", "SELECT pg_catalog.to_jsonb(t)::text FROM public.custodian t ORDER BY id", InDomain: false),
            new Table("public.sign_in_attempt", "SELECT pg_catalog.to_jsonb(t)::text FROM public.sign_in_attempt t ORDER BY id", InDomain: false),
            new Table("public.configuration_change", "SELECT pg_catalog.to_jsonb(t)::text FROM public.configuration_change t ORDER BY id", InDomain: false),
            new Table("public.custody_event", "SELECT pg_catalog.to_jsonb(t)::text FROM public.custody_event t ORDER BY sequence", InDomain: false),
            new Table("content.ingestion_batch", ContentQueries.ReadCopyIngestionBatch, InDomain: true),
            new Table("content.batch_origin", ContentQueries.ReadCopyBatchOrigin, InDomain: true),
            new Table("content.sanitization_version", ContentQueries.ReadCopySanitizationVersion, InDomain: true),
            new Table("content.item_text", ContentQueries.ReadCopyItemText, InDomain: true),
            new Table("content.item_listing", ContentQueries.ReadCopyItemListing, InDomain: true),
            new Table("content.item_cleared", ContentQueries.ReadCopyItemCleared, InDomain: true),
            new Table("content.reversal_map", ContentQueries.ReadCopyReversalMap, InDomain: true),
            new Table("content.item_emptied", ContentQueries.ReadCopyItemEmptied, InDomain: true),
            new Table("content.replication_occurrence", ContentQueries.ReadCopyReplicationOccurrence, InDomain: true),
            new Table("content.replication_mark", ContentQueries.ReadCopyReplicationMark, InDomain: true),
            new Table("content.marker_in_use", ContentQueries.ReadCopyMarkerInUse, InDomain: true),
            new Table("content.item_marker", ContentQueries.ReadCopyItemMarker, InDomain: true),
            new Table("content.sanitization_rerun", ContentQueries.ReadCopySanitizationRerun, InDomain: true),
            new Table("content.sanitization_rerun_item", ContentQueries.ReadCopySanitizationRerunItem, InDomain: true),
            new Table("content.date_shift", ContentQueries.ReadCopyDateShift, InDomain: true),
            new Table("content.reversal_request", ContentQueries.ReadCopyReversalRequest, InDomain: true),
            new Table("content.reversal_authorization", ContentQueries.ReadCopyReversalAuthorization, InDomain: true),
            new Table("content.reversal_revelation", ContentQueries.ReadCopyReversalRevelation, InDomain: true),
            new Table("content.taxonomy_version", ContentQueries.ReadCopyTaxonomyVersion, InDomain: true),
            new Table("content.campaign", ContentQueries.ReadCopyCampaign, InDomain: true),
            new Table("content.campaign_person", ContentQueries.ReadCopyCampaignPerson, InDomain: true),
            new Table("content.campaign_item", ContentQueries.ReadCopyCampaignItem, InDomain: true),
            new Table("content.span_reading", ContentQueries.ReadCopySpanReading, InDomain: true),
            new Table("content.annotation", ContentQueries.ReadCopyAnnotation, InDomain: true),
            new Table("content.annotation_stale", ContentQueries.ReadCopyAnnotationStale, InDomain: true),
            new Table("content.measurement", ContentQueries.ReadCopyMeasurement, InDomain: true),
            new Table("content.published_count", ContentQueries.ReadCopyPublishedCount, InDomain: true),
            new Table("content.readiness_opinion", ContentQueries.ReadCopyOpinions, InDomain: true),
            new Table("content.annotation_support", ContentQueries.ReadCopyAnnotationSupport, InDomain: true),
            new Table("content.assignment", ContentQueries.ReadCopyAssignment, InDomain: true),
            new Table("content.criterion_decision", ContentQueries.ReadCopyCriterionDecision, InDomain: true),
            new Table("content.glossary_entry", ContentQueries.ReadCopyGlossaryEntry, InDomain: true),
            new Table("content.personal_data_report", ContentQueries.ReadCopyPersonalDataReport, InDomain: true),
            new Table("content.glossary_doubt", ContentQueries.ReadCopyGlossaryDoubt, InDomain: true),
            new Table("content.divergence", ContentQueries.ReadCopyDivergence, InDomain: true),
            new Table("content.resolution", ContentQueries.ReadCopyResolution, InDomain: true),
            new Table("content.example_withheld", ContentQueries.ReadCopyExampleWithheld, InDomain: true),
            new Table("content.export_request", ContentQueries.ReadCopyExportRequest, InDomain: true),
            new Table("content.export_decision", ContentQueries.ReadCopyExportDecision, InDomain: true),
            new Table("content.export_run", ContentQueries.ReadCopyExportRun, InDomain: true),
            new Table("content.export_finding", ContentQueries.ReadCopyExportFinding, InDomain: true),
            new Table("content.export_delivery", ContentQueries.ReadCopyExportDelivery, InDomain: true),
        };
        return tables;
    }

    private static Task DeclareDomainAsync(ContentTransaction transaction, Table table, int domain, CancellationToken cancellationToken) =>
        table.InDomain ? transaction.ChangeDomainAsync(domain, cancellationToken) : Task.CompletedTask;

    private static async Task WriteLinesAsync(ContentTransaction transaction, string statement, TextWriter writer, CancellationToken cancellationToken)
    {
        var command = transaction.CreateCommand(statement);
        await using (command.ConfigureAwait(false))
        {
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                await CopyLinesAsync(reader, writer, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static async Task CopyLinesAsync(DbDataReader reader, TextWriter writer, CancellationToken cancellationToken)
    {
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            await writer.WriteLineAsync(reader.GetString(0).AsMemory(), cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<List<int>> CollectDomainsAsync(DbDataReader reader, CancellationToken cancellationToken)
    {
        var domains = new List<int>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            domains.Add(reader.GetInt32(0));
        }

        return domains;
    }

    internal sealed record Table(string Name, string Statement, bool InDomain);

    internal sealed record Snapshot(string Folder, ContentTransaction Transaction, List<int> Domains);
}
