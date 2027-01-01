using Core.Persistence.Content.Sealing;
using Core.Platform.Keys;

namespace Core.Persistence.Content;

/// <summary>
/// Every column of the content schema, in the list of those stored in clear and the list of those stored sealed. A column in neither list is a
/// defect, and the check of the schema at startup refuses it; a column enters the second list the moment it holds text that is not pseudonymized.
/// </summary>
public static class ContentColumns
{
    private const string IdColumn = "id";
    private const string DomainColumn = "domain_id";
    private const string BatchColumn = "batch_id";
    private const string WrittenInColumn = "written_in";
    private const string ItemColumn = "item_id";
    private const string EpochColumn = "dek_epoch";
    private const string RerunTable = "sanitization_rerun";
    private const string RerunItemTable = "sanitization_rerun_item";
    private const string AuthorizationTable = "reversal_authorization";
    private const string RevelationTable = "reversal_revelation";
    private const string PositionColumn = "position";
    private const string RepliesToColumn = "replies_to";
    private const string SaidAtColumn = "said_at";
    private const string AuthorMarkerColumn = "author_marker";

    /// <summary>The table of the texts of an item.</summary>
    public static string ItemText => "item_text";

    /// <summary>The table of the maps that reverse a pseudonym.</summary>
    public static string ReversalMap => "reversal_map";

    /// <summary>The table of the batches of ingestion, the unit in which content comes in; the content of a batch is visible only once the batch is accepted.</summary>
    public static string IngestionBatch => "ingestion_batch";

    /// <summary>The table of the origins sealed, one for each batch whose submission declared where the material came from.</summary>
    public static string BatchOrigin => "batch_origin";

    /// <summary>The table that holds the id of each item emptied, so that the refusals of the database do not read the texts.</summary>
    public static string ItemEmptied => "item_emptied";

    /// <summary>The table of what the list of the stock shows of each item (its batch, entrance and form), so that the list does not read the texts.</summary>
    public static string ItemListing => "item_listing";

    /// <summary>The table of the clearances: an item is read only when cleared for the version of the sanitizer it was written with.</summary>
    public static string ItemCleared => "item_cleared";

    /// <summary>The table of the digests of every message, by item and position: what the replicated content is compared by, never the text or the sender.</summary>
    public static string ReplicationOccurrence => "replication_occurrence";

    /// <summary>The table of the marks of the messages whose content is replicated, each pointing to the first occurrence.</summary>
    public static string ReplicationMark => "replication_mark";

    /// <summary>The table of the versions of the list of sanitization steps, written once per domain: names of steps and numbers, never material.</summary>
    public static string SanitizationVersion => "sanitization_version";

    /// <summary>The table of the versions of the taxonomy of each domain, written once per version: identifiers and digests, with the file each version came from.</summary>
    public static string TaxonomyVersion => "taxonomy_version";

    /// <summary>The table of the annotations, written once each: identifiers of the taxonomy and of the target, never a word of the material.</summary>
    public static string Annotation => "annotation";

    /// <summary>The table of the marks of the annotations of a span whose text changed, written by the database: identifiers and a moment, never a word of the material.</summary>
    public static string AnnotationStale => "annotation_stale";

    /// <summary>The table of the spans that supported an annotation: identifiers and limits, never a word of the material.</summary>
    public static string AnnotationSupport => "annotation_support";

    /// <summary>The table of the readings of an item by its spans, written once each: who read which item and when, never a word of the material.</summary>
    public static string SpanReading => "span_reading";

    /// <summary>The table of the assignments, which says who annotates which item: identifiers and moments, never a state nor a word of the material.</summary>
    public static string Assignment => "assignment";

    /// <summary>The table of the drafts, what a person marked and has not recorded: identifiers of the taxonomy and of the target, never a word of the material.</summary>
    public static string AnnotationDraft => "annotation_draft";

    /// <summary>The table of the campaigns, what each declared and when it opened and closed: numbers and words of closed lists, never a word of the material.</summary>
    public static string Campaign => "campaign";

    /// <summary>The table of who annotates in each campaign.</summary>
    public static string CampaignPerson => "campaign_person";

    /// <summary>The table of the items of each campaign.</summary>
    public static string CampaignItem => "campaign_item";

    /// <summary>The table of the divergences: the two readings of an item that do not agree and the codes of what they differ in, never a word of the material.</summary>
    public static string Divergence => "divergence";

    /// <summary>The table of the resolutions of the divergences: the reading chosen and the one refused, or none, and a motive of a closed list.</summary>
    public static string Resolution => "resolution";

    /// <summary>The table of the measurements of the campaigns: numbers, codes and the digest of the readings, never a word of the material.</summary>
    public static string Measurement => "measurement";

    /// <summary>The table of the counts the progress published, of each batch and of each campaign: whole numbers and the moment, never a word of the material.</summary>
    public static string PublishedCount => "published_count";

    /// <summary>The table of the examples found in material that came in: the entry or the category each is of, never the example nor the item.</summary>
    public static string ExampleWithheld => "example_withheld";

    /// <summary>The table of the opinions on the set of a campaign: codes, numbers and the digest of the set, never a word of the material.</summary>
    public static string ReadinessOpinion => "readiness_opinion";

    /// <summary>The table of the reports of personal data: identifiers, limits, a motive of a closed list and the decision, never a word of the material.</summary>
    public static string PersonalDataReport => "personal_data_report";

