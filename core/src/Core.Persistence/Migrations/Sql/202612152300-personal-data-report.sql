-- The reports of personal data that was left in a text: who annotates marks a span of what they read and says the motive, from a closed list, and who curates the domain decides it once.
-- The row keeps the limits of the span, in code points, and the clearance of the text they were measured on, never a word of it: while that clearance is the one of the item, the limits
-- say the same words. Nothing of the item changes by the report, nor by its rejection.
SELECT public.create_content_table('personal_data_report',
    $columns$item_id bigint NOT NULL,
     span_start integer NOT NULL,
     span_end integer NOT NULL,
     span_unit text NOT NULL,
     clearance bigint NOT NULL,
     motive text NOT NULL,
     reported_by bigint NOT NULL REFERENCES public.person (id),
     reported_at timestamptz NOT NULL DEFAULT pg_catalog.clock_timestamp(),
     state text NOT NULL DEFAULT 'open',
     decided_by bigint REFERENCES public.person (id),
     decided_at timestamptz,
     CONSTRAINT personal_data_report_of_item FOREIGN KEY (item_id, domain_id) REFERENCES content.item_text (id, domain_id),
     CONSTRAINT personal_data_report_limits CHECK (span_unit = 'code-point' AND span_start >= 0 AND span_start < span_end),
     CONSTRAINT personal_data_report_motive_listed CHECK (motive IN ('name', 'place', 'context', 'contact', 'other')),
     CONSTRAINT personal_data_report_state_listed CHECK (state IN ('open', 'confirmed', 'rejected')),
     CONSTRAINT personal_data_report_decision_whole CHECK ((state = 'open') = (decided_by IS NULL) AND (state = 'open') = (decided_at IS NULL))$columns$);

-- The same report sent again while the first is open is the first.
CREATE UNIQUE INDEX personal_data_report_open_once ON content.personal_data_report (reported_by, item_id, span_start, span_end, clearance, motive) WHERE state = 'open';

-- The moments are not the application's to write, and neither is anything of the report after it was made, besides the decision.
GRANT SELECT ON content.personal_data_report TO app;
GRANT INSERT (domain_id, item_id, span_start, span_end, span_unit, clearance, motive, reported_by) ON content.personal_data_report TO app;
GRANT UPDATE (state, decided_by) ON content.personal_data_report TO app;

-- A report is reached by who made it, by who curates the domain, who decides it, and by a work of the system.
CREATE POLICY personal_data_report_of_another_unreachable ON content.personal_data_report AS RESTRICTIVE FOR SELECT
    USING (reported_by = (SELECT public.declared_person())
        OR (SELECT pg_catalog.current_setting('app.actor', true) LIKE 'system:_%'
            OR public.function_in(public.declared_person(), public.declared_domain()) IS NOT DISTINCT FROM 'Curadoria do acervo'));

-- Only who annotates in the domain reports, in their own name, and a report is born without a decision.
CREATE FUNCTION public.refuse_report_of_another() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    -- A row of a domain other than the declared one, or with none declared, is the row policy's to refuse, with its own refusal.
    IF public.restore_window_is_open() OR public.declared_domain() IS NULL OR NEW.domain_id IS DISTINCT FROM public.declared_domain() THEN
        RETURN NEW;
    END IF;

    IF NEW.state <> 'open' OR NEW.reported_by IS DISTINCT FROM public.declared_person()
        OR public.function_in(NEW.reported_by, NEW.domain_id) IS DISTINCT FROM 'Anotação' THEN
        RAISE EXCEPTION 'a report is made by who annotates in the domain, in their own name, and is born open'
            USING ERRCODE = 'CE007', CONSTRAINT = 'personal_data_report_by_who_annotates', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

