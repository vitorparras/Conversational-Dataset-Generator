-- The divergence between the two independent readings of an item of a campaign, and its resolution by a third person. The two readings are never touched: the divergence points to both, with
-- what they differ in, and the resolution to the one chosen and the one refused, or to none when the item is undecidable, with a motive of a closed list. Codes only, never a word of the material.
SELECT public.create_content_table('divergence',
    $columns$campaign_id bigint NOT NULL,
     item_id bigint NOT NULL,
     first_annotation_id bigint NOT NULL,
     second_annotation_id bigint NOT NULL,
     differs text NOT NULL,
     opened_at timestamptz NOT NULL DEFAULT pg_catalog.clock_timestamp(),
     CONSTRAINT divergence_id_domain UNIQUE (id, domain_id),
     CONSTRAINT divergence_once_per_item UNIQUE (campaign_id, item_id),
     CONSTRAINT divergence_of_campaign FOREIGN KEY (campaign_id, domain_id) REFERENCES content.campaign (id, domain_id),
     CONSTRAINT divergence_of_item FOREIGN KEY (item_id, domain_id) REFERENCES content.item_text (id, domain_id),
     CONSTRAINT divergence_first FOREIGN KEY (first_annotation_id, domain_id) REFERENCES content.annotation (id, domain_id),
     CONSTRAINT divergence_second FOREIGN KEY (second_annotation_id, domain_id) REFERENCES content.annotation (id, domain_id),
     CONSTRAINT divergence_of_two CHECK (first_annotation_id < second_annotation_id),
     CONSTRAINT divergence_differs_form CHECK (differs ~ '\A(outcome|categories|principal|axis/[a-z0-9][a-z0-9._-]*)(\n(categories|principal|axis/[a-z0-9][a-z0-9._-]*))*\Z')$columns$);

SELECT public.create_content_table('resolution',
    $columns$divergence_id bigint NOT NULL,
     chosen_annotation_id bigint,
     refused_annotation_id bigint,
     motive text NOT NULL,
     undecided_reason text,
     arbitrated_by bigint NOT NULL REFERENCES public.person (id),
     resolved_at timestamptz NOT NULL DEFAULT pg_catalog.clock_timestamp(),
     CONSTRAINT resolution_once UNIQUE (divergence_id),
     CONSTRAINT resolution_of_divergence FOREIGN KEY (divergence_id, domain_id) REFERENCES content.divergence (id, domain_id),
     CONSTRAINT resolution_chosen FOREIGN KEY (chosen_annotation_id, domain_id) REFERENCES content.annotation (id, domain_id),
     CONSTRAINT resolution_refused FOREIGN KEY (refused_annotation_id, domain_id) REFERENCES content.annotation (id, domain_id),
     CONSTRAINT resolution_whole CHECK ((chosen_annotation_id IS NULL) = (refused_annotation_id IS NULL)),
     CONSTRAINT resolution_motive_listed CHECK (
        CASE WHEN chosen_annotation_id IS NULL THEN motive IN ('neither_fits', 'taxonomy_reason')
             ELSE motive IN ('other_does_not_fit', 'definition_ambiguous', 'other_lacked_context', 'other') END),
     CONSTRAINT resolution_reason_of_the_taxonomy CHECK ((motive = 'taxonomy_reason') = (undecided_reason IS NOT NULL))$columns$);

-- The moments are not the application's to write.
GRANT SELECT ON content.divergence, content.resolution TO app;
GRANT INSERT (domain_id, campaign_id, item_id, first_annotation_id, second_annotation_id, differs) ON content.divergence TO app;
GRANT INSERT (domain_id, divergence_id, chosen_annotation_id, refused_annotation_id, motive, undecided_reason, arbitrated_by) ON content.resolution TO app;

-- That an item diverged tells who annotates that it was read twice, so only the work of the system and who arbitrates reach it; a resolution, only the system and who wrote it.
CREATE POLICY divergence_only_for_the_arbitration ON content.divergence AS RESTRICTIVE FOR SELECT
    USING ((SELECT pg_catalog.current_setting('app.actor', true) LIKE 'system:_%'
        OR public.function_in(public.declared_person(), public.declared_domain()) IS NOT DISTINCT FROM 'Arbitragem'));
CREATE POLICY resolution_of_another_unreachable ON content.resolution AS RESTRICTIVE FOR SELECT
    USING (arbitrated_by = (SELECT public.declared_person()) OR (SELECT pg_catalog.current_setting('app.actor', true) LIKE 'system:_%'));

