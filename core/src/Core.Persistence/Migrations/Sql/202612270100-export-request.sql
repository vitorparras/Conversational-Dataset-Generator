-- The request to export the set of a campaign: what is asked, for whom and under which contract. It waits for another person, never changes and never leaves.
-- The recipient and the contract go sealed under the purpose of the raw text, though they come from no material: the purposes are a closed list, and a domain created before a new one
-- would have no label of it until its labels were rotated, so nobody there could ask.
SELECT public.create_content_table('export_request',
    $columns$campaign_id bigint NOT NULL,
     condition text NOT NULL,
     leaves_out boolean NOT NULL,
     selection_digest text NOT NULL,
     counts text NOT NULL,
     recipient bytea NOT NULL,
     contract bytea NOT NULL,
     dek_epoch integer NOT NULL,
     dek_wrapped bytea NOT NULL,
     requested_by bigint NOT NULL REFERENCES public.person (id),
     requested_at timestamptz NOT NULL DEFAULT pg_catalog.clock_timestamp(),
     CONSTRAINT export_request_of_campaign FOREIGN KEY (campaign_id, domain_id) REFERENCES content.campaign (id, domain_id),
     CONSTRAINT export_request_condition CHECK (condition ~ '^[a-z][a-z0-9_]{0,62}$'),
     CONSTRAINT export_request_digest_form CHECK (selection_digest ~ '^[0-9a-f]{64}$'),
     CONSTRAINT export_request_counts_form CHECK (counts ~ '^\{[{}A-Za-z0-9_.,:"/-]*\}$'),
     CONSTRAINT export_request_key CHECK (dek_epoch > 0),
     CONSTRAINT export_request_id_domain UNIQUE (id, domain_id)$columns$);

CREATE INDEX export_request_by_campaign ON content.export_request (campaign_id, id);

COMMENT ON TABLE content.export_request IS
    'The requests to export. The recipient and the contract are sealed under the purpose of the raw text because the purposes are a closed list and every domain already has a label of that one.';
COMMENT ON COLUMN content.export_request.recipient IS 'protected:texto-bruto';
COMMENT ON COLUMN content.export_request.contract IS 'protected:texto-bruto';
COMMENT ON COLUMN content.export_request.dek_wrapped IS 'protected:texto-bruto';

-- The moment is not the application's to write, and of a row written only the key is wrapped again.
GRANT SELECT ON content.export_request TO app;
GRANT INSERT (domain_id, campaign_id, condition, leaves_out, selection_digest, counts, recipient, contract, dek_epoch, dek_wrapped, requested_by) ON content.export_request TO app;
GRANT UPDATE (dek_epoch, dek_wrapped) ON content.export_request TO app;

-- Who curates the domain asks and decides, and the system wraps the keys and copies; nobody else reads a request.
CREATE POLICY export_request_only_for_the_curation ON content.export_request AS RESTRICTIVE FOR SELECT
    USING ((SELECT pg_catalog.current_setting('app.actor', true) LIKE 'system:_%'
        OR public.function_in(public.declared_person(), public.declared_domain()) IS NOT DISTINCT FROM 'Curadoria do acervo'));

CREATE FUNCTION public.refuse_export_request_of_another() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    -- A row of a domain other than the declared one, or with none declared, is the row policy's to refuse, with its own refusal.
    IF public.restore_window_is_open() OR public.declared_domain() IS NULL OR NEW.domain_id IS DISTINCT FROM public.declared_domain() THEN
        RETURN NEW;
    END IF;

    IF NEW.requested_by IS DISTINCT FROM public.declared_person() OR public.function_in(NEW.requested_by, NEW.domain_id) IS DISTINCT FROM 'Curadoria do acervo' THEN
        RAISE EXCEPTION 'an export is asked for by who curates the domain, in their own name'
            USING ERRCODE = 'CE007', CONSTRAINT = 'export_request_by_the_curation', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF NOT EXISTS (SELECT 1 FROM content.campaign c WHERE c.id = NEW.campaign_id AND c.closed_at IS NOT NULL) THEN
        RAISE EXCEPTION 'only the set of a closed campaign is asked for'
            USING ERRCODE = 'CE006', CONSTRAINT = 'export_request_of_closed_campaign', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

CREATE FUNCTION public.refuse_export_request_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF TG_OP <> 'UPDATE' OR (pg_catalog.to_jsonb(NEW) - 'dek_epoch' - 'dek_wrapped') IS DISTINCT FROM (pg_catalog.to_jsonb(OLD) - 'dek_epoch' - 'dek_wrapped') THEN
        RAISE EXCEPTION 'a request to export never changes nor goes: only the key that wraps its text is wrapped again'
            USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF NOT (public.custody_event_of_this_transaction('content_epoch', NEW.dek_epoch, 'epoch_rotated')
        OR (NEW.dek_epoch = OLD.dek_epoch AND public.custody_event_of_this_transaction('domain', NEW.domain_id, 'domain_rewrapped'))) THEN
        RAISE EXCEPTION 'a key is wrapped again only with the event of the rotation or of the rewrap in the same transaction'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

-- Checked at the commit, since the event names the row the insert numbered. The event is of the author, and of the campaign and the set of the row.
CREATE FUNCTION public.refuse_export_request_without_event() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF NOT public.restore_window_is_open() AND NOT EXISTS (
        SELECT 1 FROM public.custody_event e
        WHERE e.item_kind = 'export_request' AND e.item_id = NEW.id AND e.step = 'export_requested' AND e.actor_person_id = NEW.requested_by
            AND e.reference LIKE pg_catalog.format('campanha=%s;%%;conjunto=%s', NEW.campaign_id, NEW.selection_digest)
            AND e.xmin = pg_catalog.pg_current_xact_id()::pg_catalog.xid AND e.occurred_at >= pg_catalog.transaction_timestamp()) THEN
        RAISE EXCEPTION 'a request to export is written only with its event, by its author, in the same transaction'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NULL;
