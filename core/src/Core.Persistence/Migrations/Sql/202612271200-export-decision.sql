-- The decision on a request to export: one for each request, by another person who curates the domain. An approval holds for seven days by the clock of the database and for the set it was given to;
-- a request refused or whose approval ran out never holds again, since the decision neither changes nor goes, and another one is asked for.
SELECT public.create_content_table('export_decision',
    $columns$request_id bigint NOT NULL,
     outcome text NOT NULL,
     reason text,
     decided_by bigint NOT NULL REFERENCES public.person (id),
     decided_at timestamptz NOT NULL,
     valid_until timestamptz,
     CONSTRAINT export_decision_of_request FOREIGN KEY (request_id, domain_id) REFERENCES content.export_request (id, domain_id),
     CONSTRAINT export_decision_once UNIQUE (request_id),
     CONSTRAINT export_decision_listed CHECK (outcome IN ('approved', 'refused')),
     CONSTRAINT export_decision_reason_listed CHECK (reason IN ('wrong_set', 'wrong_recipient', 'wrong_condition', 'other')),
     CONSTRAINT export_decision_whole CHECK ((outcome = 'refused') = (reason IS NOT NULL) AND (outcome = 'approved') = (valid_until IS NOT NULL))$columns$);

-- The moment and how long it holds are not the application's to write.
GRANT SELECT ON content.export_decision TO app;
GRANT INSERT (domain_id, request_id, outcome, reason, decided_by) ON content.export_decision TO app;

CREATE POLICY export_decision_only_for_the_curation ON content.export_decision AS RESTRICTIVE FOR SELECT
    USING ((SELECT pg_catalog.current_setting('app.actor', true) LIKE 'system:_%'
        OR public.function_in(public.declared_person(), public.declared_domain()) IS NOT DISTINCT FROM 'Curadoria do acervo'));

CREATE FUNCTION public.bound_export_decision() RETURNS trigger
LANGUAGE plpgsql
AS $bound$
BEGIN
    -- A row of a domain other than the declared one, or with none declared, is the row policy's to refuse, with its own refusal.
    IF public.restore_window_is_open() OR public.declared_domain() IS NULL OR NEW.domain_id IS DISTINCT FROM public.declared_domain() THEN
        RETURN NEW;
    END IF;

    IF NEW.decided_by IS DISTINCT FROM public.declared_person() OR public.function_in(NEW.decided_by, NEW.domain_id) IS DISTINCT FROM 'Curadoria do acervo' THEN
        RAISE EXCEPTION 'an export is decided by who curates the domain, in their own name'
            USING ERRCODE = 'CE007', CONSTRAINT = 'export_decision_by_the_curation', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF EXISTS (SELECT 1 FROM content.export_request r WHERE r.id = NEW.request_id AND r.requested_by = NEW.decided_by) THEN
        RAISE EXCEPTION 'who asked for an export does not decide on it'
            USING ERRCODE = 'CE007', CONSTRAINT = 'export_decision_of_another', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    -- What the production would stop at may still be approved; what was not checked, changed or did not open may only be refused.
    IF NEW.outcome = 'approved' AND EXISTS (
        SELECT 1 FROM content.export_request r WHERE r.id = NEW.request_id AND (r.check_outcome IN ('clear', 'blocked')) IS NOT TRUE) THEN
        RAISE EXCEPTION 'an export is approved only after its check, and not when the set changed or was not read'
            USING ERRCODE = 'CE007', CONSTRAINT = 'export_approval_after_the_check', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    NEW.decided_at := pg_catalog.clock_timestamp();
    NEW.valid_until := CASE NEW.outcome WHEN 'approved' THEN NEW.decided_at + interval '168 hours' END;
    RETURN NEW;
END
$bound$;

CREATE FUNCTION public.refuse_export_decision_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    RAISE EXCEPTION 'a decision on an export never changes nor goes'
        USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
END
$refuse$;

