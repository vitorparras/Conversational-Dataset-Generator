-- The campaign: what was declared before anyone annotated, frozen when it opens. The row keeps the version of the taxonomy, the form of the material, how much is read twice and read again,
-- what counts as a divergence, how it is weighed and how it is arbitrated, whether a suggestion is shown, when it ends, the floor, which only informs, and the seed of every draw. One is open per domain; of an
-- open one only the closing changes, once. The people and the items of it are written with it and never after.
SELECT public.create_content_table('campaign',
    $columns$taxonomy_version text NOT NULL,
     form text NOT NULL,
     pair_percent integer NOT NULL,
     repeat_percent integer NOT NULL,
     repeat_days integer NOT NULL,
     counts_categories boolean NOT NULL,
     counts_principal boolean NOT NULL,
     counts_axes boolean NOT NULL,
     boundary_tolerance integer NOT NULL DEFAULT 0,
     credit text NOT NULL DEFAULT 'jaccard',
     distance text NOT NULL DEFAULT 'nominal',
     arbitration text NOT NULL DEFAULT 'third_person_one_reading_or_undecidable_with_reason',
     suggestion boolean NOT NULL,
     stop text NOT NULL,
     stop_on date,
     floor_percent integer NOT NULL,
     seed text NOT NULL,
     opened_by bigint NOT NULL REFERENCES public.person (id),
     opened_at timestamptz NOT NULL DEFAULT pg_catalog.clock_timestamp(),
     closed_by bigint REFERENCES public.person (id),
     closed_at timestamptz,
     lacking integer,
     CONSTRAINT campaign_id_domain UNIQUE (id, domain_id),
     CONSTRAINT campaign_id_version UNIQUE (id, domain_id, taxonomy_version),
     CONSTRAINT campaign_of_version FOREIGN KEY (domain_id, taxonomy_version) REFERENCES content.taxonomy_version (domain_id, version),
     CONSTRAINT campaign_form_listed CHECK (form IN ('conversation', 'comment', 'document')),
     CONSTRAINT campaign_percentages CHECK (pair_percent BETWEEN 0 AND 100 AND repeat_percent BETWEEN 0 AND 100 AND floor_percent BETWEEN 0 AND 100),
     CONSTRAINT campaign_repeat_days CHECK (repeat_days BETWEEN 0 AND 365),
     CONSTRAINT campaign_counts_something CHECK (counts_categories OR counts_principal OR counts_axes),
     CONSTRAINT campaign_weighing CHECK (boundary_tolerance = 0 AND credit = 'jaccard' AND distance = 'nominal'),
     CONSTRAINT campaign_arbitration CHECK (arbitration = 'third_person_one_reading_or_undecidable_with_reason'),
     CONSTRAINT campaign_stop CHECK (stop IN ('all_decided', 'date') AND (stop = 'date') = (stop_on IS NOT NULL)),
     CONSTRAINT campaign_seed_form CHECK (seed ~ '^[0-9a-f]{64}$'),
     CONSTRAINT campaign_closing_whole CHECK ((closed_by IS NULL) = (closed_at IS NULL) AND (closed_at IS NULL) = (lacking IS NULL)),
     CONSTRAINT campaign_lacking CHECK (lacking >= 0)$columns$);

CREATE UNIQUE INDEX campaign_open_once ON content.campaign (domain_id) WHERE closed_at IS NULL;

-- Who annotates in the campaign: being in it is the declaration of the curation that the person is trained and qualified.
SELECT public.create_content_table('campaign_person',
    $columns$campaign_id bigint NOT NULL,
     person_id bigint NOT NULL REFERENCES public.person (id),
     CONSTRAINT campaign_person_of_campaign FOREIGN KEY (campaign_id, domain_id) REFERENCES content.campaign (id, domain_id),
     CONSTRAINT campaign_person_once UNIQUE (campaign_id, person_id)$columns$);

SELECT public.create_content_table('campaign_item',
    $columns$campaign_id bigint NOT NULL,
     item_id bigint NOT NULL,
     CONSTRAINT campaign_item_of_campaign FOREIGN KEY (campaign_id, domain_id) REFERENCES content.campaign (id, domain_id),
     CONSTRAINT campaign_item_of_item FOREIGN KEY (item_id, domain_id) REFERENCES content.item_text (id, domain_id),
     CONSTRAINT campaign_item_once UNIQUE (campaign_id, item_id)$columns$);