    /// <summary>The text as it arrived.</summary>
    public static ProtectedColumn RawText => new(ItemText, "raw_text", LabelPurpose.RawText);

    /// <summary>The text after sanitization, which has the key and the authorization of the raw text.</summary>
    public static ProtectedColumn SanitizedText => new(ItemText, "sanitized_text", LabelPurpose.RawText);

    /// <summary>The occurrences found in the raw text and the destination of each; with the offsets they rebuild what was found, so they are sealed like the raw text.</summary>
    public static ProtectedColumn Occurrences => new(ItemText, "occurrences", LabelPurpose.RawText);

    /// <summary>The trail of the sanitization of an item: with the raw text its positions rebuild what was removed, so it is sealed like the raw text.</summary>
    public static ProtectedColumn SanitizationTrail => new(ItemText, "sanitization_trail", LabelPurpose.RawText);

    /// <summary>What each pseudonym replaced.</summary>
    public static ProtectedColumn Entries => new(ReversalMap, "entries", LabelPurpose.ReversalMap);

    /// <summary>The key of an item, random and wrapped under the key of the domain and the epoch; it seals the raw and the sanitized text, and is destroyed with them.</summary>
    public static ProtectedColumn ItemKey => new(ItemText, "dek_wrapped", LabelPurpose.RawText);

    /// <summary>The key of a map, as the key of an item is, for the entries.</summary>
    public static ProtectedColumn MapKey => new(ReversalMap, "dek_wrapped", LabelPurpose.ReversalMap);

    /// <summary>Where the material of a batch came from, as its submission declared it, sealed as the raw text is (decision 0025).</summary>
    public static ProtectedColumn Origin => new(BatchOrigin, "origin", LabelPurpose.RawText);

    /// <summary>The key of an origin, as the key of an item is, for the origin.</summary>
    public static ProtectedColumn OriginKey => new(BatchOrigin, "dek_wrapped", LabelPurpose.RawText);

    /// <summary>The table of the shift of the dates of each domain, one row for each, drawn once (decision 0020).</summary>
    public static string DateShiftTable => "date_shift";

    /// <summary>The shift of the dates of a domain, in days, which nobody is told: sealed with a purpose of its own.</summary>
    public static ProtectedColumn DateShift => new(DateShiftTable, "shift", LabelPurpose.DateShift);

    /// <summary>The key of the shift, in the column every wrapped key has, as the key of an item is, for the shift.</summary>
    public static ProtectedColumn DateShiftKey => new(DateShiftTable, ItemKey.Name, LabelPurpose.DateShift);

    /// <summary>The pseudonymized text of an item, sealed with the key of the item as the other texts of it (decision 0030).</summary>
    public static ProtectedColumn PseudonymizedText => new(ItemText, "pseudonymized_text", LabelPurpose.RawText);

    /// <summary>The table of the requests to reverse a marker, one row for each request, never changed.</summary>
    public static string ReversalRequest => "reversal_request";

    /// <summary>Why the identity is asked for and what will be done with it, sealed with the purpose of the map: the event of the request never carries them.</summary>
    public static ProtectedColumn ReversalRequestText => new(ReversalRequest, "justification", LabelPurpose.ReversalMap);

    /// <summary>The key of the text of a request, in the column every wrapped key has.</summary>
    public static ProtectedColumn ReversalRequestKey => new(ReversalRequest, ItemKey.Name, LabelPurpose.ReversalMap);

    /// <summary>The table of the decisions of criterion of a domain, one row for each decision, never changed.</summary>
    public static string Criterion => "criterion_decision";

    /// <summary>The question a decision of criterion answers, typed by who decided.</summary>
    public static ProtectedColumn CriterionQuestion => new(Criterion, "question", LabelPurpose.RawText);

    /// <summary>What was decided, sealed with the key of the decision.</summary>
    public static ProtectedColumn CriterionDecision => new(Criterion, "decision", LabelPurpose.RawText);

    /// <summary>Why it was decided, sealed with the key of the decision.</summary>
    public static ProtectedColumn CriterionReason => new(Criterion, "rationale", LabelPurpose.RawText);

    /// <summary>The key of the texts of a decision, in the column every wrapped key has.</summary>
    public static ProtectedColumn CriterionKey => new(Criterion, ItemKey.Name, LabelPurpose.RawText);

    /// <summary>The table of the entries of the glossary of a domain, one row for each entry, never changed.</summary>
    public static string Glossary => "glossary_entry";

    /// <summary>The term an entry explains, typed by who wrote it.</summary>
    public static ProtectedColumn GlossaryTerm => new(Glossary, "term", LabelPurpose.RawText);

    /// <summary>What the term means in the material of the domain, sealed with the key of the entry.</summary>
    public static ProtectedColumn GlossaryMeaning => new(Glossary, "meaning", LabelPurpose.RawText);

    /// <summary>In which context the term appears, sealed with the key of the entry.</summary>
    public static ProtectedColumn GlossaryContext => new(Glossary, "usage_context", LabelPurpose.RawText);

    /// <summary>A synthetic example of use, sealed with the key of the entry.</summary>
    public static ProtectedColumn GlossaryExample => new(Glossary, "example", LabelPurpose.RawText);