-- A divergence is between the two independent readings of its item in its campaign, by two people, and is born in the transaction that writes the second.
CREATE FUNCTION public.refuse_divergence_of_other_readings() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    -- A row of a domain other than the declared one, or with none declared, is the row policy's to refuse, with its own refusal.
    IF public.restore_window_is_open() OR public.declared_domain() IS NULL OR NEW.domain_id IS DISTINCT FROM public.declared_domain() THEN
        RETURN NEW;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM content.annotation f JOIN content.annotation s ON s.id = NEW.second_annotation_id AND s.author_id <> f.author_id
        WHERE f.id = NEW.first_annotation_id AND f.corrects IS NULL AND s.corrects IS NULL AND f.target_kind = 'item' AND s.target_kind = 'item' AND NOT f.not_independent AND NOT s.not_independent
            AND f.campaign_id = NEW.campaign_id AND s.campaign_id = NEW.campaign_id AND f.item_id = NEW.item_id AND s.item_id = NEW.item_id
            AND s.xmin = pg_catalog.pg_current_xact_id()::pg_catalog.xid) THEN
        RAISE EXCEPTION 'a divergence is between the two independent readings of its item in its campaign, and is born with the second'
            USING ERRCODE = 'CE007', CONSTRAINT = 'divergence_of_the_two_readings', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

-- A resolution is by who arbitrates in the domain, in their own name, and by neither author; it chooses one of the two readings of the divergence, whole, or none, and then for a reason of
-- the version of the campaign or because neither fits. The readings are looked up by the work of the system, so that what the person reaches of them does not weigh here.
CREATE FUNCTION public.refuse_resolution_by_an_author() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
DECLARE
    declared text := pg_catalog.current_setting('app.actor', true);
    held record;
BEGIN
    -- A row of a domain other than the declared one, or with none declared, is the row policy's to refuse, with its own refusal.
    IF public.restore_window_is_open() OR public.declared_domain() IS NULL OR NEW.domain_id IS DISTINCT FROM public.declared_domain() THEN
        RETURN NEW;
    END IF;

    IF NEW.arbitrated_by IS DISTINCT FROM public.declared_person() OR public.function_in(NEW.arbitrated_by, NEW.domain_id) IS DISTINCT FROM 'Arbitragem' THEN
        RAISE EXCEPTION 'a divergence is resolved by who arbitrates in the domain, in their own name'
            USING ERRCODE = 'CE007', CONSTRAINT = 'resolution_by_the_arbitration', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    PERFORM pg_catalog.set_config('app.actor', 'system:assignment', true);
    SELECT ARRAY[f.id, s.id] AS readings, ARRAY[f.author_id, s.author_id] AS authors, v.undecided_reasons AS reasons INTO held
    FROM content.divergence d
        JOIN content.annotation f ON f.id = d.first_annotation_id
        JOIN content.annotation s ON s.id = d.second_annotation_id
        JOIN content.campaign c ON c.id = d.campaign_id
        JOIN content.taxonomy_version v ON v.domain_id = c.domain_id AND v.version = c.taxonomy_version
    WHERE d.id = NEW.divergence_id;
    PERFORM pg_catalog.set_config('app.actor', declared, true);
    IF held.readings IS NULL THEN
        -- The key to the divergence refuses it, with its own refusal.
        RETURN NEW;
    END IF;

    IF NEW.arbitrated_by = ANY (held.authors) THEN
        RAISE EXCEPTION 'a divergence is resolved by a person who wrote neither of its readings'
            USING ERRCODE = 'CE007', CONSTRAINT = 'resolution_not_by_an_author', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF NEW.chosen_annotation_id IS NOT NULL
        AND NOT (NEW.chosen_annotation_id = ANY (held.readings) AND NEW.refused_annotation_id = ANY (held.readings) AND NEW.chosen_annotation_id <> NEW.refused_annotation_id) THEN
        RAISE EXCEPTION 'a resolution chooses one of the two readings of its divergence and refuses the other'
            USING ERRCODE = 'CE007', CONSTRAINT = 'resolution_of_the_two_readings', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF NEW.undecided_reason IS NOT NULL AND NOT NEW.undecided_reason = ANY (pg_catalog.string_to_array(held.reasons, E'\n')) THEN
        RAISE EXCEPTION 'the reason for not deciding is not one of the version of the taxonomy'
            USING ERRCODE = 'CE007', CONSTRAINT = 'resolution_reason_of_the_version', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

CREATE FUNCTION public.refuse_divergence_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    RAISE EXCEPTION 'a divergence and its resolution are written once and never change'
        USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
END
$refuse$;

-- Each is written only with its event in the same transaction, the opening by the system and the resolution by its author; checked at the commit, since the event names the row the insert numbered.
CREATE FUNCTION public.refuse_divergence_without_event() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
DECLARE
    resolved boolean := TG_TABLE_NAME = 'resolution';
    written jsonb := pg_catalog.to_jsonb(NEW);