-- The moments and what is fixed are not the application's to write.
GRANT SELECT ON content.campaign, content.campaign_person, content.campaign_item TO app;
GRANT INSERT (domain_id, taxonomy_version, form, pair_percent, repeat_percent, repeat_days, counts_categories, counts_principal, counts_axes, suggestion, stop, stop_on, floor_percent,
              seed, opened_by) ON content.campaign TO app;
GRANT UPDATE (closed_by, lacking) ON content.campaign TO app;
GRANT INSERT (domain_id, campaign_id, person_id) ON content.campaign_person TO app;
GRANT INSERT (domain_id, campaign_id, item_id) ON content.campaign_item TO app;

-- Who annotates is not told who else does, as in the assignments.
CREATE POLICY campaign_person_of_another_unreachable ON content.campaign_person AS RESTRICTIVE FOR SELECT
    USING (person_id = (SELECT public.declared_person())
        OR (SELECT pg_catalog.current_setting('app.actor', true) LIKE 'system:_%'
            OR public.function_in(public.declared_person(), public.declared_domain()) IS NOT DISTINCT FROM 'Curadoria do acervo'));

-- A campaign is opened by who curates the domain, in their own name, and is born open.
CREATE FUNCTION public.refuse_campaign_of_another() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    -- A row of a domain other than the declared one, or with none declared, is the row policy's to refuse, with its own refusal.
    IF public.restore_window_is_open() OR public.declared_domain() IS NULL OR NEW.domain_id IS DISTINCT FROM public.declared_domain() THEN
        RETURN NEW;
    END IF;

    IF NEW.closed_by IS NOT NULL OR NEW.opened_by IS DISTINCT FROM public.declared_person()
        OR public.function_in(NEW.opened_by, NEW.domain_id) IS DISTINCT FROM 'Curadoria do acervo' THEN
        RAISE EXCEPTION 'a campaign is opened by who curates the domain, in their own name, and is born open'
            USING ERRCODE = 'CE007', CONSTRAINT = 'campaign_opened_by_the_curation', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

-- A campaign closes once, by who curates the domain and in their own name, with how many items still lacked a reading; nothing else of it, of its people or of its items ever changes.
CREATE FUNCTION public.refuse_campaign_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF TG_OP = 'UPDATE' AND TG_TABLE_NAME = 'campaign' THEN
        IF OLD.closed_by IS NULL AND NEW.closed_by IS NOT NULL AND NEW.closed_at IS NULL
            AND pg_catalog.to_jsonb(NEW) - 'closed_by' - 'lacking' = pg_catalog.to_jsonb(OLD) - 'closed_by' - 'lacking' THEN
            IF NEW.closed_by IS DISTINCT FROM public.declared_person() OR public.function_in(NEW.closed_by, NEW.domain_id) IS DISTINCT FROM 'Curadoria do acervo' THEN
                RAISE EXCEPTION 'a campaign is closed by who curates the domain, in their own name'
                    USING ERRCODE = 'CE007', CONSTRAINT = 'campaign_closed_by_the_curation', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
            END IF;

            NEW.closed_at := pg_catalog.clock_timestamp();
            RETURN NEW;
        END IF;
    END IF;

    RAISE EXCEPTION 'a campaign closes once and never changes otherwise'
        USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
END
$refuse$;

-- The opening and the closing are written only with their event, by their author, in the same transaction; checked at the commit, since the event names the row the insert numbered.
CREATE FUNCTION public.refuse_campaign_without_event() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
DECLARE
    author bigint := CASE TG_OP WHEN 'INSERT' THEN NEW.opened_by ELSE NEW.closed_by END;
    written text := CASE TG_OP WHEN 'INSERT' THEN 'campaign_opened' ELSE 'campaign_closed' END;
BEGIN
    IF public.restore_window_is_open() THEN
        RETURN NULL;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM public.custody_event e
        WHERE e.item_kind = 'campaign' AND e.item_id = NEW.id AND e.step = written AND e.actor_person_id = author
            AND e.xmin = pg_catalog.pg_current_xact_id()::pg_catalog.xid AND e.occurred_at >= pg_catalog.transaction_timestamp()) THEN
        RAISE EXCEPTION 'a campaign is opened and closed only with the event, by its author, in the same transaction'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NULL;
END
$refuse$;