-- A report is decided once, by who curates the domain and in their own name; nothing else of it changes, and it is never removed.
CREATE FUNCTION public.refuse_report_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF TG_OP = 'UPDATE' THEN
        IF OLD.state = 'open' AND NEW.state <> 'open'
            AND (NEW.id, NEW.domain_id, NEW.item_id, NEW.span_start, NEW.span_end, NEW.span_unit, NEW.clearance, NEW.motive, NEW.reported_by, NEW.reported_at)
                IS NOT DISTINCT FROM (OLD.id, OLD.domain_id, OLD.item_id, OLD.span_start, OLD.span_end, OLD.span_unit, OLD.clearance, OLD.motive, OLD.reported_by, OLD.reported_at) THEN
            IF NEW.decided_by IS DISTINCT FROM public.declared_person() OR public.function_in(NEW.decided_by, NEW.domain_id) IS DISTINCT FROM 'Curadoria do acervo' THEN
                RAISE EXCEPTION 'a report is decided by who curates the domain, in their own name'
                    USING ERRCODE = 'CE007', CONSTRAINT = 'personal_data_report_decided_by_the_curation', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
            END IF;

            NEW.decided_at := pg_catalog.clock_timestamp();
            RETURN NEW;
        END IF;
    END IF;

    RAISE EXCEPTION 'a report is decided once and never changes otherwise'
        USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
END
$refuse$;

-- A report and its decision are written only with their event, by their author, in the same transaction; checked at the commit, since the event names the row the insert numbered. The
-- load of a restore puts back rows whose events are already in the chain.
CREATE FUNCTION public.refuse_report_without_event() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
DECLARE
    author bigint := CASE TG_OP WHEN 'INSERT' THEN NEW.reported_by ELSE NEW.decided_by END;
    written text := CASE TG_OP WHEN 'INSERT' THEN 'report_recorded' ELSE 'report_' || NEW.state END;
BEGIN
    IF public.restore_window_is_open() THEN
        RETURN NULL;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM public.custody_event e
        WHERE e.item_kind = 'report' AND e.item_id = NEW.id AND e.step = written AND e.actor_person_id = author AND e.reference = 'item/' || NEW.item_id
            AND e.xmin = pg_catalog.pg_current_xact_id()::pg_catalog.xid AND e.occurred_at >= pg_catalog.transaction_timestamp()) THEN
        RAISE EXCEPTION 'a report and its decision are written only with their event, by their author, in the same transaction'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NULL;
END
$refuse$;

CREATE TRIGGER personal_data_report_is_of_who_annotates BEFORE INSERT ON content.personal_data_report FOR EACH ROW EXECUTE FUNCTION public.refuse_report_of_another();
CREATE TRIGGER personal_data_report_is_decided_once BEFORE UPDATE OR DELETE ON content.personal_data_report FOR EACH ROW EXECUTE FUNCTION public.refuse_report_change();
CREATE TRIGGER personal_data_report_is_never_truncated BEFORE TRUNCATE ON content.personal_data_report FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_report_change();
CREATE CONSTRAINT TRIGGER personal_data_report_needs_event AFTER INSERT OR UPDATE ON content.personal_data_report DEFERRABLE INITIALLY DEFERRED
    FOR EACH ROW EXECUTE FUNCTION public.refuse_report_without_event();
ALTER TABLE content.personal_data_report ENABLE ALWAYS TRIGGER personal_data_report_is_of_who_annotates;
ALTER TABLE content.personal_data_report ENABLE ALWAYS TRIGGER personal_data_report_is_decided_once;
ALTER TABLE content.personal_data_report ENABLE ALWAYS TRIGGER personal_data_report_is_never_truncated;
ALTER TABLE content.personal_data_report ENABLE ALWAYS TRIGGER personal_data_report_needs_event;

