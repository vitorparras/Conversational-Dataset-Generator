-- Where the audit found a residue in the files of a request to export, in positions, never what is written there: with the digest of the whole files, because the one of a short stretch gives it back by trial.
-- Who approved the request may release one while the approval holds, and the release is of these files only. The findings of an item go with its emptying; one of no item stands outside them.
SELECT public.create_content_table('export_finding',
    $columns$request_id bigint NOT NULL,
     files_digest text NOT NULL,
     item_id bigint,
     file text NOT NULL,
     record integer NOT NULL,
     part integer NOT NULL,
     span_start integer NOT NULL,
     span_end integer NOT NULL,
     kind text NOT NULL,
     released_by bigint REFERENCES public.person (id),
     released_at timestamptz,
     reason text,
     CONSTRAINT export_finding_of_request FOREIGN KEY (request_id, domain_id) REFERENCES content.export_request (id, domain_id),
     CONSTRAINT export_finding_of_item FOREIGN KEY (item_id, domain_id) REFERENCES content.item_text (id, domain_id),
     CONSTRAINT export_finding_once UNIQUE (request_id, files_digest, file, record, part, span_start, span_end, kind),
     CONSTRAINT export_finding_digest_form CHECK (files_digest ~ '^[0-9a-f]{64}$'),
     CONSTRAINT export_finding_file_form CHECK (file ~ '^[a-z]{1,32}[.][a-z]{1,8}$'),
     CONSTRAINT export_finding_place CHECK (record > 0 AND part >= 0 AND span_start >= 0 AND span_end > span_start),
     CONSTRAINT export_finding_kind_listed CHECK (kind IN ('document', 'contact', 'map_name')),
     CONSTRAINT export_finding_reason_listed CHECK (reason IN ('protocol_number', 'amount', 'invented_example', 'other')),
     CONSTRAINT export_finding_released_whole CHECK ((released_by IS NULL) = (reason IS NULL) AND (released_by IS NULL) = (released_at IS NULL))$columns$);

-- A finding is born blocking, and the moment of its release is the database's.
GRANT SELECT, DELETE ON content.export_finding TO app;
GRANT INSERT (domain_id, request_id, files_digest, item_id, file, record, part, span_start, span_end, kind) ON content.export_finding TO app;
GRANT UPDATE (released_by, reason) ON content.export_finding TO app;

CREATE POLICY export_finding_only_for_the_curation ON content.export_finding AS RESTRICTIVE FOR SELECT
    USING ((SELECT pg_catalog.current_setting('app.actor', true) LIKE 'system:_%'
        OR public.function_in(public.declared_person(), public.declared_domain()) IS NOT DISTINCT FROM 'Curadoria do acervo'));
CREATE POLICY export_finding_by_the_system ON content.export_finding AS RESTRICTIVE FOR INSERT
    WITH CHECK ((SELECT pg_catalog.current_setting('app.actor', true) LIKE 'system:_%'));

CREATE FUNCTION public.guard_export_finding() RETURNS trigger
LANGUAGE plpgsql
AS $guard$
DECLARE
    written CONSTANT text[] := ARRAY['released_by', 'released_at', 'reason'];
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF public.custody_event_of_this_transaction('item_text', OLD.item_id, 'item_emptied') THEN
            RETURN OLD;
        END IF;
    ELSIF TG_OP = 'UPDATE' THEN
        IF OLD.released_by IS NULL AND pg_catalog.to_jsonb(NEW) - written = pg_catalog.to_jsonb(OLD) - written THEN
            IF NEW.released_by IS DISTINCT FROM public.declared_person() OR public.function_in(NEW.released_by, NEW.domain_id) IS DISTINCT FROM 'Curadoria do acervo'
                OR NOT public.export_approval_holds(NEW.request_id)
                OR NOT EXISTS (SELECT 1 FROM content.export_decision d WHERE d.request_id = NEW.request_id AND d.decided_by = NEW.released_by) THEN
                RAISE EXCEPTION 'a finding is released by who approved the export, in their own name, while they curate the domain and the approval holds'
                    USING ERRCODE = 'CE007', CONSTRAINT = 'export_finding_by_who_approved', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
            END IF;

            NEW.released_at := pg_catalog.clock_timestamp();
            RETURN NEW;
        END IF;
    END IF;

    RAISE EXCEPTION 'a finding of an export is released once, never changes, and goes only with the emptying of its item'
        USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
END
$guard$;

CREATE FUNCTION public.refuse_export_release_without_event() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM public.custody_event e
        WHERE e.item_kind = 'export_request' AND e.item_id = NEW.request_id AND e.step = 'export_released' AND e.actor_person_id = NEW.released_by
            AND e.reference = 'achado=' || NEW.id || ';motivo=' || NEW.reason
            AND e.xmin = pg_catalog.pg_current_xact_id()::pg_catalog.xid AND e.occurred_at >= pg_catalog.transaction_timestamp()) THEN
        RAISE EXCEPTION 'a finding of an export is released only with its event, by its author, in the same transaction'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NULL;
END
$refuse$;

CREATE TRIGGER export_finding_is_released_once BEFORE UPDATE OR DELETE ON content.export_finding FOR EACH ROW EXECUTE FUNCTION public.guard_export_finding();
CREATE TRIGGER export_findings_are_never_emptied BEFORE TRUNCATE ON content.export_finding FOR EACH STATEMENT EXECUTE FUNCTION public.guard_export_finding();
CREATE CONSTRAINT TRIGGER export_release_needs_event AFTER UPDATE ON content.export_finding DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public.refuse_export_release_without_event();
ALTER TABLE content.export_finding ENABLE ALWAYS TRIGGER export_finding_is_released_once;
ALTER TABLE content.export_finding ENABLE ALWAYS TRIGGER export_findings_are_never_emptied;
ALTER TABLE content.export_finding ENABLE ALWAYS TRIGGER export_release_needs_event;

