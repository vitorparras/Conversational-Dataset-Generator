-- The decisions of criterion of a domain: the question, what was decided and why, each sealed with the key of the row. A decision holds from the moment the database writes it. Nothing
-- changes one after: a decision that replaces another is a row of its own that names it, and the one replaced stays.
SELECT public.create_content_table('criterion_decision',
    $columns$question bytea NOT NULL,
     decision bytea NOT NULL,
     rationale bytea NOT NULL,
     dek_epoch integer NOT NULL,
     dek_wrapped bytea NOT NULL,
     decided_by bigint NOT NULL REFERENCES public.person (id),
     decided_at timestamptz NOT NULL DEFAULT pg_catalog.clock_timestamp(),
     replaces bigint,
     CONSTRAINT criterion_decision_key CHECK (dek_epoch > 0),
     CONSTRAINT criterion_decision_replaces_an_earlier CHECK (replaces < id),
     CONSTRAINT criterion_decision_id_domain UNIQUE (id, domain_id),
     CONSTRAINT criterion_decision_replaced_once UNIQUE (replaces),
     CONSTRAINT criterion_decision_replaces_of_the_domain FOREIGN KEY (replaces, domain_id) REFERENCES content.criterion_decision (id, domain_id)$columns$);

COMMENT ON COLUMN content.criterion_decision.question IS 'protected:texto-bruto';
COMMENT ON COLUMN content.criterion_decision.decision IS 'protected:texto-bruto';
COMMENT ON COLUMN content.criterion_decision.rationale IS 'protected:texto-bruto';
COMMENT ON COLUMN content.criterion_decision.dek_wrapped IS 'protected:texto-bruto';

-- A decision never changes: only the key that wraps its text is wrapped again, and only with the event of the rotation or of the rewrap in the same transaction.
CREATE FUNCTION public.refuse_criterion_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF TG_OP <> 'UPDATE' THEN
        RAISE EXCEPTION 'a decision of criterion is never removed: another one replaces it'
            USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF (NEW.id, NEW.domain_id, NEW.question, NEW.decision, NEW.rationale, NEW.decided_by, NEW.decided_at, NEW.replaces)
        IS DISTINCT FROM (OLD.id, OLD.domain_id, OLD.question, OLD.decision, OLD.rationale, OLD.decided_by, OLD.decided_at, OLD.replaces) THEN
        RAISE EXCEPTION 'a decision of criterion never changes: another one replaces it'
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

-- Only who curates the domain decides, in their own name.
CREATE FUNCTION public.refuse_criterion_of_another() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    -- A row of a domain other than the declared one, or with none declared, is the row policy's to refuse, with its own refusal.
    IF public.restore_window_is_open() OR public.declared_domain() IS NULL OR NEW.domain_id IS DISTINCT FROM public.declared_domain() THEN
        RETURN NEW;
    END IF;

    IF NEW.decided_by IS DISTINCT FROM public.declared_person() OR public.function_in(NEW.decided_by, NEW.domain_id) IS DISTINCT FROM 'Curadoria do acervo' THEN
        RAISE EXCEPTION 'a criterion is decided by who curates the domain, in their own name'
            USING ERRCODE = 'CE007', CONSTRAINT = 'criterion_decided_by_the_curation', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

CREATE TRIGGER criterion_decision_change_is_bounded BEFORE UPDATE ON content.criterion_decision FOR EACH ROW EXECUTE FUNCTION public.refuse_criterion_change();
CREATE TRIGGER criterion_decision_is_never_removed BEFORE DELETE ON content.criterion_decision FOR EACH ROW EXECUTE FUNCTION public.refuse_criterion_change();
CREATE TRIGGER criterion_decisions_are_never_emptied BEFORE TRUNCATE ON content.criterion_decision FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_criterion_change();
CREATE TRIGGER criterion_decision_is_of_the_curation BEFORE INSERT ON content.criterion_decision FOR EACH ROW EXECUTE FUNCTION public.refuse_criterion_of_another();
ALTER TABLE content.criterion_decision ENABLE ALWAYS TRIGGER criterion_decision_change_is_bounded;
ALTER TABLE content.criterion_decision ENABLE ALWAYS TRIGGER criterion_decision_is_never_removed;
ALTER TABLE content.criterion_decision ENABLE ALWAYS TRIGGER criterion_decisions_are_never_emptied;
ALTER TABLE content.criterion_decision ENABLE ALWAYS TRIGGER criterion_decision_is_of_the_curation;

-- The moment is not the application's to write.
GRANT SELECT ON content.criterion_decision TO app;
GRANT INSERT (domain_id, question, decision, rationale, dek_epoch, dek_wrapped, decided_by, replaces) ON content.criterion_decision TO app;
GRANT UPDATE (dek_epoch, dek_wrapped) ON content.criterion_decision TO app;

-- The load of a restore, as the 202612151100 had it, with the decisions of criterion among the tables it puts back.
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
                              'content.taxonomy_version', 'content.annotation', 'content.annotation_stale', 'content.assignment', 'content.criterion_decision') THEN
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
