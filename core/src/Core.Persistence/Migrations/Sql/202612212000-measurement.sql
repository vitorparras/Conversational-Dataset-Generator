-- The measurement of a campaign, kept with the base it was made over: how the replicated messages counted, the places of the rounding, the readings left out, every result, the digest of the
-- readings and the counts the next one is weighed against. What the campaign declared is in its own row, which never changes, so it is not repeated here. The results hold codes and numbers.
SELECT public.create_content_table('measurement',
    $columns$campaign_id bigint NOT NULL,
     replicated text NOT NULL,
     decimal_places integer NOT NULL,
     later_readings integer NOT NULL,
     span_readings integer NOT NULL,
     results text NOT NULL,
     base_digest text NOT NULL,
     parts integer[] NOT NULL,
     measured_by bigint NOT NULL REFERENCES public.person (id),
     measured_at timestamptz NOT NULL DEFAULT pg_catalog.clock_timestamp(),
     CONSTRAINT measurement_id_domain UNIQUE (id, domain_id),
     CONSTRAINT measurement_of_campaign FOREIGN KEY (campaign_id, domain_id) REFERENCES content.campaign (id, domain_id),
     CONSTRAINT measurement_replicated_listed CHECK (replicated IN ('once', 'every')),
     CONSTRAINT measurement_counts CHECK (decimal_places BETWEEN 0 AND 12 AND later_readings >= 0 AND span_readings >= 0),
     CONSTRAINT measurement_results_form CHECK (results ~ '^\{[][{}A-Za-z0-9_.,:"-]*\}$'),
     CONSTRAINT measurement_digest_form CHECK (base_digest ~ '^[0-9a-f]{64}$'),
     CONSTRAINT measurement_parts CHECK (pg_catalog.cardinality(parts) > 0 AND 0 <= ALL (parts) AND pg_catalog.array_position(parts, NULL) IS NULL)$columns$);

CREATE INDEX measurement_by_campaign ON content.measurement (campaign_id, id);

-- The moment is not the application's to write.
GRANT SELECT ON content.measurement TO app;
GRANT INSERT (domain_id, campaign_id, replicated, decimal_places, later_readings, span_readings, results, base_digest, parts, measured_by) ON content.measurement TO app;

-- What a measurement says of who annotates, by code, reaches only who evaluates and the work of the system.
CREATE POLICY measurement_only_for_the_evaluation ON content.measurement AS RESTRICTIVE FOR SELECT
    USING ((SELECT pg_catalog.current_setting('app.actor', true) LIKE 'system:_%'
        OR public.function_in(public.declared_person(), public.declared_domain()) IS NOT DISTINCT FROM 'Avaliação'));

-- A measurement is kept by who evaluates the domain, in their own name.
CREATE FUNCTION public.refuse_measurement_of_another() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    -- A row of a domain other than the declared one, or with none declared, is the row policy's to refuse, with its own refusal.
    IF public.restore_window_is_open() OR public.declared_domain() IS NULL OR NEW.domain_id IS DISTINCT FROM public.declared_domain() THEN
        RETURN NEW;
    END IF;

    IF NEW.measured_by IS DISTINCT FROM public.declared_person() OR public.function_in(NEW.measured_by, NEW.domain_id) IS DISTINCT FROM 'Avaliação' THEN
        RAISE EXCEPTION 'a measurement is kept by who evaluates the domain, in their own name'
            USING ERRCODE = 'CE007', CONSTRAINT = 'measurement_by_the_evaluation', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

CREATE FUNCTION public.refuse_measurement_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    RAISE EXCEPTION 'a measurement is written once and never changes'
        USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
END
$refuse$;

