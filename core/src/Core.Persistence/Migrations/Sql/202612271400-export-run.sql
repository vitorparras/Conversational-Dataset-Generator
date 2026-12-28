-- One production of an export: who asked for the export sends it to be produced, only while the approval holds, and one at a time for each request; a request may have several. The system conducts it and
-- closes it once, ready or stopped at one of the checks, with its event in the same transaction. A chain that broke closes nothing: the event of the verification is what tells it.
SELECT public.create_content_table('export_run',
    $columns$request_id bigint NOT NULL,
     asked_by bigint NOT NULL REFERENCES public.person (id),
     state text NOT NULL DEFAULT 'queued',
     started_at timestamptz NOT NULL,
     stopped_at integer,
     content_digest text,
     seal_sequence bigint,
     core_version text,
     sanitization_version text,
     ended_at timestamptz,
     CONSTRAINT export_run_of_request FOREIGN KEY (request_id, domain_id) REFERENCES content.export_request (id, domain_id),
     CONSTRAINT export_run_state_listed CHECK (state IN ('queued', 'checking', 'blocked', 'ready')),
     CONSTRAINT export_run_stop_listed CHECK (stopped_at BETWEEN 2 AND 11),
     CONSTRAINT export_run_content_form CHECK (content_digest ~ '^[0-9a-f]{64}$'),
     CONSTRAINT export_run_core_version_form CHECK (core_version ~ '^[A-Za-z0-9.+_-]{1,64}$'),
     CONSTRAINT export_run_sanitization_version_form CHECK (sanitization_version ~ '^[0-9a-f]{64}$'),
     CONSTRAINT export_run_whole CHECK (
         (state IN ('blocked', 'ready')) = (ended_at IS NOT NULL)
         AND (state = 'blocked') = (stopped_at IS NOT NULL)
         AND (state = 'ready') = (content_digest IS NOT NULL)
         AND (ended_at IS NOT NULL) = (core_version IS NOT NULL)
         AND (ended_at IS NOT NULL) = (sanitization_version IS NOT NULL)
         AND (state <> 'ready' OR seal_sequence IS NOT NULL)
         AND (ended_at IS NOT NULL OR seal_sequence IS NULL))$columns$);

CREATE UNIQUE INDEX export_run_open_once ON content.export_run (request_id) WHERE ended_at IS NULL;

-- The moments and the seal accepted are not the application's to write.
GRANT SELECT ON content.export_run TO app;
GRANT INSERT (domain_id, request_id, asked_by) ON content.export_run TO app;
GRANT UPDATE (state, stopped_at, content_digest, core_version, sanitization_version) ON content.export_run TO app;

CREATE POLICY export_run_only_for_the_curation ON content.export_run AS RESTRICTIVE FOR SELECT
    USING ((SELECT pg_catalog.current_setting('app.actor', true) LIKE 'system:_%'
        OR public.function_in(public.declared_person(), public.declared_domain()) IS NOT DISTINCT FROM 'Curadoria do acervo'));

-- The last seal a production of the request accepts, by how many events it counts: one that reaches the event of the approval, whatever the moment of either, and that left the control of the database, because
-- the system sent it out or a person confirmed keeping it. The seal a copy of the data records only for itself is neither; null when there is none.
CREATE FUNCTION public.export_accepted_seal(request bigint) RETURNS bigint
LANGUAGE sql
STABLE
RETURN (
    SELECT pg_catalog.max(s.item_id)
    FROM public.custody_event s
    WHERE s.item_kind = 'custody_chain' AND s.step = 'seal_recorded' AND s.item_id < s.sequence AND (s.actor_person_id IS NOT NULL OR s.reference = 'sent')
        AND s.item_id >= (SELECT min(a.sequence) FROM public.custody_event a WHERE a.item_kind = 'export_request' AND a.item_id = request AND a.step = 'export_approved'));

CREATE FUNCTION public.export_approval_holds(request bigint) RETURNS boolean
LANGUAGE sql
RETURN EXISTS (SELECT 1 FROM content.export_decision d WHERE d.request_id = request AND d.outcome = 'approved' AND d.valid_until > pg_catalog.clock_timestamp());

