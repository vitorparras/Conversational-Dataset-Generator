-- The delivery of an export: who asked for it takes, once for each request and while the approval holds, the files of its last production, with a mark that is only of this copy. The row is written before
-- the files leave, in one transaction with its event, which says the number of the delivery and never who receives it: that stays sealed in the request.

-- A delivery names its production in the same domain, and a foreign key needs the pair to be unique.
ALTER TABLE content.export_run ADD CONSTRAINT export_run_id_domain UNIQUE (id, domain_id);

SELECT public.create_content_table('export_delivery',
    $columns$request_id bigint NOT NULL,
     run_id bigint NOT NULL,
     delivered_by bigint NOT NULL REFERENCES public.person (id),
     mark text NOT NULL,
     condition text NOT NULL,
     content_digest text NOT NULL,
     archive_digest text NOT NULL,
     delivered_at timestamptz NOT NULL,
     CONSTRAINT export_delivery_of_request FOREIGN KEY (request_id, domain_id) REFERENCES content.export_request (id, domain_id),
     CONSTRAINT export_delivery_of_run FOREIGN KEY (run_id, domain_id) REFERENCES content.export_run (id, domain_id),
     CONSTRAINT export_delivery_once UNIQUE (request_id),
     CONSTRAINT export_delivery_mark_once UNIQUE (mark),
     CONSTRAINT export_delivery_mark_form CHECK (mark ~ '^[BCDFGHJKLMNPQRSTVWXZ]{12}$'),
     CONSTRAINT export_delivery_condition_form CHECK (condition ~ '^[a-z][a-z0-9_]{0,62}$'),
     CONSTRAINT export_delivery_content_form CHECK (content_digest ~ '^[0-9a-f]{64}$'),
     CONSTRAINT export_delivery_archive_form CHECK (archive_digest ~ '^[0-9a-f]{64}$')$columns$);

-- The moment is not the application's to write.
GRANT SELECT ON content.export_delivery TO app;
GRANT INSERT (domain_id, request_id, run_id, delivered_by, mark, condition, content_digest, archive_digest) ON content.export_delivery TO app;

CREATE POLICY export_delivery_only_for_the_curation ON content.export_delivery AS RESTRICTIVE FOR SELECT
    USING ((SELECT pg_catalog.current_setting('app.actor', true) LIKE 'system:_%'
        OR public.function_in(public.declared_person(), public.declared_domain()) IS NOT DISTINCT FROM 'Curadoria do acervo'));

CREATE FUNCTION public.bound_export_delivery() RETURNS trigger
LANGUAGE plpgsql
AS $bound$
BEGIN
    -- A row of a domain other than the declared one, or with none declared, is the row policy's to refuse, with its own refusal.
    IF public.restore_window_is_open() OR public.declared_domain() IS NULL OR NEW.domain_id IS DISTINCT FROM public.declared_domain() THEN
        RETURN NEW;
    END IF;

    IF public.export_tampering_pending(NEW.domain_id) THEN
        RAISE EXCEPTION 'tampering was recorded and the domain has not decided to export again'
            USING ERRCODE = 'CE002', CONSTRAINT = 'export_delivery_tampering_decided', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF NEW.delivered_by IS DISTINCT FROM public.declared_person() OR public.function_in(NEW.delivered_by, NEW.domain_id) IS DISTINCT FROM 'Curadoria do acervo'
        OR NOT EXISTS (SELECT 1 FROM content.export_request r WHERE r.id = NEW.request_id AND r.requested_by = NEW.delivered_by) THEN
        RAISE EXCEPTION 'an export is delivered to who asked for it, in their own name and while they curate the domain'
            USING ERRCODE = 'CE007', CONSTRAINT = 'export_delivery_by_who_asked', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF NOT public.export_approval_holds(NEW.request_id) THEN
        RAISE EXCEPTION 'an export is delivered only while its approval holds'
            USING ERRCODE = 'CE007', CONSTRAINT = 'export_delivery_approved', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM content.export_run u
        WHERE u.id = NEW.run_id AND u.request_id = NEW.request_id AND u.state = 'ready' AND u.content_digest = NEW.content_digest
            AND NOT EXISTS (SELECT 1 FROM content.export_run later WHERE later.request_id = u.request_id AND later.id > u.id)) THEN
        RAISE EXCEPTION 'an export is delivered with the content of its last production, which has to be ready'
            USING ERRCODE = 'CE007', CONSTRAINT = 'export_delivery_as_produced', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    NEW.delivered_at := pg_catalog.clock_timestamp();
    RETURN NEW;