-- The chain learns the report: recorded, confirmed and rejected, always by a person, about the report, with the reason of an act and the item as the reference. Only the lists grow, from
-- the 202612141700 (kinds), the 202612152200 (steps) and the 202612151000 (references); every kind, step and clause they fix stays.
ALTER TABLE public.custody_event
    DROP CONSTRAINT custody_event_item_kind_listed,
    DROP CONSTRAINT custody_event_step_listed,
    DROP CONSTRAINT custody_event_emptying_shape,
    ADD CONSTRAINT custody_event_item_kind_listed CHECK (item_kind IN
        ('person', 'item_text', 'reversal_map', 'custody_chain', 'content_epoch', 'domain', 'sign_in_attempt', 'master_key', 'ingestion_batch', 'configuration_change',
         'sanitization_rerun', 'reversal_request', 'reversal_authorization', 'reversal_revelation', 'domain_grant', 'custodian', 'annotation', 'report')),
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
         'report_recorded', 'report_confirmed', 'report_rejected')),
    ADD CONSTRAINT custody_event_emptying_shape CHECK (
        (step IN ('recovery_tested', 'verify_chain')
            OR step IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read')
            OR (reference IS NOT NULL)
                = (step IN ('item_emptied', 'item_emptying_refused', 'domain_label_rotated', 'key_loss_declared', 'owner_window_opened', 'owner_window_closed', 'restored',
                            'restore_rehearsed', 'domain_label_revoked', 'password_changed', 'configuration_approved', 'configuration_refused', 'configuration_in_force',
                            'configuration_not_applied', 'batch_sanitized', 'sanitization_rerun', 'item_resanitized',
                            'reversal_requested', 'reversal_request_refused', 'reversal_authorized', 'reversal_revealed', 'domain_granted', 'password_reset_issued',
                            'access_refused', 'custodian_declared', 'metrics_read', 'assignment_made', 'assignment_removed', 'assignment_refused',
                            'report_recorded', 'report_confirmed', 'report_rejected')
                    OR reason = 'batch_rejected'))
        AND (step NOT IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read')
            OR reference IS NULL OR (actor_person_id IS NOT NULL AND reference ~ '^concessao/[1-9][0-9]{0,17}$'))
        AND (step <> 'verify_chain' OR reference IS NULL OR reference ~ '^requested-by/[1-9][0-9]{0,17}$'
            OR (reference ~ '^(requested-by/[1-9][0-9]{0,17}/)?seal/(count-below|digest-differs)$' AND reason = 'verification_failed' AND corrects IS NULL))
        AND (reference IS NULL OR step IN ('owner_window_opened', 'owner_window_closed', 'restored') OR reference ~ '^[A-Za-z0-9._/-]{1,64}$')
        AND (step NOT IN ('owner_window_opened', 'owner_window_closed', 'restored') OR reference ~ '^[a-z0-9=;]{1,160}$')
        AND (step <> 'restore_rehearsed' OR reference ~ '^[a-z]+(\.[a-z]+)*$')
        AND (step NOT IN ('item_emptied', 'item_emptying_refused') OR item_kind = 'item_text')
        AND (step = 'item_emptied') = (reason IN ('removal_requested_by_subject', 'contract_requirement'))
        AND (step = 'item_emptying_refused') = (reason IN ('author_without_function', 'item_already_emptied'))
        AND (step <> 'item_emptied' OR actor_person_id IS NOT NULL)),
    ADD CONSTRAINT custody_event_report_shape CHECK (
        (step IN ('report_recorded', 'report_confirmed', 'report_rejected')) = (item_kind = 'report')
        AND (item_kind <> 'report'
            OR (reason = 'administrative_act' AND actor_person_id IS NOT NULL AND corrects IS NULL AND reference ~ '^item/[1-9][0-9]{0,17}$')));

-- Where the item of an event lives, as the 202612141700 had it, with the report.
CREATE OR REPLACE FUNCTION public.event_item_sources() RETURNS TABLE (kind text, relation text, key_column text, domain_column text, probed boolean)
LANGUAGE sql
IMMUTABLE
PARALLEL SAFE
AS $sources$
    VALUES ('domain', 'public.domain', 'id', 'id', false),
           ('domain_grant', 'public.domain_grant', 'id', 'domain_id', false),
           ('item_text', 'content.item_listing', 'item_id', 'domain_id', true),
           ('ingestion_batch', 'content.ingestion_batch', 'id', 'domain_id', true),
           ('sanitization_rerun', 'content.sanitization_rerun', 'id', 'domain_id', true),
           ('reversal_request', 'content.reversal_request', 'id', 'domain_id', true),
           ('reversal_authorization', 'content.reversal_authorization', 'id', 'domain_id', true),
           ('reversal_revelation', 'content.reversal_revelation', 'id', 'domain_id', true),
           ('annotation', 'content.annotation', 'id', 'domain_id', true),
           ('report', 'content.personal_data_report', 'id', 'domain_id', true)
$sources$;

-- The load of a restore, as the 202612152100 had it, with the reports among the tables it puts back.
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
                              'content.glossary_entry', 'content.personal_data_report') THEN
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