-- The chain learns the release of a finding, by who approved, with which one and why. The lists and the shapes are the ones of the 202612271400, and only grow.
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
         'language_service_restarted', 'language_service_not_restarted', 'date_shift_drawn', 'export_requested', 'export_approved', 'export_refused', 'export_request_read',
         'export_produced', 'export_blocked', 'export_released')),
    ADD CONSTRAINT custody_event_emptying_shape CHECK (
        (step IN ('recovery_tested', 'verify_chain', 'seal_recorded')
            OR step IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read')
            OR (reference IS NOT NULL)
                = (step IN ('item_emptied', 'item_emptying_refused', 'domain_label_rotated', 'key_loss_declared', 'owner_window_opened', 'owner_window_closed', 'restored',
                            'restore_rehearsed', 'domain_label_revoked', 'password_changed', 'configuration_approved', 'configuration_refused', 'configuration_in_force',
                            'configuration_not_applied', 'batch_sanitized', 'sanitization_rerun', 'item_resanitized',
                            'reversal_requested', 'reversal_request_refused', 'reversal_authorized', 'reversal_revealed', 'domain_granted', 'password_reset_issued',
                            'access_refused', 'custodian_declared', 'metrics_read', 'assignment_made', 'assignment_removed', 'assignment_refused',
                            'report_recorded', 'report_confirmed', 'report_rejected', 'taxonomy_change_declared', 'campaign_label_read', 'measurement_recorded', 'example_withheld',
                            'taxonomy_examples_checked', 'opinion_issued', 'export_requested', 'export_approved', 'export_refused', 'export_produced', 'export_blocked', 'export_released')
                    OR reason = 'batch_rejected'))
        AND (step NOT IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read')
            OR reference IS NULL OR (actor_person_id IS NOT NULL AND reference ~ '^concessao/[1-9][0-9]{0,17}$'))
        AND (step <> 'verify_chain' OR reference IS NULL OR reference ~ '^requested-by/[1-9][0-9]{0,17}$'
            OR (reference ~ '^(requested-by/[1-9][0-9]{0,17}/)?seal/(count-below|digest-differs)$' AND reason = 'verification_failed' AND corrects IS NULL))
        AND (reference IS NULL OR step IN ('owner_window_opened', 'owner_window_closed', 'restored', 'taxonomy_change_declared', 'export_requested', 'export_approved', 'export_refused',
                'export_produced', 'export_blocked', 'export_released') OR reference ~ '^[A-Za-z0-9._/-]{1,64}$')
        AND (step NOT IN ('owner_window_opened', 'owner_window_closed', 'restored') OR reference ~ '^[a-z0-9=;]{1,160}$')
        AND (step <> 'restore_rehearsed' OR reference ~ '^[a-z]+(\.[a-z]+)*$')
        AND (step NOT IN ('item_emptied', 'item_emptying_refused') OR item_kind = 'item_text')
        AND (step = 'item_emptied') = (reason IN ('removal_requested_by_subject', 'contract_requirement'))
        AND (step = 'item_emptying_refused') = (reason IN ('author_without_function', 'item_already_emptied'))
        AND (step <> 'item_emptied' OR actor_person_id IS NOT NULL)),
    ADD CONSTRAINT custody_event_export_request_shape CHECK (
        (step IN ('export_requested', 'export_approved', 'export_refused', 'export_request_read', 'export_produced', 'export_blocked', 'export_released')) = (item_kind = 'export_request')
        AND (item_kind <> 'export_request'
            OR (reason = 'administrative_act' AND corrects IS NULL AND (actor_person_id IS NULL) = (step IN ('export_produced', 'export_blocked'))
                AND (step = 'export_request_read'
                    OR coalesce(reference ~ (CASE
                        WHEN step IN ('export_produced', 'export_blocked') THEN '^producao=[1-9][0-9]{0,17};'
                            || CASE step WHEN 'export_produced' THEN 'conteudo=[0-9a-f]{64};selo=[1-9][0-9]{0,17}' ELSE 'conferencia=([2-9]|1[01])(;selo=[1-9][0-9]{0,17})?' END
                            || ';nucleo=[A-Za-z0-9.+_-]{1,64};sanitizacao=[0-9a-f]{64}$'
                        WHEN step = 'export_released' THEN '^achado=[1-9][0-9]{0,17};motivo=(protocol_number|amount|invented_example|other)$'
                        ELSE '^campanha=[1-9][0-9]{0,17};itens=[0-9]{1,9};fora=[0-9]{1,9};conjunto=[0-9a-f]{64}'
                            || CASE step WHEN 'export_requested' THEN '$' WHEN 'export_approved' THEN ';pediu=[1-9][0-9]{0,17};ate=[0-9]{8}T[0-9]{6}Z$'
                                ELSE ';pediu=[1-9][0-9]{0,17};motivo=(wrong_set|wrong_recipient|wrong_condition|other)$' END END), false)))));

-- The load of a restore, as the 202612271400 had it, with the findings among the tables it puts back.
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
                              'content.campaign', 'content.campaign_person', 'content.campaign_item', 'content.divergence', 'content.resolution', 'content.measurement', 'content.published_count', 'content.example_withheld', 'content.readiness_opinion', 'content.export_request', 'content.export_decision', 'content.export_run', 'content.export_finding') THEN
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