BEGIN
    IF public.restore_window_is_open() THEN
        RETURN NULL;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM public.custody_event e
        WHERE e.item_kind = 'divergence' AND e.item_id = (written ->> CASE WHEN resolved THEN 'divergence_id' ELSE 'id' END)::bigint
            AND e.step = CASE WHEN resolved THEN 'divergence_resolved' ELSE 'divergence_opened' END
            AND e.actor_person_id IS NOT DISTINCT FROM (written ->> 'arbitrated_by')::bigint
            AND e.xmin = pg_catalog.pg_current_xact_id()::pg_catalog.xid AND e.occurred_at >= pg_catalog.transaction_timestamp()) THEN
        RAISE EXCEPTION 'a divergence is opened and resolved only with the event, in the same transaction'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NULL;
END
$refuse$;

CREATE TRIGGER divergence_is_of_the_two_readings BEFORE INSERT ON content.divergence FOR EACH ROW EXECUTE FUNCTION public.refuse_divergence_of_other_readings();
CREATE TRIGGER resolution_is_by_a_third_person BEFORE INSERT ON content.resolution FOR EACH ROW EXECUTE FUNCTION public.refuse_resolution_by_an_author();
CREATE TRIGGER divergence_never_changes BEFORE UPDATE OR DELETE ON content.divergence FOR EACH ROW EXECUTE FUNCTION public.refuse_divergence_change();
CREATE TRIGGER divergence_is_never_truncated BEFORE TRUNCATE ON content.divergence FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_divergence_change();
CREATE CONSTRAINT TRIGGER divergence_needs_event AFTER INSERT ON content.divergence DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public.refuse_divergence_without_event();
CREATE TRIGGER resolution_never_changes BEFORE UPDATE OR DELETE ON content.resolution FOR EACH ROW EXECUTE FUNCTION public.refuse_divergence_change();
CREATE TRIGGER resolution_is_never_truncated BEFORE TRUNCATE ON content.resolution FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_divergence_change();
CREATE CONSTRAINT TRIGGER resolution_needs_event AFTER INSERT ON content.resolution DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public.refuse_divergence_without_event();
ALTER TABLE content.divergence ENABLE ALWAYS TRIGGER divergence_is_of_the_two_readings;
ALTER TABLE content.divergence ENABLE ALWAYS TRIGGER divergence_never_changes;
ALTER TABLE content.divergence ENABLE ALWAYS TRIGGER divergence_is_never_truncated;
ALTER TABLE content.divergence ENABLE ALWAYS TRIGGER divergence_needs_event;
ALTER TABLE content.resolution ENABLE ALWAYS TRIGGER resolution_is_by_a_third_person;
ALTER TABLE content.resolution ENABLE ALWAYS TRIGGER resolution_never_changes;
ALTER TABLE content.resolution ENABLE ALWAYS TRIGGER resolution_is_never_truncated;
ALTER TABLE content.resolution ENABLE ALWAYS TRIGGER resolution_needs_event;

-- The chain learns the divergence: opened by the system and resolved by a person, with no reference, so that the event says neither what differed nor what was chosen.
-- Only the lists grow, from the 202612181300 (kinds of item) and the 202612182000 (steps).
ALTER TABLE public.custody_event
    DROP CONSTRAINT custody_event_item_kind_listed,
    DROP CONSTRAINT custody_event_step_listed,
    ADD CONSTRAINT custody_event_item_kind_listed CHECK (item_kind IN
        ('person', 'item_text', 'reversal_map', 'custody_chain', 'content_epoch', 'domain', 'sign_in_attempt', 'master_key', 'ingestion_batch', 'configuration_change',
         'sanitization_rerun', 'reversal_request', 'reversal_authorization', 'reversal_revelation', 'domain_grant', 'custodian', 'annotation', 'report', 'campaign', 'divergence')),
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
         'campaign_opened', 'campaign_closed', 'free_text_confirmed', 'divergence_opened', 'divergence_resolved')),
    ADD CONSTRAINT custody_event_divergence_shape CHECK (
        (step IN ('divergence_opened', 'divergence_resolved')) = (item_kind = 'divergence')
        AND (item_kind <> 'divergence' OR (reason = 'administrative_act' AND corrects IS NULL AND reference IS NULL AND (step = 'divergence_opened') = (actor_person_id IS NULL))));

-- Where the item of an event lives, as the 202612181300 had it, with the divergence.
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
           ('divergence', 'content.divergence', 'id', 'domain_id', true)
$sources$;

-- The load of a restore, as the 202612181300 had it, with the divergences and their resolutions among the tables it puts back.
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
                              'content.campaign', 'content.campaign_person', 'content.campaign_item', 'content.divergence', 'content.resolution') THEN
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
