-- What the application reads and writes is granted to the role app alone, and PUBLIC holds nothing on the tables, the view nor the content schema.
-- Each grant is the one the application works through, table by table and column by column; revoking a table from PUBLIC revokes its columns as well.
REVOKE ALL ON public.schema_version, public.schema_failure, public.derivation_label, public.derivation_label_revocation, public.domain, public.domain_grant,
    public.person, public.person_change, public.custody_event, public.item_condition FROM PUBLIC;
REVOKE ALL ON content.item_text, content.reversal_map, content.item_emptied, content.ingestion_batch, content.batch_origin, content.replication_occurrence,
    content.replication_mark, content.sanitization_version, content.date_shift, content.marker_in_use, content.item_marker, content.reversal_request,
    content.reversal_authorization, content.reversal_revelation, content.item_cleared FROM PUBLIC;
REVOKE ALL ON SCHEMA content FROM PUBLIC;

GRANT USAGE ON SCHEMA content TO app;
GRANT SELECT ON public.schema_version, public.schema_failure, public.derivation_label, public.derivation_label_revocation, public.domain, public.domain_grant,
    public.person, public.person_change, public.custody_event, public.item_condition TO app;
GRANT INSERT (name, function_name) ON public.person TO app;
GRANT UPDATE (function_name, active) ON public.person TO app;
GRANT INSERT (person_id, kind, previous_function, new_function, actor_id) ON public.person_change TO app;
GRANT INSERT (actor_person_id, actor_system, item_kind, item_id, step, reason, corrects, reference) ON public.custody_event TO app;
GRANT SELECT ON content.item_emptied, content.ingestion_batch, content.replication_occurrence, content.replication_mark, content.sanitization_version TO app;
GRANT SELECT, INSERT ON content.item_text, content.reversal_map, content.batch_origin, content.date_shift, content.marker_in_use, content.item_marker,
    content.reversal_request, content.reversal_authorization, content.reversal_revelation, content.item_cleared TO app;
-- ensaio: migração publicada alterada
