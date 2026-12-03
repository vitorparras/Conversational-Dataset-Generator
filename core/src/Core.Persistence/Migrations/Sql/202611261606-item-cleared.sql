-- An item is cleared for the version of the sanitizer it was written with: the clearance is written in the transaction that writes the text, and a change of the text takes it
-- away. This step clears nothing, so an item written before it has no clearance until it is written again (a rerun that changes its text or writes it under another version of the steps); an item with no version is never cleared. The load of a restore puts
-- the clearances back.
SELECT public.create_content_table('item_cleared',
    $columns$item_id bigint NOT NULL,
     version text NOT NULL CHECK (version ~ '^[0-9a-f]{64}$'),
     cleared_at timestamptz NOT NULL DEFAULT now(),
     CONSTRAINT item_cleared_item FOREIGN KEY (item_id, domain_id) REFERENCES content.item_text (id, domain_id) ON DELETE CASCADE,
     CONSTRAINT item_cleared_once UNIQUE (item_id)$columns$);

GRANT SELECT, INSERT ON content.item_cleared TO PUBLIC;
GRANT DELETE ON content.item_cleared TO app;

CREATE FUNCTION public.refuse_item_cleared_outside_its_write() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    -- The load of a restore puts the clearances back; a row of a domain other than the declared one is the row policy's to refuse.
    IF public.restore_window_is_open() OR public.declared_domain() IS NULL OR NEW.domain_id IS DISTINCT FROM public.declared_domain()
        OR EXISTS (SELECT 1 FROM content.item_text i WHERE i.id = NEW.item_id AND i.domain_id = NEW.domain_id AND i.emptied_at IS NULL
                   AND i.sanitization_version = NEW.version AND i.xmin = pg_catalog.pg_current_xact_id()::pg_catalog.xid) THEN
        RETURN NEW;
    END IF;

    RAISE EXCEPTION 'an item is cleared for the version it holds, in the transaction that writes its text'
        USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
END
$refuse$;

CREATE FUNCTION public.withhold_changed_item() RETURNS trigger
LANGUAGE plpgsql
AS $withhold$
BEGIN
    DELETE FROM content.item_cleared c WHERE c.item_id = NEW.id AND c.domain_id = NEW.domain_id;
    RETURN NULL;
END
$withhold$;

CREATE TRIGGER item_cleared_with_its_write BEFORE INSERT ON content.item_cleared FOR EACH ROW EXECUTE FUNCTION public.refuse_item_cleared_outside_its_write();
CREATE TRIGGER item_text_change_withholds AFTER UPDATE OF sanitized_text, pseudonymized_text, sanitization_version, sanitization_trail ON content.item_text
    FOR EACH ROW EXECUTE FUNCTION public.withhold_changed_item();
ALTER TABLE content.item_cleared ENABLE ALWAYS TRIGGER item_cleared_with_its_write;
ALTER TABLE content.item_text ENABLE ALWAYS TRIGGER item_text_change_withholds;

-- The load of a restore puts the clearances back right after the items (the 202611261602 as it was, with the table among the ones it accepts).
CREATE OR REPLACE FUNCTION public.restore_load(table_name text, rows jsonb) RETURNS bigint LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $load$
DECLARE
    target regclass;
    declared integer;
    part bigint;
    loaded bigint := 0;
BEGIN
    PERFORM public.restore_require_open();
    BEGIN
        IF table_name NOT IN ('public.domain', 'public.derivation_label', 'public.derivation_label_revocation', 'public.person', 'public.person_change', 'public.person_credential',
                              'public.sign_in_attempt', 'public.configuration_change', 'content.ingestion_batch', 'content.batch_origin', 'content.sanitization_version', 'content.item_text',
                              'content.item_cleared', 'content.reversal_map', 'content.item_emptied', 'content.replication_occurrence', 'content.replication_mark', 'content.marker_in_use',
                              'content.item_marker', 'content.sanitization_rerun', 'content.sanitization_rerun_item', 'content.date_shift',
                              'content.reversal_request', 'content.reversal_authorization', 'content.reversal_revelation') THEN
            RAISE EXCEPTION 'the table is not one the load puts back' USING ERRCODE = 'CE005';
        END IF;

        target := table_name::regclass;
        IF table_name LIKE 'content.%' THEN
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

    RETURN loaded;
END
$load$;