END
$bound$;

CREATE FUNCTION public.refuse_export_delivery_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    RAISE EXCEPTION 'a delivery of an export never changes and never goes'
        USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
END
$refuse$;

-- What the chain says of a delivery: the application records what it answers and the commit compares it.
CREATE FUNCTION public.export_delivery_reference(delivery content.export_delivery) RETURNS text
LANGUAGE sql
STABLE
RETURN 'entrega=' || (delivery).id || ';producao=' || (delivery).run_id || ';marca=' || (delivery).mark || ';conteudo=' || (delivery).content_digest
    || ';arquivo=' || (delivery).archive_digest || ';condicao=' || (delivery).condition;

CREATE FUNCTION public.refuse_export_delivery_without_event() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF NOT public.restore_window_is_open() AND NOT EXISTS (
        SELECT 1 FROM public.custody_event e
        WHERE e.item_kind = 'export_request' AND e.item_id = NEW.request_id AND e.step = 'export_delivered' AND e.actor_person_id = NEW.delivered_by
            AND e.reference = public.export_delivery_reference(NEW)
            AND e.xmin = pg_catalog.pg_current_xact_id()::pg_catalog.xid AND e.occurred_at >= pg_catalog.transaction_timestamp()) THEN
        RAISE EXCEPTION 'an export is delivered only with its event, by its author, in the same transaction'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NULL;
END
$refuse$;

CREATE TRIGGER export_delivery_is_of_who_asked BEFORE INSERT ON content.export_delivery FOR EACH ROW EXECUTE FUNCTION public.bound_export_delivery();
CREATE TRIGGER export_delivery_never_changes BEFORE UPDATE OR DELETE ON content.export_delivery FOR EACH ROW EXECUTE FUNCTION public.refuse_export_delivery_change();
CREATE TRIGGER export_deliveries_are_never_emptied BEFORE TRUNCATE ON content.export_delivery FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_export_delivery_change();
CREATE CONSTRAINT TRIGGER export_delivery_needs_event AFTER INSERT ON content.export_delivery DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public.refuse_export_delivery_without_event();
ALTER TABLE content.export_delivery ENABLE ALWAYS TRIGGER export_delivery_is_of_who_asked;
ALTER TABLE content.export_delivery ENABLE ALWAYS TRIGGER export_delivery_never_changes;
ALTER TABLE content.export_delivery ENABLE ALWAYS TRIGGER export_deliveries_are_never_emptied;
ALTER TABLE content.export_delivery ENABLE ALWAYS TRIGGER export_delivery_needs_event;