-- It is written only with its event, by its author, in the same transaction; checked at the commit, since the event names the row the insert numbered.
CREATE FUNCTION public.refuse_measurement_without_event() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF public.restore_window_is_open() THEN
        RETURN NULL;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM public.custody_event e
        WHERE e.item_kind = 'measurement' AND e.item_id = NEW.id AND e.step = 'measurement_recorded' AND e.actor_person_id = NEW.measured_by
            AND e.xmin = pg_catalog.pg_current_xact_id()::pg_catalog.xid AND e.occurred_at >= pg_catalog.transaction_timestamp()) THEN
        RAISE EXCEPTION 'a measurement is written only with the event, by its author, in the same transaction'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NULL;
END
$refuse$;

CREATE TRIGGER measurement_is_of_the_evaluation BEFORE INSERT ON content.measurement FOR EACH ROW EXECUTE FUNCTION public.refuse_measurement_of_another();
CREATE TRIGGER measurement_never_changes BEFORE UPDATE OR DELETE ON content.measurement FOR EACH ROW EXECUTE FUNCTION public.refuse_measurement_change();
CREATE TRIGGER measurement_is_never_truncated BEFORE TRUNCATE ON content.measurement FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_measurement_change();
CREATE CONSTRAINT TRIGGER measurement_needs_event AFTER INSERT ON content.measurement DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public.refuse_measurement_without_event();
ALTER TABLE content.measurement ENABLE ALWAYS TRIGGER measurement_is_of_the_evaluation;
ALTER TABLE content.measurement ENABLE ALWAYS TRIGGER measurement_never_changes;
ALTER TABLE content.measurement ENABLE ALWAYS TRIGGER measurement_is_never_truncated;
ALTER TABLE content.measurement ENABLE ALWAYS TRIGGER measurement_needs_event;

-- The chain learns the measurement: by the person who measured, about it, naming only their grant, and the reading of the counts may name a campaign, as it named a batch. The rest only grows, from the 202612211500 (steps, and the steps that carry a reference) and the 202612211400 (kinds of item).
ALTER TABLE public.custody_event
    DROP CONSTRAINT custody_event_item_kind_listed,
    DROP CONSTRAINT custody_event_step_listed,
    DROP CONSTRAINT custody_event_emptying_shape,
    DROP CONSTRAINT custody_event_metrics_read_shape,
    ADD CONSTRAINT custody_event_item_kind_listed CHECK (item_kind IN
        ('person', 'item_text', 'reversal_map', 'custody_chain', 'content_epoch', 'domain', 'sign_in_attempt', 'master_key', 'ingestion_batch', 'configuration_change',
         'sanitization_rerun', 'reversal_request', 'reversal_authorization', 'reversal_revelation', 'domain_grant', 'custodian', 'annotation', 'report', 'campaign', 'divergence', 'measurement')),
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
         'campaign_redistributed', 'campaign_label_read', 'measurement_recorded')),
    ADD CONSTRAINT custody_event_emptying_shape CHECK (
        (step IN ('recovery_tested', 'verify_chain')
            OR step IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read')
            OR (reference IS NOT NULL)
                = (step IN ('item_emptied', 'item_emptying_refused', 'domain_label_rotated', 'key_loss_declared', 'owner_window_opened', 'owner_window_closed', 'restored',
                            'restore_rehearsed', 'domain_label_revoked', 'password_changed', 'configuration_approved', 'configuration_refused', 'configuration_in_force',
                            'configuration_not_applied', 'batch_sanitized', 'sanitization_rerun', 'item_resanitized',
                            'reversal_requested', 'reversal_request_refused', 'reversal_authorized', 'reversal_revealed', 'domain_granted', 'password_reset_issued',
                            'access_refused', 'custodian_declared', 'metrics_read', 'assignment_made', 'assignment_removed', 'assignment_refused',
                            'report_recorded', 'report_confirmed', 'report_rejected', 'taxonomy_change_declared', 'campaign_label_read', 'measurement_recorded')
                    OR reason = 'batch_rejected'))
        AND (step NOT IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read')
            OR reference IS NULL OR (actor_person_id IS NOT NULL AND reference ~ '^concessao/[1-9][0-9]{0,17}$'))
        AND (step <> 'verify_chain' OR reference IS NULL OR reference ~ '^requested-by/[1-9][0-9]{0,17}$'
            OR (reference ~ '^(requested-by/[1-9][0-9]{0,17}/)?seal/(count-below|digest-differs)$' AND reason = 'verification_failed' AND corrects IS NULL))
        AND (reference IS NULL OR step IN ('owner_window_opened', 'owner_window_closed', 'restored', 'taxonomy_change_declared') OR reference ~ '^[A-Za-z0-9._/-]{1,64}$')
        AND (step NOT IN ('owner_window_opened', 'owner_window_closed', 'restored') OR reference ~ '^[a-z0-9=;]{1,160}$')
        AND (step <> 'restore_rehearsed' OR reference ~ '^[a-z]+(\.[a-z]+)*$')
        AND (step NOT IN ('item_emptied', 'item_emptying_refused') OR item_kind = 'item_text')
        AND (step = 'item_emptied') = (reason IN ('removal_requested_by_subject', 'contract_requirement'))
        AND (step = 'item_emptying_refused') = (reason IN ('author_without_function', 'item_already_emptied'))
        AND (step <> 'item_emptied' OR actor_person_id IS NOT NULL)),
    ADD CONSTRAINT custody_event_metrics_read_shape CHECK (
        (step = 'metrics_read') = (reason = 'counts_read')
        AND (step <> 'metrics_read'
            OR (item_kind = 'domain' AND actor_person_id IS NOT NULL AND corrects IS NULL
                AND coalesce(reference ~ '^concessao/[1-9][0-9]{0,17}(/(lote|campanha)/[1-9][0-9]{0,17})?$', false)))),
    ADD CONSTRAINT custody_event_measurement_shape CHECK (
        (step = 'measurement_recorded') = (item_kind = 'measurement')
        AND (item_kind <> 'measurement'
            OR (reason = 'administrative_act' AND actor_person_id IS NOT NULL AND corrects IS NULL AND coalesce(reference ~ '^concessao/[1-9][0-9]{0,17}$', false))));