-- The people and the items of a campaign are written in the transaction that opens it, the people only among who annotates in the domain. Checked once per statement, since a campaign
-- takes every item of the domain.
CREATE FUNCTION public.refuse_late_campaign_member() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF public.restore_window_is_open() THEN
        RETURN NULL;
    END IF;

    IF EXISTS (SELECT 1 FROM added a WHERE NOT EXISTS (
        SELECT 1 FROM content.campaign c WHERE c.id = a.campaign_id AND c.closed_at IS NULL AND c.xmin = pg_catalog.pg_current_xact_id()::pg_catalog.xid)) THEN
        RAISE EXCEPTION 'the people and the items of a campaign are written only in the transaction that opens it'
            USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF TG_TABLE_NAME = 'campaign_person' THEN
        IF EXISTS (SELECT 1 FROM added a WHERE public.function_in(a.person_id, a.domain_id) IS DISTINCT FROM 'Anotação') THEN
            RAISE EXCEPTION 'a person of a campaign annotates in its domain'
                USING ERRCODE = 'CE007', CONSTRAINT = 'campaign_person_annotates', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
        END IF;
    END IF;

    RETURN NULL;
END
$refuse$;

CREATE TRIGGER campaign_is_of_the_curation BEFORE INSERT ON content.campaign FOR EACH ROW EXECUTE FUNCTION public.refuse_campaign_of_another();
CREATE TRIGGER campaign_closes_once BEFORE UPDATE OR DELETE ON content.campaign FOR EACH ROW EXECUTE FUNCTION public.refuse_campaign_change();
CREATE TRIGGER campaign_is_never_truncated BEFORE TRUNCATE ON content.campaign FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_campaign_change();
CREATE CONSTRAINT TRIGGER campaign_needs_event AFTER INSERT OR UPDATE ON content.campaign DEFERRABLE INITIALLY DEFERRED
    FOR EACH ROW EXECUTE FUNCTION public.refuse_campaign_without_event();
CREATE TRIGGER campaign_person_opens_with_it AFTER INSERT ON content.campaign_person REFERENCING NEW TABLE AS added FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_late_campaign_member();
CREATE TRIGGER campaign_person_never_changes BEFORE UPDATE OR DELETE ON content.campaign_person FOR EACH ROW EXECUTE FUNCTION public.refuse_campaign_change();
CREATE TRIGGER campaign_person_is_never_truncated BEFORE TRUNCATE ON content.campaign_person FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_campaign_change();
CREATE TRIGGER campaign_item_opens_with_it AFTER INSERT ON content.campaign_item REFERENCING NEW TABLE AS added FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_late_campaign_member();
CREATE TRIGGER campaign_item_never_changes BEFORE UPDATE OR DELETE ON content.campaign_item FOR EACH ROW EXECUTE FUNCTION public.refuse_campaign_change();
CREATE TRIGGER campaign_item_is_never_truncated BEFORE TRUNCATE ON content.campaign_item FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_campaign_change();
ALTER TABLE content.campaign ENABLE ALWAYS TRIGGER campaign_is_of_the_curation;
ALTER TABLE content.campaign ENABLE ALWAYS TRIGGER campaign_closes_once;
ALTER TABLE content.campaign ENABLE ALWAYS TRIGGER campaign_is_never_truncated;
ALTER TABLE content.campaign ENABLE ALWAYS TRIGGER campaign_needs_event;
ALTER TABLE content.campaign_person ENABLE ALWAYS TRIGGER campaign_person_opens_with_it;
ALTER TABLE content.campaign_person ENABLE ALWAYS TRIGGER campaign_person_never_changes;
ALTER TABLE content.campaign_person ENABLE ALWAYS TRIGGER campaign_person_is_never_truncated;
ALTER TABLE content.campaign_item ENABLE ALWAYS TRIGGER campaign_item_opens_with_it;
ALTER TABLE content.campaign_item ENABLE ALWAYS TRIGGER campaign_item_never_changes;
ALTER TABLE content.campaign_item ENABLE ALWAYS TRIGGER campaign_item_is_never_truncated;

-- Every annotation from now on is of a campaign and of the version it froze. The ones recorded before are of a trial and stay without one, and only they: the moment of the migration is
-- fixed in the check, so that a restore still puts them back.
ALTER TABLE content.annotation
    ADD COLUMN campaign_id bigint,
    ADD CONSTRAINT annotation_of_campaign FOREIGN KEY (campaign_id, domain_id, taxonomy_version) REFERENCES content.campaign (id, domain_id, taxonomy_version);