-- The chain learns the delivery. The lists are the ones of the 202612282000 and the shape the one of the 202612281500, and only grow.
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
         'export_produced', 'export_blocked', 'export_released', 'tampering_recorded', 'tampering_decided', 'export_delivered')),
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
                            'taxonomy_examples_checked', 'opinion_issued', 'export_requested', 'export_approved', 'export_refused', 'export_produced', 'export_blocked', 'export_released',
                            'tampering_recorded', 'tampering_decided', 'export_delivered')
                    OR reason = 'batch_rejected'))
        AND (step NOT IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read')
            OR reference IS NULL OR (actor_person_id IS NOT NULL AND reference ~ '^concessao/[1-9][0-9]{0,17}$'))
        AND (step <> 'verify_chain' OR reference IS NULL OR reference ~ '^requested-by/[1-9][0-9]{0,17}$'
            OR (reference ~ '^(requested-by/[1-9][0-9]{0,17}/)?seal/(count-below|digest-differs)$' AND reason = 'verification_failed' AND corrects IS NULL))
        AND (reference IS NULL OR step IN ('owner_window_opened', 'owner_window_closed', 'restored', 'taxonomy_change_declared', 'export_requested', 'export_approved', 'export_refused',
                'export_produced', 'export_blocked', 'export_released', 'export_delivered') OR reference ~ '^[A-Za-z0-9._/-]{1,64}$')
        AND (step NOT IN ('owner_window_opened', 'owner_window_closed', 'restored') OR reference ~ '^[a-z0-9=;]{1,160}$')
        AND (step <> 'restore_rehearsed' OR reference ~ '^[a-z]+(\.[a-z]+)*$')
        AND (step NOT IN ('item_emptied', 'item_emptying_refused') OR item_kind = 'item_text')
        AND (step = 'item_emptied') = (reason IN ('removal_requested_by_subject', 'contract_requirement'))
        AND (step = 'item_emptying_refused') = (reason IN ('author_without_function', 'item_already_emptied'))
        AND (step <> 'item_emptied' OR actor_person_id IS NOT NULL)),
    ADD CONSTRAINT custody_event_export_request_shape CHECK (
        (step IN ('export_requested', 'export_approved', 'export_refused', 'export_request_read', 'export_produced', 'export_blocked', 'export_released', 'export_delivered')) = (item_kind = 'export_request')
        AND (item_kind <> 'export_request'
            OR (reason = 'administrative_act' AND corrects IS NULL AND (actor_person_id IS NULL) = (step IN ('export_produced', 'export_blocked'))
                AND (step = 'export_request_read'
                    OR coalesce(reference ~ (CASE
                        WHEN step IN ('export_produced', 'export_blocked') THEN '^producao=[1-9][0-9]{0,17};'
                            || CASE step WHEN 'export_produced' THEN 'conteudo=[0-9a-f]{64};selo=[1-9][0-9]{0,17}' ELSE 'conferencia=([2-9]|1[01])(;selo=[1-9][0-9]{0,17})?' END
                            || ';nucleo=[A-Za-z0-9.+_-]{1,64};sanitizacao=[0-9a-f]{64}$'
                        WHEN step = 'export_released' THEN '^achado=[1-9][0-9]{0,17};motivo=(protocol_number|amount|invented_example|other)$'
                        WHEN step = 'export_delivered' THEN '^entrega=[1-9][0-9]{0,17};producao=[1-9][0-9]{0,17};marca=[BCDFGHJKLMNPQRSTVWXZ]{12};conteudo=[0-9a-f]{64}'
                            || ';arquivo=[0-9a-f]{64};condicao=[a-z][a-z0-9_]{0,62}$'
                        ELSE '^campanha=[1-9][0-9]{0,17};itens=[0-9]{1,9};fora=[0-9]{1,9};conjunto=[0-9a-f]{64}'
                            || CASE step WHEN 'export_requested' THEN '$' WHEN 'export_approved' THEN ';pediu=[1-9][0-9]{0,17};ate=[0-9]{8}T[0-9]{6}Z$'
                                ELSE ';pediu=[1-9][0-9]{0,17};motivo=(wrong_set|wrong_recipient|wrong_condition|other)$' END END), false)))));

-- The load of a restore, as the 202612281500 had it, with the deliveries among the tables it puts back.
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
                              'content.campaign', 'content.campaign_person', 'content.campaign_item', 'content.divergence', 'content.resolution', 'content.measurement', 'content.published_count', 'content.example_withheld', 'content.readiness_opinion', 'content.export_request', 'content.export_decision', 'content.export_run', 'content.export_finding', 'content.export_delivery') THEN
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

-- The restore confers the delivery too: the function is the one of the restore-export-confer step, and only grows.
CREATE OR REPLACE FUNCTION public.restore_export_unconferred() RETURNS text LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $confer$
DECLARE
    declared integer;
    told bigint[] := '{}';
    refused text;
    previous_actor text := pg_catalog.current_setting('app.actor', true);
    previous_domain text := pg_catalog.current_setting('app.domain', true);