-- What the chain says of a decision: what it said of the request, who asked, and until when the approval holds or why it was refused. The application records what it answers and the commit compares it.
CREATE FUNCTION public.export_decision_reference(decided content.export_decision) RETURNS text
LANGUAGE sql
STABLE
RETURN (
    SELECT e.reference || ';pediu=' || e.actor_person_id
        || CASE (decided).outcome WHEN 'approved' THEN pg_catalog.to_char((decided).valid_until AT TIME ZONE 'UTC', '";ate="YYYYMMDD"T"HH24MISS"Z"') ELSE ';motivo=' || (decided).reason END
    FROM public.custody_event e
    WHERE e.item_kind = 'export_request' AND e.item_id = (decided).request_id AND e.step = 'export_requested'
    ORDER BY e.sequence LIMIT 1);

CREATE FUNCTION public.refuse_export_decision_without_event() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF NOT public.restore_window_is_open() AND NOT EXISTS (
        SELECT 1 FROM public.custody_event e
        WHERE e.item_kind = 'export_request' AND e.item_id = NEW.request_id AND e.step = 'export_' || NEW.outcome AND e.actor_person_id = NEW.decided_by
            AND e.reference = public.export_decision_reference(NEW)
            AND e.xmin = pg_catalog.pg_current_xact_id()::pg_catalog.xid AND e.occurred_at >= pg_catalog.transaction_timestamp()) THEN
        RAISE EXCEPTION 'a decision on an export is written only with its event, by its author, in the same transaction'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NULL;
END
$refuse$;

CREATE TRIGGER export_decision_is_of_another_who_curates BEFORE INSERT ON content.export_decision FOR EACH ROW EXECUTE FUNCTION public.bound_export_decision();
CREATE TRIGGER export_decision_never_changes BEFORE UPDATE OR DELETE ON content.export_decision FOR EACH ROW EXECUTE FUNCTION public.refuse_export_decision_change();
CREATE TRIGGER export_decisions_are_never_emptied BEFORE TRUNCATE ON content.export_decision FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_export_decision_change();
CREATE CONSTRAINT TRIGGER export_decision_needs_event AFTER INSERT ON content.export_decision DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public.refuse_export_decision_without_event();
ALTER TABLE content.export_decision ENABLE ALWAYS TRIGGER export_decision_is_of_another_who_curates;
ALTER TABLE content.export_decision ENABLE ALWAYS TRIGGER export_decision_never_changes;
ALTER TABLE content.export_decision ENABLE ALWAYS TRIGGER export_decisions_are_never_emptied;
ALTER TABLE content.export_decision ENABLE ALWAYS TRIGGER export_decision_needs_event;