DO $required$
BEGIN
    EXECUTE pg_catalog.format(
        'ALTER TABLE content.annotation ADD CONSTRAINT annotation_campaign_required CHECK (campaign_id IS NOT NULL OR recorded_at < %L::timestamptz)', pg_catalog.now());
END
$required$;

CREATE INDEX annotation_by_campaign ON content.annotation (campaign_id, item_id);
GRANT INSERT (campaign_id) ON content.annotation TO app;

-- A labelled sequence is annotated on a span of it, with a campaign or without one. An annotation is recorded while its campaign is open, by a person of it and on an item of it, or on a
-- material that has one. The campaign is held while the transaction runs, so that a closing waits for the annotation or makes it run again and be refused.
CREATE FUNCTION public.refuse_annotation_outside_its_campaign() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF public.restore_window_is_open() THEN
        RETURN NEW;
    END IF;

    IF NEW.target_kind = 'item' AND EXISTS (
        SELECT 1 FROM content.item_listing l JOIN content.ingestion_batch b ON b.id = l.batch_id
        WHERE l.item_id = NEW.item_id AND coalesce(l.accommodated_into, b.declared_form) = 'labeled_sequence') THEN
        RAISE EXCEPTION 'a labelled sequence is annotated on a span of it'
            USING ERRCODE = 'CE007', CONSTRAINT = 'annotation_labeled_sequence_needs_span', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    -- An annotation without a campaign is the check's to refuse.
    IF NEW.campaign_id IS NULL THEN
        RETURN NEW;
    END IF;

    PERFORM 1 FROM content.campaign c WHERE c.id = NEW.campaign_id AND c.closed_at IS NULL FOR SHARE;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'an annotation is recorded while its campaign is open'
            USING ERRCODE = 'CE007', CONSTRAINT = 'annotation_of_open_campaign', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF NOT EXISTS (SELECT 1 FROM content.campaign_person p WHERE p.campaign_id = NEW.campaign_id AND p.person_id = NEW.author_id)
        OR NOT (CASE WHEN NEW.batch_id IS NULL
            THEN EXISTS (SELECT 1 FROM content.campaign_item i WHERE i.campaign_id = NEW.campaign_id AND i.item_id = NEW.item_id)
            ELSE EXISTS (SELECT 1 FROM content.item_listing l JOIN content.campaign_item i ON i.item_id = l.item_id WHERE l.batch_id = NEW.batch_id AND i.campaign_id = NEW.campaign_id) END) THEN
        RAISE EXCEPTION 'an annotation is by a person of its campaign, on an item of it'
            USING ERRCODE = 'CE007', CONSTRAINT = 'annotation_within_its_campaign', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

CREATE TRIGGER annotation_is_of_its_campaign BEFORE INSERT ON content.annotation FOR EACH ROW EXECUTE FUNCTION public.refuse_annotation_outside_its_campaign();
ALTER TABLE content.annotation ENABLE ALWAYS TRIGGER annotation_is_of_its_campaign;

-- The chain learns the campaign: opened and closed, always by a person, with the reason of an act and no reference.
-- Only the lists grow, from the 202612152300 (kinds of item) and the 202612181200 (steps).
ALTER TABLE public.custody_event
    DROP CONSTRAINT custody_event_item_kind_listed,
    DROP CONSTRAINT custody_event_step_listed,
    ADD CONSTRAINT custody_event_item_kind_listed CHECK (item_kind IN
        ('person', 'item_text', 'reversal_map', 'custody_chain', 'content_epoch', 'domain', 'sign_in_attempt', 'master_key', 'ingestion_batch', 'configuration_change',
         'sanitization_rerun', 'reversal_request', 'reversal_authorization', 'reversal_revelation', 'domain_grant', 'custodian', 'annotation', 'report', 'campaign')),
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
         'campaign_opened', 'campaign_closed')),
    ADD CONSTRAINT custody_event_campaign_shape CHECK (
        (step IN ('campaign_opened', 'campaign_closed')) = (item_kind = 'campaign')
        AND (item_kind <> 'campaign' OR (reason = 'administrative_act' AND actor_person_id IS NOT NULL AND corrects IS NULL AND reference IS NULL)));

-- Where the item of an event lives, as the 202612152300 had it, with the campaign.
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
           ('campaign', 'content.campaign', 'id', 'domain_id', true)
$sources$;

-- The load of a restore, as the 202612160000 had it, with the campaigns, their people and their items among the tables it puts back.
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
                              'content.campaign', 'content.campaign_person', 'content.campaign_item') THEN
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
