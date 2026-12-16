-- The doubts about a term: who annotates points at a word of the text they read, and who curates the domain answers with an entry of the glossary. The row keeps the word, sealed with the
-- key of the row, and the item it came from. When the pseudonymized text of the item changes, the word may be what was taken out of it: it goes with its key, and only that the doubt was
-- raised stays.
SELECT public.create_content_table('glossary_doubt',
    $columns$item_id bigint NOT NULL,
     term bytea,
     dek_epoch integer,
     dek_wrapped bytea,
     raised_by bigint NOT NULL REFERENCES public.person (id),
     raised_at timestamptz NOT NULL DEFAULT pg_catalog.clock_timestamp(),
     answered_by bigint,
     CONSTRAINT glossary_doubt_key CHECK (dek_epoch > 0),
     CONSTRAINT glossary_doubt_goes_whole CHECK ((term IS NULL) = (dek_epoch IS NULL) AND (term IS NULL) = (dek_wrapped IS NULL)),
     CONSTRAINT glossary_doubt_of_item FOREIGN KEY (item_id, domain_id) REFERENCES content.item_text (id, domain_id),
     CONSTRAINT glossary_doubt_answered_in_the_domain FOREIGN KEY (answered_by, domain_id) REFERENCES content.glossary_entry (id, domain_id)$columns$);

CREATE INDEX glossary_doubt_by_item ON content.glossary_doubt (item_id);

COMMENT ON COLUMN content.glossary_doubt.term IS 'protected:texto-bruto';
COMMENT ON COLUMN content.glossary_doubt.dek_wrapped IS 'protected:texto-bruto';

-- The moment is not the application's to write, and neither is the term after the doubt was raised.
GRANT SELECT ON content.glossary_doubt TO app;
GRANT INSERT (domain_id, item_id, term, dek_epoch, dek_wrapped, raised_by) ON content.glossary_doubt TO app;
GRANT UPDATE (dek_epoch, dek_wrapped, answered_by) ON content.glossary_doubt TO app;

-- A doubt is read by who curates the domain and by a work of the system; not even who raised it reads it back.
CREATE POLICY glossary_doubt_of_the_curation ON content.glossary_doubt AS RESTRICTIVE FOR SELECT
    USING ((SELECT pg_catalog.current_setting('app.actor', true) LIKE 'system:_%'
        OR public.function_in(public.declared_person(), public.declared_domain()) IS NOT DISTINCT FROM 'Curadoria do acervo'));

-- Only who annotates in the domain raises a doubt, in their own name, and it is born open and with its term.
CREATE FUNCTION public.refuse_glossary_doubt_of_another() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    -- A row of a domain other than the declared one, or with none declared, is the row policy's to refuse, with its own refusal.
    IF public.restore_window_is_open() OR public.declared_domain() IS NULL OR NEW.domain_id IS DISTINCT FROM public.declared_domain() THEN
        RETURN NEW;
    END IF;

    IF NEW.term IS NULL OR NEW.answered_by IS NOT NULL OR NEW.raised_by IS DISTINCT FROM public.declared_person()
        OR public.function_in(NEW.raised_by, NEW.domain_id) IS DISTINCT FROM 'Anotação' THEN
        RAISE EXCEPTION 'a doubt is raised by who annotates in the domain, in their own name, with its term, and is born open'
            USING ERRCODE = 'CE007', CONSTRAINT = 'glossary_doubt_by_who_annotates', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