    /// <summary>What the term means in common use, when it means something there too, sealed with the key of the entry.</summary>
    public static ProtectedColumn GlossaryCommonMeaning => new(Glossary, "common_meaning", LabelPurpose.RawText);

    /// <summary>What tells the two meanings apart, sealed with the key of the entry.</summary>
    public static ProtectedColumn GlossaryDistinction => new(Glossary, "distinction", LabelPurpose.RawText);

    /// <summary>The key of the texts of an entry, in the column every wrapped key has.</summary>
    public static ProtectedColumn GlossaryKey => new(Glossary, ItemKey.Name, LabelPurpose.RawText);

    /// <summary>The table of the doubts about a term, one row for each time one was raised.</summary>
    public static string GlossaryDoubt => "glossary_doubt";

    /// <summary>The word a doubt is about, cut by the system from the text of an item; gone, with its key, once that text changes.</summary>
    public static ProtectedColumn DoubtTerm => new(GlossaryDoubt, "term", LabelPurpose.RawText);

    /// <summary>The key of the term of a doubt, in the column every wrapped key has.</summary>
    public static ProtectedColumn DoubtKey => new(GlossaryDoubt, ItemKey.Name, LabelPurpose.RawText);

    /// <summary>The table of the requests to export, one row for each.</summary>
    public static string ExportRequest => "export_request";

    /// <summary>The table of the decisions on the requests to export, one row for each request decided, all of it in clear.</summary>
    public static string ExportDecision => "export_decision";

    /// <summary>The table of the productions of the exports, one row for each time one was sent to be produced, all of it in clear.</summary>
    public static string ExportRun => "export_run";

    /// <summary>The table of what the audit found in the files of the exports, one row for each place, all of it in clear.</summary>
    public static string ExportFinding => "export_finding";

    /// <summary>The table of the deliveries of an export, one row for each request delivered, with its mark and never who receives it.</summary>
    public static string ExportDelivery => "export_delivery";

    /// <summary>Who receives what is exported, under the purpose of the raw text because every domain already has its label.</summary>
    public static ProtectedColumn ExportRecipient => new(ExportRequest, "recipient", LabelPurpose.RawText);

    /// <summary>The reference of the contract a request is made under.</summary>
    public static ProtectedColumn ExportContract => new(ExportRequest, "contract", LabelPurpose.RawText);

    /// <summary>The key of the recipient and of the contract, in the column every wrapped key has.</summary>
    public static ProtectedColumn ExportRequestKey => new(ExportRequest, ItemKey.Name, LabelPurpose.RawText);

    /// <summary>The table of the markers held in the installation, one row for each marker drawn.</summary>
    public static string MarkerInUse => "marker_in_use";

    /// <summary>The table of the markers an item holds.</summary>
    public static string ItemMarker => "item_marker";

    /// <summary>The columns stored sealed.</summary>
    public static IReadOnlyList<ProtectedColumn> Protected =>
        [
            RawText, SanitizedText, Occurrences, SanitizationTrail, ItemKey, Entries, MapKey, Origin, OriginKey, DateShift, DateShiftKey, PseudonymizedText, ReversalRequestText, ReversalRequestKey,
            CriterionQuestion, CriterionDecision, CriterionReason, CriterionKey,
            GlossaryTerm, GlossaryMeaning, GlossaryContext, GlossaryExample, GlossaryCommonMeaning, GlossaryDistinction, GlossaryKey,
            DoubtTerm, DoubtKey,
            ExportRecipient, ExportContract, ExportRequestKey
        ];