BEGIN
    PERFORM public.restore_require_open();
    PERFORM pg_catalog.set_config('app.actor', 'system:copy', true);
    FOR declared IN SELECT d.id FROM public.domain d ORDER BY d.id LOOP
        PERFORM pg_catalog.set_config('app.domain', declared::text, true);
        WITH asked AS (
            SELECT r.id, r.requested_by, 'campanha=' || r.campaign_id || ';itens=' || substring(r.counts FROM '"items":([0-9]+)') || ';fora='
                || (SELECT coalesce(sum(n[1]::numeric), 0) FROM regexp_matches(substring(r.counts FROM '"leftOut":\{([^}]*)\}'), '":([0-9]+)', 'g') n)
                || ';conjunto=' || r.selection_digest AS reference
            FROM content.export_request r
        ), kept (place, table_name, request_id, step, person, reference) AS (
            SELECT 1, 'content.export_request', a.id, 'export_requested', a.requested_by, a.reference FROM asked a
            UNION ALL SELECT 2, 'content.export_decision', d.request_id, 'export_' || d.outcome, d.decided_by, public.export_decision_reference(d) FROM content.export_decision d
            UNION ALL SELECT 3, 'content.export_run', u.request_id, 'export_requested', u.asked_by, a.reference FROM content.export_run u JOIN asked a ON a.id = u.request_id
            UNION ALL SELECT 3, 'content.export_run', u.request_id, CASE u.state WHEN 'ready' THEN 'export_produced' ELSE 'export_blocked' END, NULL, public.export_run_reference(u)
                FROM content.export_run u WHERE u.ended_at IS NOT NULL
            UNION ALL SELECT 4, 'content.export_finding', f.request_id, 'export_released', f.released_by, 'achado=' || f.id || ';motivo=' || f.reason
                FROM content.export_finding f WHERE f.released_by IS NOT NULL
            UNION ALL SELECT 5, 'content.export_delivery', v.request_id, 'export_delivered', v.delivered_by, public.export_delivery_reference(v) FROM content.export_delivery v
        )
        SELECT (array_agg(k.table_name ORDER BY k.place) FILTER (WHERE e.sequence IS NULL))[1], told || coalesce(array_agg(e.sequence) FILTER (WHERE e.sequence IS NOT NULL), '{}')
        INTO refused, told
        FROM kept k LEFT JOIN public.custody_event e ON e.item_kind = 'export_request' AND e.item_id = k.request_id AND e.step = k.step
            AND e.actor_person_id IS NOT DISTINCT FROM k.person AND e.reference = k.reference;
        EXIT WHEN refused IS NOT NULL;

        -- What was found in an item goes with its emptying, and the event of its release stays.
        told := told || ARRAY(
            SELECT e.sequence FROM public.custody_event e JOIN content.export_request r ON r.id = e.item_id
            WHERE e.item_kind = 'export_request' AND e.step = 'export_released'
                AND NOT EXISTS (SELECT 1 FROM content.export_finding f WHERE e.reference LIKE 'achado=' || f.id || ';%')
                AND EXISTS (SELECT 1 FROM content.campaign_item i JOIN public.custody_event x ON x.item_kind = 'item_text' AND x.item_id = i.item_id AND x.step = 'item_emptied'
                    WHERE i.campaign_id = r.campaign_id AND x.sequence > e.sequence));
    END LOOP;

    IF refused IS NULL THEN
        SELECT CASE e.step WHEN 'export_requested' THEN 'content.export_request' WHEN 'export_released' THEN 'content.export_finding'
            WHEN 'export_approved' THEN 'content.export_decision' WHEN 'export_refused' THEN 'content.export_decision'
            WHEN 'export_delivered' THEN 'content.export_delivery' ELSE 'content.export_run' END
        INTO refused FROM public.custody_event e
        WHERE e.item_kind = 'export_request' AND e.step IN ('export_requested', 'export_approved', 'export_refused', 'export_produced', 'export_blocked', 'export_released', 'export_delivered')
            AND e.sequence <> ALL (told)
        ORDER BY e.sequence LIMIT 1;
    END IF;

    PERFORM pg_catalog.set_config('app.actor', coalesce(previous_actor, ''), true);
    PERFORM pg_catalog.set_config('app.domain', coalesce(previous_domain, ''), true);
    RETURN refused;
END
$confer$;