CREATE FUNCTION public.bound_export_run() RETURNS trigger
LANGUAGE plpgsql
AS $bound$
BEGIN
    -- A row of a domain other than the declared one, or with none declared, is the row policy's to refuse, with its own refusal.
    IF public.restore_window_is_open() OR public.declared_domain() IS NULL OR NEW.domain_id IS DISTINCT FROM public.declared_domain() THEN
        RETURN NEW;
    END IF;

    IF NEW.asked_by IS DISTINCT FROM public.declared_person() OR public.function_in(NEW.asked_by, NEW.domain_id) IS DISTINCT FROM 'Curadoria do acervo'
        OR NOT EXISTS (SELECT 1 FROM content.export_request r WHERE r.id = NEW.request_id AND r.requested_by = NEW.asked_by) THEN
        RAISE EXCEPTION 'an export is produced by who asked for it, in their own name and while they curate the domain'
            USING ERRCODE = 'CE007', CONSTRAINT = 'export_run_by_who_asked', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF NOT public.export_approval_holds(NEW.request_id) THEN
        RAISE EXCEPTION 'an export is produced only while its approval holds'
            USING ERRCODE = 'CE007', CONSTRAINT = 'export_run_approved', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    NEW.state := 'queued';
    NEW.started_at := pg_catalog.clock_timestamp();
    RETURN NEW;
END
$bound$;

CREATE FUNCTION public.advance_export_run() RETURNS trigger
LANGUAGE plpgsql
AS $advance$
DECLARE
    written CONSTANT text[] := ARRAY['state', 'stopped_at', 'content_digest', 'core_version', 'sanitization_version'];
BEGIN
    IF (pg_catalog.current_setting('app.actor', true) LIKE 'system:_%') IS NOT TRUE OR OLD.ended_at IS NOT NULL OR NEW.state = 'queued'
        OR pg_catalog.to_jsonb(NEW) - written IS DISTINCT FROM pg_catalog.to_jsonb(OLD) - written THEN
        RAISE EXCEPTION 'a production is conducted by the system and closes once'
            USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF NEW.state = 'checking' THEN
        RETURN NEW;
    END IF;

    NEW.ended_at := pg_catalog.clock_timestamp();
    -- The one that stopped for want of a seal names none, even if one arrives as it closes.
    NEW.seal_sequence := CASE WHEN NEW.stopped_at IS DISTINCT FROM 2 THEN public.export_accepted_seal(NEW.request_id) END;
    IF NEW.state = 'ready' AND NEW.seal_sequence IS NULL THEN
        RAISE EXCEPTION 'an export is produced only under a seal that reaches its approval'
            USING ERRCODE = 'CE007', CONSTRAINT = 'export_run_sealed', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF NEW.state = 'ready' AND NOT public.export_approval_holds(NEW.request_id) THEN
        RAISE EXCEPTION 'an export is produced only while its approval holds'
            USING ERRCODE = 'CE007', CONSTRAINT = 'export_run_approved', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$advance$;

CREATE FUNCTION public.refuse_export_run_removal() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    RAISE EXCEPTION 'a production of an export never goes'
        USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
END
$refuse$;

-- What the chain says of a production that closed: which one, the digest of its content or the check it stopped at, the seal accepted and the versions. The application records what it answers and the commit compares it.
CREATE FUNCTION public.export_run_reference(run content.export_run) RETURNS text
LANGUAGE sql
STABLE
RETURN 'producao=' || (run).id
    || CASE (run).state WHEN 'ready' THEN ';conteudo=' || (run).content_digest ELSE ';conferencia=' || (run).stopped_at END
    || coalesce(';selo=' || (run).seal_sequence, '') || ';nucleo=' || (run).core_version || ';sanitizacao=' || (run).sanitization_version;

CREATE FUNCTION public.refuse_export_run_without_event() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM public.custody_event e
        WHERE e.item_kind = 'export_request' AND e.item_id = NEW.request_id AND e.step = CASE NEW.state WHEN 'ready' THEN 'export_produced' ELSE 'export_blocked' END
            AND e.reference = public.export_run_reference(NEW)
            AND e.xmin = pg_catalog.pg_current_xact_id()::pg_catalog.xid AND e.occurred_at >= pg_catalog.transaction_timestamp()) THEN
        RAISE EXCEPTION 'a production of an export closes only with its event, in the same transaction'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NULL;
END
$refuse$;

CREATE TRIGGER export_run_is_of_who_asked BEFORE INSERT ON content.export_run FOR EACH ROW EXECUTE FUNCTION public.bound_export_run();
CREATE TRIGGER export_run_closes_once BEFORE UPDATE ON content.export_run FOR EACH ROW EXECUTE FUNCTION public.advance_export_run();
CREATE TRIGGER export_run_never_goes BEFORE DELETE ON content.export_run FOR EACH ROW EXECUTE FUNCTION public.refuse_export_run_removal();
CREATE TRIGGER export_runs_are_never_emptied BEFORE TRUNCATE ON content.export_run FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_export_run_removal();
CREATE CONSTRAINT TRIGGER export_run_needs_event AFTER UPDATE ON content.export_run DEFERRABLE INITIALLY DEFERRED FOR EACH ROW
    WHEN (NEW.ended_at IS NOT NULL) EXECUTE FUNCTION public.refuse_export_run_without_event();