-- The chain learns the decision and the reading of who receives the set and of the contract, which it records without either. The lists and the shapes are the ones of the 202612270100, and only grow.
ALTER TABLE public.custody_event
    DROP CONSTRAINT custody_event_step_listed,
    DROP CONSTRAINT custody_event_emptying_shape,
    DROP CONSTRAINT custody_event_export_request_shape,
    ADD CONSTRAINT custody_event_step_listed CHECK (step IN
        ('person_created', 'person_deactivated', 'person_function_changed', 'person_password_set', 'correction',
         'raw_text_read', 'sanitized_text_read', 'reversal_entries_read', 'verify_chain', 'item_emptied', 'item_emptying_refused', 'epoch_rotated',
         'domain_created', 'seal_recorded', 'domain_label_rotated',
         'sign_in_accepted', 'sign_in_refused', 'credential_recomputed', 'key_loss_declared', 'recovery_tested', 'verify_guarantees',
         'owner_window_opened', 'owner_window_closed', 'restored', 'restore_rehearsed', 'domain_label_revoked', 'domain_rewrapped',
         'batch_opened', 'batch_closed', 'password_changed', 'configuration_submitted', 'origin_read', 'configuration_approved', 'configuration_refused',
         'configuration_in_force', 'person_email_corrected', 'configuration_not_applied', 'occurrences_read', 'batch_sampled', 'batch_reviewed', 'batch_sanitized',
         'sanitization_rerun', 'item_resanitized', 'batch_pseudonymized',
         'reversal_requested', 'reversal_request_refused', 'reversal_request_read', 'reversal_authorized', 'reversal_authorization_refused', 'reversal_declined',
         'reversal_revealed', 'reversal_denied', 'pseudonymized_text_read', 'item_cleared', 'domain_granted', 'domain_grant_revoked', 'password_reset_issued',
         'access_refused', 'custodian_declared', 'metrics_read', 'annotation_recorded',
         'assignment_made', 'assignment_removed', 'assignment_refused', 'glossary_example_refused',
         'report_recorded', 'report_confirmed', 'report_rejected', 'taxonomy_change_declared',
         'campaign_opened', 'campaign_closed', 'free_text_confirmed', 'divergence_opened', 'divergence_resolved',
         'campaign_redistributed', 'campaign_label_read', 'measurement_recorded', 'example_withheld', 'taxonomy_examples_checked', 'opinion_issued',
         'language_service_restarted', 'language_service_not_restarted', 'date_shift_drawn', 'export_requested', 'export_approved', 'export_refused', 'export_request_read')),
    ADD CONSTRAINT custody_event_emptying_shape CHECK (
        (step IN ('recovery_tested', 'verify_chain')
            OR step IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read')
            OR (reference IS NOT NULL)
                = (step IN ('item_emptied', 'item_emptying_refused', 'domain_label_rotated', 'key_loss_declared', 'owner_window_opened', 'owner_window_closed', 'restored',
                            'restore_rehearsed', 'domain_label_revoked', 'password_changed', 'configuration_approved', 'configuration_refused', 'configuration_in_force',
                            'configuration_not_applied', 'batch_sanitized', 'sanitization_rerun', 'item_resanitized',
                            'reversal_requested', 'reversal_request_refused', 'reversal_authorized', 'reversal_revealed', 'domain_granted', 'password_reset_issued',
                            'access_refused', 'custodian_declared', 'metrics_read', 'assignment_made', 'assignment_removed', 'assignment_refused',
                            'report_recorded', 'report_confirmed', 'report_rejected', 'taxonomy_change_declared', 'campaign_label_read', 'measurement_recorded', 'example_withheld',
                            'taxonomy_examples_checked', 'opinion_issued', 'export_requested', 'export_approved', 'export_refused')
                    OR reason = 'batch_rejected'))
        AND (step NOT IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read')
            OR reference IS NULL OR (actor_person_id IS NOT NULL AND reference ~ '^concessao/[1-9][0-9]{0,17}$'))
        AND (step <> 'verify_chain' OR reference IS NULL OR reference ~ '^requested-by/[1-9][0-9]{0,17}$'
            OR (reference ~ '^(requested-by/[1-9][0-9]{0,17}/)?seal/(count-below|digest-differs)$' AND reason = 'verification_failed' AND corrects IS NULL))
        AND (reference IS NULL OR step IN ('owner_window_opened', 'owner_window_closed', 'restored', 'taxonomy_change_declared', 'export_requested', 'export_approved', 'export_refused') OR reference ~ '^[A-Za-z0-9._/-]{1,64}$')
        AND (step NOT IN ('owner_window_opened', 'owner_window_closed', 'restored') OR reference ~ '^[a-z0-9=;]{1,160}$')
        AND (step <> 'restore_rehearsed' OR reference ~ '^[a-z]+(\.[a-z]+)*$')
        AND (step NOT IN ('item_emptied', 'item_emptying_refused') OR item_kind = 'item_text')
        AND (step = 'item_emptied') = (reason IN ('removal_requested_by_subject', 'contract_requirement'))
        AND (step = 'item_emptying_refused') = (reason IN ('author_without_function', 'item_already_emptied'))
        AND (step <> 'item_emptied' OR actor_person_id IS NOT NULL)),
    ADD CONSTRAINT custody_event_export_request_shape CHECK (
        (step IN ('export_requested', 'export_approved', 'export_refused', 'export_request_read')) = (item_kind = 'export_request')
        AND (item_kind <> 'export_request'
            OR (reason = 'administrative_act' AND actor_person_id IS NOT NULL AND corrects IS NULL
                AND (step = 'export_request_read'
                    OR coalesce(reference ~ ('^campanha=[1-9][0-9]{0,17};itens=[0-9]{1,9};fora=[0-9]{1,9};conjunto=[0-9a-f]{64}'
                        || CASE step WHEN 'export_requested' THEN '$' WHEN 'export_approved' THEN ';pediu=[1-9][0-9]{0,17};ate=[0-9]{8}T[0-9]{6}Z$'
                            ELSE ';pediu=[1-9][0-9]{0,17};motivo=(wrong_set|wrong_recipient|wrong_condition|other)$' END), false)))));