END
$refuse$;

CREATE TRIGGER export_request_is_of_the_curation BEFORE INSERT ON content.export_request FOR EACH ROW EXECUTE FUNCTION public.refuse_export_request_of_another();
CREATE TRIGGER export_request_change_is_bounded BEFORE UPDATE ON content.export_request FOR EACH ROW EXECUTE FUNCTION public.refuse_export_request_change();
CREATE TRIGGER export_request_is_never_removed BEFORE DELETE ON content.export_request FOR EACH ROW EXECUTE FUNCTION public.refuse_export_request_change();
CREATE TRIGGER export_requests_are_never_emptied BEFORE TRUNCATE ON content.export_request FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_export_request_change();
CREATE CONSTRAINT TRIGGER export_request_needs_event AFTER INSERT ON content.export_request DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public.refuse_export_request_without_event();
ALTER TABLE content.export_request ENABLE ALWAYS TRIGGER export_request_is_of_the_curation;
ALTER TABLE content.export_request ENABLE ALWAYS TRIGGER export_request_change_is_bounded;
ALTER TABLE content.export_request ENABLE ALWAYS TRIGGER export_request_is_never_removed;
ALTER TABLE content.export_request ENABLE ALWAYS TRIGGER export_requests_are_never_emptied;
ALTER TABLE content.export_request ENABLE ALWAYS TRIGGER export_request_needs_event;

-- The chain learns the request: by the person who asked, about it, with the campaign, how many items leave and stay out, and the digest of the set; the recipient and the contract stay in the
-- row. The lists only grow, the items from the 202612261600 and the steps from the 202612262300, and the shape of the reference from the 202612221600.
ALTER TABLE public.custody_event
    DROP CONSTRAINT custody_event_item_kind_listed,
    DROP CONSTRAINT custody_event_step_listed,
    DROP CONSTRAINT custody_event_emptying_shape,
    ADD CONSTRAINT custody_event_item_kind_listed CHECK (item_kind IN
        ('person', 'item_text', 'reversal_map', 'custody_chain', 'content_epoch', 'domain', 'sign_in_attempt', 'master_key', 'ingestion_batch', 'configuration_change',
         'sanitization_rerun', 'reversal_request', 'reversal_authorization', 'reversal_revelation', 'domain_grant', 'custodian', 'annotation', 'report', 'campaign', 'divergence', 'measurement', 'readiness_opinion',
         'language_service', 'export_request')),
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
         'language_service_restarted', 'language_service_not_restarted', 'date_shift_drawn', 'export_requested')),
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
                            'taxonomy_examples_checked', 'opinion_issued', 'export_requested')
                    OR reason = 'batch_rejected'))
        AND (step NOT IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read')
            OR reference IS NULL OR (actor_person_id IS NOT NULL AND reference ~ '^concessao/[1-9][0-9]{0,17}$'))
        AND (step <> 'verify_chain' OR reference IS NULL OR reference ~ '^requested-by/[1-9][0-9]{0,17}$'
            OR (reference ~ '^(requested-by/[1-9][0-9]{0,17}/)?seal/(count-below|digest-differs)$' AND reason = 'verification_failed' AND corrects IS NULL))
        AND (reference IS NULL OR step IN ('owner_window_opened', 'owner_window_closed', 'restored', 'taxonomy_change_declared', 'export_requested') OR reference ~ '^[A-Za-z0-9._/-]{1,64}$')
        AND (step NOT IN ('owner_window_opened', 'owner_window_closed', 'restored') OR reference ~ '^[a-z0-9=;]{1,160}$')
        AND (step <> 'restore_rehearsed' OR reference ~ '^[a-z]+(\.[a-z]+)*$')
        AND (step NOT IN ('item_emptied', 'item_emptying_refused') OR item_kind = 'item_text')
        AND (step = 'item_emptied') = (reason IN ('removal_requested_by_subject', 'contract_requirement'))
        AND (step = 'item_emptying_refused') = (reason IN ('author_without_function', 'item_already_emptied'))
        AND (step <> 'item_emptied' OR actor_person_id IS NOT NULL)),
    ADD CONSTRAINT custody_event_export_request_shape CHECK (
        (step = 'export_requested') = (item_kind = 'export_request')
        AND (item_kind <> 'export_request'
            OR (reason = 'administrative_act' AND actor_person_id IS NOT NULL AND corrects IS NULL
                AND coalesce(reference ~ '^campanha=[1-9][0-9]{0,17};itens=[0-9]{1,9};fora=[0-9]{1,9};conjunto=[0-9a-f]{64}$', false))));

-- Where the item of an event lives, as the 202612221600 had it, with the request.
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
           ('readiness_opinion', 'content.readiness_opinion', 'id', 'domain_id', true),
           ('export_request', 'content.export_request', 'id', 'domain_id', true)
$sources$;

-- The load of a restore, as the 202612221600 had it, with the requests among the tables it puts back.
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
                              'content.campaign', 'content.campaign_person', 'content.campaign_item', 'content.divergence', 'content.resolution', 'content.measurement', 'content.published_count', 'content.example_withheld', 'content.readiness_opinion', 'content.export_request') THEN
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