ALTER TABLE content.export_run ENABLE ALWAYS TRIGGER export_run_is_of_who_asked;
ALTER TABLE content.export_run ENABLE ALWAYS TRIGGER export_run_closes_once;
ALTER TABLE content.export_run ENABLE ALWAYS TRIGGER export_run_never_goes;
ALTER TABLE content.export_run ENABLE ALWAYS TRIGGER export_runs_are_never_emptied;
ALTER TABLE content.export_run ENABLE ALWAYS TRIGGER export_run_needs_event;

-- The chain learns how a production ended, which only the system records, and the mark of a seal the system sent out, which a seal recorded before does not have. The lists and the shapes are the ones of the 202612271200, and only grow.
ALTER TABLE public.custody_event
    DROP CONSTRAINT custody_event_step_listed,
    DROP CONSTRAINT custody_event_emptying_shape,
    DROP CONSTRAINT custody_event_export_request_shape,
    DROP CONSTRAINT custody_event_seal_shape,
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
         'export_produced', 'export_blocked')),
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
                            'taxonomy_examples_checked', 'opinion_issued', 'export_requested', 'export_approved', 'export_refused', 'export_produced', 'export_blocked')
                    OR reason = 'batch_rejected'))
        AND (step NOT IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read')
            OR reference IS NULL OR (actor_person_id IS NOT NULL AND reference ~ '^concessao/[1-9][0-9]{0,17}$'))
        AND (step <> 'verify_chain' OR reference IS NULL OR reference ~ '^requested-by/[1-9][0-9]{0,17}$'
            OR (reference ~ '^(requested-by/[1-9][0-9]{0,17}/)?seal/(count-below|digest-differs)$' AND reason = 'verification_failed' AND corrects IS NULL))
        AND (reference IS NULL OR step IN ('owner_window_opened', 'owner_window_closed', 'restored', 'taxonomy_change_declared', 'export_requested', 'export_approved', 'export_refused',
                'export_produced', 'export_blocked') OR reference ~ '^[A-Za-z0-9._/-]{1,64}$')
        AND (step NOT IN ('owner_window_opened', 'owner_window_closed', 'restored') OR reference ~ '^[a-z0-9=;]{1,160}$')
        AND (step <> 'restore_rehearsed' OR reference ~ '^[a-z]+(\.[a-z]+)*$')
        AND (step NOT IN ('item_emptied', 'item_emptying_refused') OR item_kind = 'item_text')
        AND (step = 'item_emptied') = (reason IN ('removal_requested_by_subject', 'contract_requirement'))
        AND (step = 'item_emptying_refused') = (reason IN ('author_without_function', 'item_already_emptied'))
        AND (step <> 'item_emptied' OR actor_person_id IS NOT NULL)),
    ADD CONSTRAINT custody_event_seal_shape CHECK (
        step <> 'seal_recorded' OR (reason = 'administrative_act' AND corrects IS NULL AND (reference IS NULL OR (reference = 'sent' AND actor_system)))),
    ADD CONSTRAINT custody_event_export_request_shape CHECK (
        (step IN ('export_requested', 'export_approved', 'export_refused', 'export_request_read', 'export_produced', 'export_blocked')) = (item_kind = 'export_request')
        AND (item_kind <> 'export_request'
            OR (reason = 'administrative_act' AND corrects IS NULL AND (actor_person_id IS NULL) = (step IN ('export_produced', 'export_blocked'))
                AND (step = 'export_request_read'
                    OR coalesce(reference ~ (CASE
                        WHEN step IN ('export_produced', 'export_blocked') THEN '^producao=[1-9][0-9]{0,17};'
                            || CASE step WHEN 'export_produced' THEN 'conteudo=[0-9a-f]{64};selo=[1-9][0-9]{0,17}' ELSE 'conferencia=([2-9]|1[01])(;selo=[1-9][0-9]{0,17})?' END
                            || ';nucleo=[A-Za-z0-9.+_-]{1,64};sanitizacao=[0-9a-f]{64}$'
                        ELSE '^campanha=[1-9][0-9]{0,17};itens=[0-9]{1,9};fora=[0-9]{1,9};conjunto=[0-9a-f]{64}'
                            || CASE step WHEN 'export_requested' THEN '$' WHEN 'export_approved' THEN ';pediu=[1-9][0-9]{0,17};ate=[0-9]{8}T[0-9]{6}Z$'
                                ELSE ';pediu=[1-9][0-9]{0,17};motivo=(wrong_set|wrong_recipient|wrong_condition|other)$' END END), false)))));

-- The load of a restore, as the 202612271200 had it, with the productions among the tables it puts back.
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
                              'content.campaign', 'content.campaign_person', 'content.campaign_item', 'content.divergence', 'content.resolution', 'content.measurement', 'content.published_count', 'content.example_withheld', 'content.readiness_opinion', 'content.export_request', 'content.export_decision', 'content.export_run') THEN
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