-- Where the item of an event lives, as the 202612211400 had it, with the measurement.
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
           ('report', 'content.personal_data_report', 'id', 'domain_id', true),
           ('campaign', 'content.campaign', 'id', 'domain_id', true),
           ('divergence', 'content.divergence', 'id', 'domain_id', true),
           ('measurement', 'content.measurement', 'id', 'domain_id', true)
$sources$;

-- The grant an event names is of its person and in force in its domain, as the 202612140500 had it, with the measurement and the campaign read.
CREATE OR REPLACE FUNCTION public.custody_event_read_under_grant() RETURNS trigger
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog
AS $grant$
BEGIN
    IF NEW.actor_person_id IS NOT NULL
        AND NEW.step IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read', 'metrics_read', 'measurement_recorded')
        AND (NEW.reference IS NULL OR NEW.reference ~ '^concessao/[1-9][0-9]{0,17}(/(lote|campanha)/[1-9][0-9]{0,17})?$')
        AND NOT public.restore_window_is_open()
        AND NOT EXISTS (SELECT 1 FROM public.domain_grant g
                        WHERE split_part(NEW.reference, '/', 2) = g.id::text AND g.person_id = NEW.actor_person_id AND g.revoked_at IS NULL AND g.expires_at > now()
                            AND g.domain_id = public.event_domain(NEW.item_kind, NEW.item_id)) THEN
        RAISE EXCEPTION 'the reading of a person names no grant of that person in force in the domain read'
            USING ERRCODE = 'check_violation', CONSTRAINT = 'custody_event_read_under_grant', SCHEMA = 'public', TABLE = 'custody_event';
    END IF;

    RETURN NEW;
END
$grant$;

-- The load of a restore, as the 202612211400 had it, with the measurements among the tables it puts back.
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
                              'content.campaign', 'content.campaign_person', 'content.campaign_item', 'content.divergence', 'content.resolution', 'content.measurement') THEN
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