    /// <summary>The columns stored in clear: identifiers, the domain, dates, words and numbers the tables check, and the markers, which keep nothing of an original.</summary>
    public static IReadOnlyList<ClearColumn> Clear =>
    [
        new(ItemText, IdColumn, ClearKind.Identifier),
        new(ItemText, DomainColumn, ClearKind.Domain),
        new(ItemText, "recorded_at", ClearKind.Moment),
        new(ItemText, "emptied_at", ClearKind.Moment),
        new(ItemText, EpochColumn, ClearKind.Epoch),
        new(ItemText, BatchColumn, ClearKind.Identifier),
        new(ItemText, WrittenInColumn, ClearKind.Transaction),
        new(ItemText, "accommodated_into", ClearKind.Motive),
        new(ItemText, "losses", ClearKind.Motive),
        new(ItemText, "removed_passages", ClearKind.Epoch),
        new(ItemText, "pseudonymized_passages", ClearKind.Epoch),
        new(ItemText, "preserved_passages", ClearKind.Epoch),
        new(ItemText, "sanitization_version", ClearKind.Motive),
        new(ItemText, "sanitization_counts", ClearKind.Counts),
        new(ItemText, "sanitization_untreated", ClearKind.Counts),
        new(ItemText, "model_version", ClearKind.Motive),
        new(ItemText, "contract_version", ClearKind.Motive),
        new(ItemText, PositionColumn, ClearKind.Epoch),
        new(ItemText, RepliesToColumn, ClearKind.Epoch),
        new(ItemText, SaidAtColumn, ClearKind.Moment),
        new(ItemText, AuthorMarkerColumn, ClearKind.Motive),
        new(ItemText, "code", ClearKind.Motive),
        new(SanitizationVersion, IdColumn, ClearKind.Identifier),
        new(SanitizationVersion, DomainColumn, ClearKind.Domain),
        new(SanitizationVersion, "version", ClearKind.Motive),
        new(SanitizationVersion, "steps", ClearKind.Steps),
        new(TaxonomyVersion, IdColumn, ClearKind.Identifier),
        new(TaxonomyVersion, DomainColumn, ClearKind.Domain),
        new(TaxonomyVersion, "version", ClearKind.Motive),
        new(TaxonomyVersion, "digest", ClearKind.Motive),
        new(TaxonomyVersion, "categories", ClearKind.Motive),
        new(TaxonomyVersion, "axis_values", ClearKind.Motive),
        new(TaxonomyVersion, "undecided_reasons", ClearKind.Motive),
        new(TaxonomyVersion, "loaded_at", ClearKind.Moment),
        new(TaxonomyVersion, "category_digests", ClearKind.Motive),
        new(TaxonomyVersion, "declared_changes", ClearKind.Motive),
        new(TaxonomyVersion, "document", ClearKind.Taxonomy),
        new(ReversalMap, IdColumn, ClearKind.Identifier),
        new(ReversalMap, DomainColumn, ClearKind.Domain),
        new(ReversalMap, ItemColumn, ClearKind.Identifier),
        new(ReversalMap, "recorded_at", ClearKind.Moment),
        new(ReversalMap, "emptied_at", ClearKind.Moment),
        new(ReversalMap, EpochColumn, ClearKind.Epoch),
        new(ReversalMap, BatchColumn, ClearKind.Identifier),
        new(ReversalMap, WrittenInColumn, ClearKind.Transaction),
        new(ItemEmptied, IdColumn, ClearKind.Identifier),
        new(ItemEmptied, DomainColumn, ClearKind.Domain),
        new(ItemEmptied, ItemColumn, ClearKind.Identifier),
        new(ItemListing, IdColumn, ClearKind.Identifier),
        new(ItemListing, DomainColumn, ClearKind.Domain),
        new(ItemListing, ItemColumn, ClearKind.Identifier),
        new(ItemListing, BatchColumn, ClearKind.Identifier),
        new(ItemListing, "recorded_at", ClearKind.Moment),
        new(ItemListing, "accommodated_into", ClearKind.Motive),
        new(ItemListing, PositionColumn, ClearKind.Epoch),
        new(ItemListing, RepliesToColumn, ClearKind.Epoch),
        new(ItemListing, SaidAtColumn, ClearKind.Moment),
        new(ItemListing, AuthorMarkerColumn, ClearKind.Motive),
        new(ItemListing, "code", ClearKind.Motive),
        new(ItemCleared, IdColumn, ClearKind.Identifier),
        new(ItemCleared, DomainColumn, ClearKind.Domain),
        new(ItemCleared, ItemColumn, ClearKind.Identifier),
        new(ItemCleared, "version", ClearKind.Motive),
        new(ItemCleared, "cleared_at", ClearKind.Moment),
        new(IngestionBatch, IdColumn, ClearKind.Identifier),
        new(IngestionBatch, DomainColumn, ClearKind.Domain),
        new(IngestionBatch, "state", ClearKind.Status),
        new(IngestionBatch, "motive", ClearKind.Motive),
        new(IngestionBatch, "condition", ClearKind.Motive),
        new(IngestionBatch, "opened_by", ClearKind.Identifier),
        new(IngestionBatch, "opened_at", ClearKind.Moment),
        new(IngestionBatch, "closed_at", ClearKind.Moment),
        new(IngestionBatch, "submission", ClearKind.Motive),
        new(IngestionBatch, "received_bytes", ClearKind.Identifier),
        new(IngestionBatch, "received_digest", ClearKind.Motive),
        new(IngestionBatch, "warning", ClearKind.Motive),
        new(IngestionBatch, "origin_state", ClearKind.Motive),
        new(BatchOrigin, IdColumn, ClearKind.Identifier),
        new(BatchOrigin, DomainColumn, ClearKind.Domain),
        new(BatchOrigin, BatchColumn, ClearKind.Identifier),
        new(BatchOrigin, "recorded_at", ClearKind.Moment),
        new(BatchOrigin, EpochColumn, ClearKind.Epoch),
        new(DateShiftTable, IdColumn, ClearKind.Identifier),
        new(DateShiftTable, DomainColumn, ClearKind.Domain),
        new(DateShiftTable, "drawn_at", ClearKind.Moment),
        new(DateShiftTable, EpochColumn, ClearKind.Epoch),
        new(IngestionBatch, "review_sample", ClearKind.Motive),
        new(IngestionBatch, "sampled_at", ClearKind.Moment),
        new(IngestionBatch, "reviewed_by", ClearKind.Identifier),
        new(IngestionBatch, "reviewed_at", ClearKind.Moment),
        new(IngestionBatch, "review_finding", ClearKind.Motive),
        new(IngestionBatch, "declared_form", ClearKind.Motive),
        new(IngestionBatch, "source_form", ClearKind.Motive),
        new(IngestionBatch, "reviewed_position", ClearKind.Epoch),
        new(IngestionBatch, "finding_position", ClearKind.Epoch),
        new(IngestionBatch, "declared_digest_algorithm", ClearKind.Motive),
        new(IngestionBatch, "declared_digest", ClearKind.Motive),
        new(ReplicationOccurrence, IdColumn, ClearKind.Identifier),
        new(ReplicationOccurrence, DomainColumn, ClearKind.Domain),
        new(ReplicationOccurrence, BatchColumn, ClearKind.Identifier),
        new(ReplicationOccurrence, ItemColumn, ClearKind.Identifier),
        new(ReplicationOccurrence, "message_position", ClearKind.Epoch),
        new(ReplicationOccurrence, "text_digest", ClearKind.Motive),
        new(ReplicationOccurrence, "sender_digest", ClearKind.Motive),
        new(ReplicationOccurrence, "text_length", ClearKind.Epoch),
        new(ReplicationOccurrence, SaidAtColumn, ClearKind.Moment),
        new(ReplicationOccurrence, WrittenInColumn, ClearKind.Transaction),
        new(ReplicationMark, IdColumn, ClearKind.Identifier),
        new(ReplicationMark, DomainColumn, ClearKind.Domain),
        new(ReplicationMark, BatchColumn, ClearKind.Identifier),
        new(ReplicationMark, ItemColumn, ClearKind.Identifier),
        new(ReplicationMark, "message_position", ClearKind.Epoch),
        new(ReplicationMark, "first_item_id", ClearKind.Identifier),
        new(ReplicationMark, "first_message_position", ClearKind.Epoch),
        new(ReplicationMark, WrittenInColumn, ClearKind.Transaction),
        new(RerunTable, IdColumn, ClearKind.Identifier),
        new(RerunTable, DomainColumn, ClearKind.Domain),
        new(RerunTable, "target_version", ClearKind.Motive),
        new(RerunTable, "requested_by", ClearKind.Identifier),
        new(RerunTable, "requested_at", ClearKind.Moment),
        new(MarkerInUse, IdColumn, ClearKind.Identifier),
        new(MarkerInUse, DomainColumn, ClearKind.Domain),
        new(MarkerInUse, "marker", ClearKind.Motive),
        new(MarkerInUse, "kind", ClearKind.Motive),
        new(MarkerInUse, BatchColumn, ClearKind.Identifier),
        new(ItemMarker, IdColumn, ClearKind.Identifier),
        new(ItemMarker, DomainColumn, ClearKind.Domain),
        new(ItemMarker, ItemColumn, ClearKind.Identifier),
        new(ItemMarker, "marker", ClearKind.Motive),
        new(ItemMarker, "author", ClearKind.Flag),
        new(RerunItemTable, IdColumn, ClearKind.Identifier),
        new(RerunItemTable, DomainColumn, ClearKind.Domain),
        new(RerunItemTable, "rerun_id", ClearKind.Identifier),
        new(RerunItemTable, ItemColumn, ClearKind.Identifier),
        new(RerunItemTable, "state", ClearKind.Status),
        new(RerunItemTable, "hold_until", ClearKind.Moment),
        new(RerunItemTable, "tries", ClearKind.Epoch),
        new(RerunItemTable, "concluded_at", ClearKind.Moment),
        new(RerunItemTable, "result", ClearKind.Motive),
        new(RerunItemTable, "refusal", ClearKind.Motive),
        new(RerunItemTable, "model_version", ClearKind.Motive),
        new(RerunItemTable, "contract_version", ClearKind.Motive),
        new(ReversalRequest, IdColumn, ClearKind.Identifier),
        new(ReversalRequest, DomainColumn, ClearKind.Domain),
        new(ReversalRequest, ItemColumn, ClearKind.Identifier),
        new(ReversalRequest, "marker", ClearKind.Motive),
        new(ReversalRequest, "requested_by", ClearKind.Identifier),
        new(ReversalRequest, "requested_at", ClearKind.Moment),
        new(ReversalRequest, "term_days", ClearKind.Epoch),
        new(ReversalRequest, EpochColumn, ClearKind.Epoch),
        new(AuthorizationTable, IdColumn, ClearKind.Identifier),
        new(AuthorizationTable, DomainColumn, ClearKind.Domain),
        new(AuthorizationTable, "request_id", ClearKind.Identifier),
        new(AuthorizationTable, "authorized_by", ClearKind.Identifier),
        new(AuthorizationTable, "authorized_at", ClearKind.Moment),
        new(AuthorizationTable, "valid_until", ClearKind.Moment),
        new(RevelationTable, IdColumn, ClearKind.Identifier),
        new(RevelationTable, DomainColumn, ClearKind.Domain),
        new(RevelationTable, "authorization_id", ClearKind.Identifier),
        new(RevelationTable, "revealed_at", ClearKind.Moment),
        new(Annotation, "id", ClearKind.Identifier),
        new(Annotation, "domain_id", ClearKind.Domain),
        new(Annotation, "author_id", ClearKind.Identifier),
        new(Annotation, "taxonomy_version", ClearKind.Motive),
        new(Annotation, "target_kind", ClearKind.Status),
        new(Annotation, "item_id", ClearKind.Identifier),
        new(Annotation, "batch_id", ClearKind.Identifier),
        new(Annotation, "span_start", ClearKind.Epoch),
        new(Annotation, "span_end", ClearKind.Epoch),
        new(Annotation, "span_unit", ClearKind.Status),
        new(Annotation, "outcome", ClearKind.Status),
        new(Annotation, "undecided_reason", ClearKind.Motive),
        new(Annotation, "categories", ClearKind.Motive),
        new(Annotation, "principal", ClearKind.Motive),
        new(Annotation, "principal_derived", ClearKind.Flag),
        new(Annotation, "axis_values", ClearKind.Motive),
        new(Annotation, "provenance", ClearKind.Status),
        new(Annotation, "suggestion_version", ClearKind.Motive),
        new(Annotation, "corrects", ClearKind.Identifier),
        new(Annotation, "not_independent", ClearKind.Flag),
        new(Annotation, "recorded_at", ClearKind.Moment),
        new(Annotation, "scope_first_item", ClearKind.Identifier),
        new(Annotation, "scope_last_item", ClearKind.Identifier),
        new(Annotation, "scope_neighbour_read", ClearKind.Flag),
        new(Annotation, "scope_items_read", ClearKind.Epoch),
        new(Annotation, "support_whole", ClearKind.Flag),
        new(Annotation, "campaign_id", ClearKind.Identifier),
        new(Annotation, "reading_id", ClearKind.Identifier),
        new(Campaign, "id", ClearKind.Identifier),
        new(Campaign, "domain_id", ClearKind.Domain),
        new(Campaign, "taxonomy_version", ClearKind.Motive),
        new(Campaign, "form", ClearKind.Status),
        new(Campaign, "pair_percent", ClearKind.Epoch),
        new(Campaign, "repeat_percent", ClearKind.Epoch),
        new(Campaign, "repeat_days", ClearKind.Epoch),
        new(Campaign, "counts_categories", ClearKind.Flag),
        new(Campaign, "counts_principal", ClearKind.Flag),
        new(Campaign, "counts_axes", ClearKind.Flag),
        new(Campaign, "boundary_tolerance", ClearKind.Epoch),
        new(Campaign, "credit", ClearKind.Status),
        new(Campaign, "distance", ClearKind.Status),
        new(Campaign, "arbitration", ClearKind.Status),
        new(Campaign, "suggestion", ClearKind.Flag),
        new(Campaign, "stop", ClearKind.Status),
        new(Campaign, "stop_on", ClearKind.Day),
        new(Campaign, "floor_percent", ClearKind.Epoch),
        new(Campaign, "seed", ClearKind.Motive),
        new(Campaign, "opened_by", ClearKind.Identifier),
        new(Campaign, "opened_at", ClearKind.Moment),
        new(Campaign, "closed_by", ClearKind.Identifier),
        new(Campaign, "closed_at", ClearKind.Moment),
        new(Campaign, "lacking", ClearKind.Epoch),
        new(Campaign, "pairable", ClearKind.Epoch),
        new(Campaign, "drawn_by", ClearKind.Status),
        new(CampaignPerson, "id", ClearKind.Identifier),
        new(CampaignPerson, "domain_id", ClearKind.Domain),
        new(CampaignPerson, "campaign_id", ClearKind.Identifier),
        new(CampaignPerson, "person_id", ClearKind.Identifier),
        new(CampaignPerson, "label", ClearKind.Motive),
        new(CampaignItem, "id", ClearKind.Identifier),
        new(CampaignItem, "domain_id", ClearKind.Domain),
        new(CampaignItem, "campaign_id", ClearKind.Identifier),
        new(CampaignItem, "item_id", ClearKind.Identifier),
        new(Divergence, "id", ClearKind.Identifier),
        new(Divergence, "domain_id", ClearKind.Domain),
        new(Divergence, "campaign_id", ClearKind.Identifier),
        new(Divergence, "item_id", ClearKind.Identifier),
        new(Divergence, "first_annotation_id", ClearKind.Identifier),
        new(Divergence, "second_annotation_id", ClearKind.Identifier),
        new(Divergence, "differs", ClearKind.Motive),
        new(Divergence, "opened_at", ClearKind.Moment),
        new(Resolution, "id", ClearKind.Identifier),
        new(Resolution, "domain_id", ClearKind.Domain),
        new(Resolution, "divergence_id", ClearKind.Identifier),
        new(Resolution, "chosen_annotation_id", ClearKind.Identifier),
        new(Resolution, "refused_annotation_id", ClearKind.Identifier),
        new(Resolution, "motive", ClearKind.Motive),
        new(Resolution, "undecided_reason", ClearKind.Motive),
        new(Resolution, "arbitrated_by", ClearKind.Identifier),
        new(Resolution, "resolved_at", ClearKind.Moment),
        new(Measurement, "id", ClearKind.Identifier),
        new(Measurement, "domain_id", ClearKind.Domain),
        new(Measurement, "campaign_id", ClearKind.Identifier),
        new(Measurement, "replicated", ClearKind.Status),
        new(Measurement, "decimal_places", ClearKind.Epoch),
        new(Measurement, "later_readings", ClearKind.Epoch),
        new(Measurement, "span_readings", ClearKind.Epoch),
        new(Measurement, "results", ClearKind.Measures),
        new(Measurement, "base_digest", ClearKind.Motive),
        new(Measurement, "parts", ClearKind.Counts),
        new(Measurement, "measured_by", ClearKind.Identifier),
        new(Measurement, "measured_at", ClearKind.Moment),
        new(Measurement, "read_twice", ClearKind.Epoch),
        new(Measurement, "beside", ClearKind.Counts),
        new(PublishedCount, "id", ClearKind.Identifier),
        new(PublishedCount, "domain_id", ClearKind.Domain),
        new(PublishedCount, "batch_id", ClearKind.Identifier),
        new(PublishedCount, "campaign_id", ClearKind.Identifier),
        new(PublishedCount, "parts", ClearKind.Counts),
        new(PublishedCount, "published_at", ClearKind.Moment),
        new(PublishedCount, "told", ClearKind.Counts),
        new(ExampleWithheld, "id", ClearKind.Identifier),
        new(ExampleWithheld, "domain_id", ClearKind.Domain),
        new(ExampleWithheld, "glossary_entry_id", ClearKind.Identifier),
        new(ExampleWithheld, "taxonomy_version", ClearKind.Motive),
        new(ExampleWithheld, "category", ClearKind.Motive),
        new(ExampleWithheld, "withheld_at", ClearKind.Moment),
        new(ReadinessOpinion, "id", ClearKind.Identifier),
        new(ReadinessOpinion, "domain_id", ClearKind.Domain),
        new(ReadinessOpinion, "campaign_id", ClearKind.Identifier),
        new(ReadinessOpinion, "opinion", ClearKind.Measures),
        new(ReadinessOpinion, "set_digest", ClearKind.Motive),
        new(ReadinessOpinion, "issued_by", ClearKind.Identifier),
        new(ReadinessOpinion, "issued_at", ClearKind.Moment),
        new(AnnotationStale, "id", ClearKind.Identifier),
        new(AnnotationStale, "domain_id", ClearKind.Domain),
        new(AnnotationStale, "annotation_id", ClearKind.Identifier),
        new(AnnotationStale, "marked_at", ClearKind.Moment),
        new(AnnotationSupport, "id", ClearKind.Identifier),
        new(AnnotationSupport, "domain_id", ClearKind.Domain),
        new(AnnotationSupport, "annotation_id", ClearKind.Identifier),
        new(AnnotationSupport, "item_id", ClearKind.Identifier),
        new(AnnotationSupport, "span_start", ClearKind.Epoch),
        new(AnnotationSupport, "span_end", ClearKind.Epoch),
        new(AnnotationSupport, "span_unit", ClearKind.Status),
        new(AnnotationSupport, "stale_at", ClearKind.Moment),
        new(SpanReading, "id", ClearKind.Identifier),
        new(SpanReading, "domain_id", ClearKind.Domain),
        new(SpanReading, "author_id", ClearKind.Identifier),
        new(SpanReading, "item_id", ClearKind.Identifier),
        new(SpanReading, "campaign_id", ClearKind.Identifier),
        new(SpanReading, "taxonomy_version", ClearKind.Motive),
        new(SpanReading, "undecided_reason", ClearKind.Motive),
        new(SpanReading, "recorded_at", ClearKind.Moment),
        new(SpanReading, "stale_at", ClearKind.Moment),
        new(Assignment, "id", ClearKind.Identifier),
        new(Assignment, "domain_id", ClearKind.Domain),
        new(Assignment, "person_id", ClearKind.Identifier),
        new(Assignment, "item_id", ClearKind.Identifier),
        new(Assignment, "made_by", ClearKind.Identifier),
        new(Assignment, "made_at", ClearKind.Moment),
        new(Assignment, "removed_by", ClearKind.Identifier),
        new(Assignment, "removed_at", ClearKind.Moment),
        new(Assignment, "campaign_id", ClearKind.Identifier),
        new(Assignment, "position", ClearKind.Epoch),
        new(Assignment, "passage", ClearKind.Epoch),
        new(Assignment, "seed", ClearKind.Motive),
        new(PersonalDataReport, "id", ClearKind.Identifier),
        new(PersonalDataReport, "domain_id", ClearKind.Domain),
        new(PersonalDataReport, "item_id", ClearKind.Identifier),
        new(PersonalDataReport, "span_start", ClearKind.Epoch),
        new(PersonalDataReport, "span_end", ClearKind.Epoch),
        new(PersonalDataReport, "span_unit", ClearKind.Status),
        new(PersonalDataReport, "clearance", ClearKind.Identifier),
        new(PersonalDataReport, "motive", ClearKind.Motive),
        new(PersonalDataReport, "reported_by", ClearKind.Identifier),
        new(PersonalDataReport, "reported_at", ClearKind.Moment),
        new(PersonalDataReport, "state", ClearKind.Status),
        new(PersonalDataReport, "decided_by", ClearKind.Identifier),
        new(PersonalDataReport, "decided_at", ClearKind.Moment),
        new(AnnotationDraft, "id", ClearKind.Identifier),
        new(AnnotationDraft, "domain_id", ClearKind.Domain),
        new(AnnotationDraft, "person_id", ClearKind.Identifier),
        new(AnnotationDraft, "item_id", ClearKind.Identifier),
        new(AnnotationDraft, "undecided", ClearKind.Flag),
        new(AnnotationDraft, "undecided_reason", ClearKind.Motive),
        new(AnnotationDraft, "categories", ClearKind.Motive),
        new(AnnotationDraft, "principal", ClearKind.Motive),
        new(AnnotationDraft, "principal_tied", ClearKind.Flag),
        new(AnnotationDraft, "axis_values", ClearKind.Motive),
        new(AnnotationDraft, "saved_at", ClearKind.Moment),
        new(AnnotationDraft, "whole", ClearKind.Flag),
        new(AnnotationDraft, "support", ClearKind.Motive),
        new(AnnotationDraft, "begun_at", ClearKind.Moment),
        new(Criterion, IdColumn, ClearKind.Identifier),
        new(Criterion, DomainColumn, ClearKind.Domain),
        new(Criterion, EpochColumn, ClearKind.Epoch),
        new(Criterion, "decided_by", ClearKind.Identifier),
        new(Criterion, "decided_at", ClearKind.Moment),
        new(Criterion, "replaces", ClearKind.Identifier),
        new(Glossary, IdColumn, ClearKind.Identifier),
        new(Glossary, DomainColumn, ClearKind.Domain),
        new(Glossary, EpochColumn, ClearKind.Epoch),
        new(Glossary, "written_by", ClearKind.Identifier),
        new(Glossary, "written_at", ClearKind.Moment),
        new(Glossary, "replaces", ClearKind.Identifier),
        new(Glossary, "state", ClearKind.Status),
        new(Glossary, "checked_items", ClearKind.Epoch),
        new(Glossary, "checked_to", ClearKind.Identifier),
        new(Glossary, "items_to_check", ClearKind.Epoch),
        new(Glossary, "unopened_items", ClearKind.Epoch),
        new(GlossaryDoubt, IdColumn, ClearKind.Identifier),
        new(GlossaryDoubt, DomainColumn, ClearKind.Domain),
        new(GlossaryDoubt, "item_id", ClearKind.Identifier),
        new(GlossaryDoubt, EpochColumn, ClearKind.Epoch),
        new(GlossaryDoubt, "raised_by", ClearKind.Identifier),
        new(GlossaryDoubt, "raised_at", ClearKind.Moment),
        new(GlossaryDoubt, "answered_by", ClearKind.Identifier),
        new(ExportRequest, IdColumn, ClearKind.Identifier),
        new(ExportRequest, DomainColumn, ClearKind.Domain),
        new(ExportRequest, "campaign_id", ClearKind.Identifier),
        new(ExportRequest, "condition", ClearKind.Motive),
        new(ExportRequest, "leaves_out", ClearKind.Flag),
        new(ExportRequest, "selection_digest", ClearKind.Motive),
        new(ExportRequest, "counts", ClearKind.Measures),
        new(ExportRequest, EpochColumn, ClearKind.Epoch),
        new(ExportRequest, "requested_by", ClearKind.Identifier),
        new(ExportRequest, "requested_at", ClearKind.Moment),
        new(ExportRequest, "check_outcome", ClearKind.Status),
        new(ExportRequest, "check_findings", ClearKind.Measures),
        new(ExportDecision, IdColumn, ClearKind.Identifier),
        new(ExportDecision, DomainColumn, ClearKind.Domain),
        new(ExportDecision, "request_id", ClearKind.Identifier),
        new(ExportDecision, "outcome", ClearKind.Motive),
        new(ExportDecision, "reason", ClearKind.Motive),
        new(ExportDecision, "decided_by", ClearKind.Identifier),
        new(ExportDecision, "decided_at", ClearKind.Moment),
        new(ExportDecision, "valid_until", ClearKind.Moment),
        new(ExportRun, IdColumn, ClearKind.Identifier),
        new(ExportRun, DomainColumn, ClearKind.Domain),
        new(ExportRun, "request_id", ClearKind.Identifier),
        new(ExportRun, "asked_by", ClearKind.Identifier),
        new(ExportRun, "state", ClearKind.Motive),
        new(ExportRun, "started_at", ClearKind.Moment),
        new(ExportRun, "stopped_at", ClearKind.Epoch),
        new(ExportRun, "content_digest", ClearKind.Motive),
        new(ExportRun, "seal_sequence", ClearKind.Identifier),
        new(ExportRun, "core_version", ClearKind.Motive),
        new(ExportRun, "sanitization_version", ClearKind.Motive),
        new(ExportRun, "ended_at", ClearKind.Moment),
        new(ExportFinding, IdColumn, ClearKind.Identifier),
        new(ExportFinding, DomainColumn, ClearKind.Domain),
        new(ExportFinding, "request_id", ClearKind.Identifier),
        new(ExportFinding, "files_digest", ClearKind.Motive),
        new(ExportFinding, "item_id", ClearKind.Identifier),
        new(ExportFinding, "file", ClearKind.Motive),
        new(ExportFinding, "record", ClearKind.Epoch),
        new(ExportFinding, "part", ClearKind.Epoch),
        new(ExportFinding, "span_start", ClearKind.Epoch),
        new(ExportFinding, "span_end", ClearKind.Epoch),
        new(ExportFinding, "kind", ClearKind.Motive),
        new(ExportFinding, "released_by", ClearKind.Identifier),
        new(ExportFinding, "released_at", ClearKind.Moment),
        new(ExportFinding, "reason", ClearKind.Motive),
        new(ExportDelivery, IdColumn, ClearKind.Identifier),
        new(ExportDelivery, DomainColumn, ClearKind.Domain),
        new(ExportDelivery, "request_id", ClearKind.Identifier),
        new(ExportDelivery, "run_id", ClearKind.Identifier),
        new(ExportDelivery, "delivered_by", ClearKind.Identifier),
        new(ExportDelivery, "mark", ClearKind.Motive),
        new(ExportDelivery, "condition", ClearKind.Motive),
        new(ExportDelivery, "content_digest", ClearKind.Motive),
        new(ExportDelivery, "archive_digest", ClearKind.Motive),
        new(ExportDelivery, "delivered_at", ClearKind.Moment),
    ];
}