-- What changes of a doubt: the term and its key go together, the curation answers it once, and the key is wrapped again with the event of the rotation or of the rewrap.
CREATE FUNCTION public.refuse_glossary_doubt_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF TG_OP = 'UPDATE' THEN
        IF (NEW.id, NEW.domain_id, NEW.item_id, NEW.raised_by, NEW.raised_at) IS NOT DISTINCT FROM (OLD.id, OLD.domain_id, OLD.item_id, OLD.raised_by, OLD.raised_at) THEN
            IF NEW.term IS NULL AND NEW.answered_by IS NOT DISTINCT FROM OLD.answered_by THEN
                RETURN NEW;
            END IF;

            IF OLD.answered_by IS NULL AND NEW.answered_by IS NOT NULL
                AND (NEW.term, NEW.dek_epoch, NEW.dek_wrapped) IS NOT DISTINCT FROM (OLD.term, OLD.dek_epoch, OLD.dek_wrapped) THEN
                IF public.function_in(public.declared_person(), NEW.domain_id) IS DISTINCT FROM 'Curadoria do acervo' THEN
                    RAISE EXCEPTION 'a doubt is answered by who curates the domain'
                        USING ERRCODE = 'CE007', CONSTRAINT = 'glossary_doubt_answered_by_the_curation', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
                END IF;

                RETURN NEW;
            END IF;

            IF (NEW.term, NEW.answered_by) IS NOT DISTINCT FROM (OLD.term, OLD.answered_by) THEN
                IF NOT (public.custody_event_of_this_transaction('content_epoch', NEW.dek_epoch, 'epoch_rotated')
                    OR (NEW.dek_epoch = OLD.dek_epoch AND public.custody_event_of_this_transaction('domain', NEW.domain_id, 'domain_rewrapped'))) THEN
                    RAISE EXCEPTION 'a key is wrapped again only with the event of the rotation or of the rewrap in the same transaction'
                        USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
                END IF;

                RETURN NEW;
            END IF;
        END IF;
    END IF;

    RAISE EXCEPTION 'a doubt is answered once, loses its term when the text changes, and never changes otherwise'
        USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
END
$refuse$;

CREATE TRIGGER glossary_doubt_is_of_who_annotates BEFORE INSERT ON content.glossary_doubt FOR EACH ROW EXECUTE FUNCTION public.refuse_glossary_doubt_of_another();
CREATE TRIGGER glossary_doubt_change_is_bounded BEFORE UPDATE ON content.glossary_doubt FOR EACH ROW EXECUTE FUNCTION public.refuse_glossary_doubt_change();
CREATE TRIGGER glossary_doubt_is_never_removed BEFORE DELETE ON content.glossary_doubt FOR EACH ROW EXECUTE FUNCTION public.refuse_glossary_doubt_change();
CREATE TRIGGER glossary_doubts_are_never_emptied BEFORE TRUNCATE ON content.glossary_doubt FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_glossary_doubt_change();
ALTER TABLE content.glossary_doubt ENABLE ALWAYS TRIGGER glossary_doubt_is_of_who_annotates;
ALTER TABLE content.glossary_doubt ENABLE ALWAYS TRIGGER glossary_doubt_change_is_bounded;
ALTER TABLE content.glossary_doubt ENABLE ALWAYS TRIGGER glossary_doubt_is_never_removed;
ALTER TABLE content.glossary_doubt ENABLE ALWAYS TRIGGER glossary_doubts_are_never_emptied;

-- The text of an item that changes, emptied or written again, takes with it the term and the key of every doubt raised on it, answered or not, in the same transaction. It reaches the doubts
-- as the mark of the stale annotations does.
CREATE FUNCTION public.clear_glossary_doubts() RETURNS trigger
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog
AS $clear$
DECLARE
    declared text := coalesce(pg_catalog.current_setting('app.actor', true), '');
BEGIN
    PERFORM pg_catalog.set_config('app.event_domain_probe', t.token::text, true) FROM public.event_domain_probe t;
    PERFORM pg_catalog.set_config('app.actor', 'system:event_domain', true);
    UPDATE content.glossary_doubt d SET term = NULL, dek_epoch = NULL, dek_wrapped = NULL WHERE d.item_id = NEW.id AND d.domain_id = NEW.domain_id AND d.dek_epoch IS NOT NULL;
    PERFORM pg_catalog.set_config('app.event_domain_probe', '', true);
    PERFORM pg_catalog.set_config('app.actor', declared, true);
    RETURN NULL;
END
$clear$;
REVOKE ALL ON FUNCTION public.clear_glossary_doubts() FROM PUBLIC;

CREATE TRIGGER item_text_change_clears_the_doubts AFTER UPDATE ON content.item_text
    FOR EACH ROW WHEN (OLD.pseudonymized_text IS DISTINCT FROM NEW.pseudonymized_text) EXECUTE FUNCTION public.clear_glossary_doubts();
ALTER TABLE content.item_text ENABLE ALWAYS TRIGGER item_text_change_clears_the_doubts;

-- The load of a restore, as the 202612152300 had it, with the doubts among the tables it puts back.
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
                              'content.glossary_entry', 'content.personal_data_report', 'content.glossary_doubt') THEN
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