-- The load of a restore, as the 202612270100 had it, with the decisions among the tables it puts back.
CREATE OR REPLACE FUNCTION public.restore_load(table_name text, rows jsonb) RETURNS bigint LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $load$
DECLARE
    target regclass;
    declared integer;
    part bigint;
    loaded bigint := 0;
    previous_actor text := pg_catalog.current_setting('app.actor', true);
    previous_domain text := pg_catalog.current_setting('app.domain', true);
BEGIN
    PERFORM public.restore_require_open();
    BEGIN
        IF table_name NOT IN ('public.domain', 'public.derivation_label', 'public.derivation_label_revocation', 'public.person', 'public.person_change', 'public.person_credential', 'public.domain_grant',
                              'public.custodian', 'public.sign_in_attempt', 'public.configuration_change', 'content.ingestion_batch', 'content.batch_origin', 'content.sanitization_version',
                              'content.item_text', 'content.item_listing', 'content.item_cleared', 'content.reversal_map', 'content.item_emptied', 'content.replication_occurrence',
                              'content.replication_mark', 'content.marker_in_use', 'content.item_marker', 'content.sanitization_rerun', 'content.sanitization_rerun_item', 'content.date_shift',
                              'content.reversal_request', 'content.reversal_authorization', 'content.reversal_revelation',
                              'content.taxonomy_version', 'content.annotation', 'content.annotation_stale', 'content.annotation_support', 'content.assignment', 'content.criterion_decision',
                              'content.glossary_entry', 'content.personal_data_report', 'content.glossary_doubt',
                              'content.campaign', 'content.campaign_person', 'content.campaign_item', 'content.divergence', 'content.resolution', 'content.measurement', 'content.published_count', 'content.example_withheld', 'content.readiness_opinion', 'content.export_request', 'content.export_decision') THEN
            RAISE EXCEPTION 'the table is not one the load puts back' USING ERRCODE = 'CE005';
        END IF;

        target := table_name::regclass;
        IF table_name LIKE 'content.%' THEN
            PERFORM pg_catalog.set_config('app.actor', 'system:copy', true);
            FOR declared IN SELECT DISTINCT (r ->> 'domain_id')::integer FROM jsonb_array_elements(rows) r LOOP
                PERFORM pg_catalog.set_config('app.domain', declared::text, true);
                EXECUTE format('INSERT INTO %s OVERRIDING SYSTEM VALUE SELECT * FROM jsonb_populate_recordset(NULL::%s, $1) WHERE domain_id = $2', target, target) USING rows, declared;
                GET DIAGNOSTICS part = ROW_COUNT;
                loaded := loaded + part;
            END LOOP;
        ELSE
            EXECUTE format('INSERT INTO %s OVERRIDING SYSTEM VALUE SELECT * FROM jsonb_populate_recordset(NULL::%s, $1)', target, target) USING rows;
            GET DIAGNOSTICS loaded = ROW_COUNT;
        END IF;

        IF table_name = 'public.person' THEN
            INSERT INTO public.restore_inactive SELECT id FROM public.person WHERE NOT active;
            UPDATE public.person SET active = true WHERE NOT active;
        END IF;

        IF table_name NOT IN ('public.derivation_label', 'public.derivation_label_revocation', 'public.person_credential') AND loaded > 0 THEN
            PERFORM pg_catalog.setval(pg_catalog.pg_get_serial_sequence(table_name, 'id')::regclass, (SELECT max((r ->> 'id')::bigint) FROM jsonb_array_elements(rows) r));
        END IF;
    EXCEPTION WHEN OTHERS THEN
        PERFORM public.restore_close(false);
        RETURN -1;
    END;

    PERFORM pg_catalog.set_config('app.actor', coalesce(previous_actor, ''), true);
    PERFORM pg_catalog.set_config('app.domain', coalesce(previous_domain, ''), true);
    RETURN loaded;
END
$load$;
