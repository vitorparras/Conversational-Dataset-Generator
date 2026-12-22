-- The opinion on the set of a campaign, kept with the digest of the set it is about: what was checked, each with its answer, and the counts, in one text of codes and numbers. Whether it is still of
-- the set is found by the digest, and the items that keep it from being ready are read again while it is, so that no row names them.
SELECT public.create_content_table('readiness_opinion',
    $columns$campaign_id bigint NOT NULL,
     opinion text NOT NULL,
     set_digest text NOT NULL,
     issued_by bigint NOT NULL REFERENCES public.person (id),
     issued_at timestamptz NOT NULL DEFAULT pg_catalog.clock_timestamp(),
     CONSTRAINT readiness_opinion_of_campaign FOREIGN KEY (campaign_id, domain_id) REFERENCES content.campaign (id, domain_id),
     CONSTRAINT readiness_opinion_form CHECK (opinion ~ '^\{[][{}A-Za-z0-9_.,:"-]*\}$'),
     CONSTRAINT readiness_opinion_digest_form CHECK (set_digest ~ '^[0-9a-f]{64}$')$columns$);

CREATE INDEX readiness_opinion_by_campaign ON content.readiness_opinion (campaign_id, id);

-- The moment is not the application's to write.
GRANT SELECT ON content.readiness_opinion TO app;
GRANT INSERT (domain_id, campaign_id, opinion, set_digest, issued_by) ON content.readiness_opinion TO app;

-- The counts of an opinion, small ones among them, reach only who evaluates, who curates and the work of the system.
CREATE POLICY readiness_opinion_only_for_who_answers_for_the_set ON content.readiness_opinion AS RESTRICTIVE FOR SELECT
    USING ((SELECT pg_catalog.current_setting('app.actor', true) LIKE 'system:_%'
        OR coalesce(public.function_in(public.declared_person(), public.declared_domain()) IN ('Avaliação', 'Curadoria'), false)));

-- An opinion is asked for by who evaluates the domain, in their own name.
CREATE FUNCTION public.refuse_opinion_of_another() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    -- A row of a domain other than the declared one, or with none declared, is the row policy's to refuse, with its own refusal.
    IF public.restore_window_is_open() OR public.declared_domain() IS NULL OR NEW.domain_id IS DISTINCT FROM public.declared_domain() THEN
        RETURN NEW;
    END IF;

    IF NEW.issued_by IS DISTINCT FROM public.declared_person() OR public.function_in(NEW.issued_by, NEW.domain_id) IS DISTINCT FROM 'Avaliação' THEN
        RAISE EXCEPTION 'an opinion is kept by who evaluates the domain, in their own name'
            USING ERRCODE = 'CE007', CONSTRAINT = 'readiness_opinion_by_the_evaluation', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

CREATE FUNCTION public.refuse_opinion_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    RAISE EXCEPTION 'an opinion is written once and never changes'
        USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
END
$refuse$;

-- It is written only with its event, by its author, in the same transaction; checked at the commit, since the event names the row the insert numbered.
CREATE FUNCTION public.refuse_opinion_without_event() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF public.restore_window_is_open() THEN
        RETURN NULL;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM public.custody_event e
        WHERE e.item_kind = 'readiness_opinion' AND e.item_id = NEW.id AND e.step = 'opinion_issued' AND e.actor_person_id = NEW.issued_by
            AND e.xmin = pg_catalog.pg_current_xact_id()::pg_catalog.xid AND e.occurred_at >= pg_catalog.transaction_timestamp()) THEN
        RAISE EXCEPTION 'an opinion is written only with the event, by its author, in the same transaction'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NULL;
END
$refuse$;

CREATE TRIGGER readiness_opinion_is_of_the_evaluation BEFORE INSERT ON content.readiness_opinion FOR EACH ROW EXECUTE FUNCTION public.refuse_opinion_of_another();
CREATE TRIGGER readiness_opinion_never_changes BEFORE UPDATE OR DELETE ON content.readiness_opinion FOR EACH ROW EXECUTE FUNCTION public.refuse_opinion_change();
CREATE TRIGGER readiness_opinion_is_never_truncated BEFORE TRUNCATE ON content.readiness_opinion FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_opinion_change();
CREATE CONSTRAINT TRIGGER readiness_opinion_needs_event AFTER INSERT ON content.readiness_opinion DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public.refuse_opinion_without_event();
ALTER TABLE content.readiness_opinion ENABLE ALWAYS TRIGGER readiness_opinion_is_of_the_evaluation;
ALTER TABLE content.readiness_opinion ENABLE ALWAYS TRIGGER readiness_opinion_never_changes;
ALTER TABLE content.readiness_opinion ENABLE ALWAYS TRIGGER readiness_opinion_is_never_truncated;
ALTER TABLE content.readiness_opinion ENABLE ALWAYS TRIGGER readiness_opinion_needs_event;

-- The chain learns the opinion: by the person who asked for it, about it, naming only their grant. The lists only grow, from the 202612212000 (the kinds of item) and the 202612221200 (the steps, and
-- the ones that carry a reference).
ALTER TABLE public.custody_event
    DROP CONSTRAINT custody_event_item_kind_listed,
    DROP CONSTRAINT custody_event_step_listed,
    DROP CONSTRAINT custody_event_emptying_shape,
    ADD CONSTRAINT custody_event_item_kind_listed CHECK (item_kind IN
        ('person', 'item_text', 'reversal_map', 'custody_chain', 'content_epoch', 'domain', 'sign_in_attempt', 'master_key', 'ingestion_batch', 'configuration_change',
         'sanitization_rerun', 'reversal_request', 'reversal_authorization', 'reversal_revelation', 'domain_grant', 'custodian', 'annotation', 'report', 'campaign', 'divergence', 'measurement', 'readiness_opinion')),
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
         'campaign_redistributed', 'campaign_label_read', 'measurement_recorded', 'example_withheld', 'taxonomy_examples_checked', 'opinion_issued')),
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
                            'taxonomy_examples_checked', 'opinion_issued')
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
    ADD CONSTRAINT custody_event_opinion_shape CHECK (
        (step = 'opinion_issued') = (item_kind = 'readiness_opinion')
        AND (item_kind <> 'readiness_opinion'
            OR (reason = 'administrative_act' AND actor_person_id IS NOT NULL AND corrects IS NULL AND coalesce(reference ~ '^concessao/[1-9][0-9]{0,17}$', false))));

-- Where the item of an event lives, as the 202612212000 had it, with the opinion.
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
           ('measurement', 'content.measurement', 'id', 'domain_id', true),
           ('readiness_opinion', 'content.readiness_opinion', 'id', 'domain_id', true)
$sources$;

-- The grant an event names is of its person and in force in its domain, as the 202612212000 had it, with the opinion.
CREATE OR REPLACE FUNCTION public.custody_event_read_under_grant() RETURNS trigger
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog
AS $grant$
BEGIN
    IF NEW.actor_person_id IS NOT NULL
        AND NEW.step IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read', 'metrics_read', 'measurement_recorded', 'opinion_issued')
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

-- The load of a restore, as the 202612221200 had it, with the opinions among the tables it puts back.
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
                              'content.campaign', 'content.campaign_person', 'content.campaign_item', 'content.divergence', 'content.resolution', 'content.measurement', 'content.published_count', 'content.example_withheld', 'content.readiness_opinion') THEN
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
