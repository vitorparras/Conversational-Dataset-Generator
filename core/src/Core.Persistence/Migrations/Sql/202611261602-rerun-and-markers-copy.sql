-- The copy carries the markers held, the markers of each item and the rerun of the sanitization (issue 953), and the load puts them back while the window of the restore is open, the
-- one time a marker comes back to an item without the item or the event of its rerun in the transaction of the load. The markers held and the rerun refuse no row the copy holds; a
-- rerun under way comes back as the copy had it, and goes on as after a worker that died. Every other clause is the one of the 202611251500 and of the 202611261601, as it was.
CREATE OR REPLACE FUNCTION public.refuse_item_marker_outside_its_path() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF TG_OP = 'INSERT' AND public.restore_window_is_open() THEN
        RETURN NEW;
    END IF;

    -- A row of a domain other than the declared one, or with none declared (a row of no domain included), is the row policy's to refuse, with its own refusal.
    IF TG_OP = 'INSERT' AND (public.declared_domain() IS NULL OR NEW.domain_id IS DISTINCT FROM public.declared_domain()) THEN
        RETURN NEW;
    END IF;

    IF TG_OP = 'INSERT' AND NOT (public.custody_event_of_this_transaction('item_text', NEW.item_id, 'item_resanitized')
        OR EXISTS (SELECT 1 FROM content.item_text i WHERE i.id = NEW.item_id AND i.domain_id = NEW.domain_id AND i.xmin = pg_catalog.pg_current_xact_id()::pg_catalog.xid)) THEN
        RAISE EXCEPTION 'the markers of an item are written with the item or with the event of its rerun, in the same transaction'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF TG_OP = 'INSERT' AND NOT EXISTS (
        SELECT 1 FROM content.marker_in_use u JOIN content.item_text i ON i.batch_id = u.batch_id AND i.domain_id = u.domain_id
        WHERE u.marker = NEW.marker AND u.domain_id = NEW.domain_id AND i.id = NEW.item_id) THEN
        RAISE EXCEPTION 'a marker new to an item is one its batch holds'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF TG_OP = 'INSERT' AND EXISTS (SELECT 1 FROM content.item_marker m WHERE m.marker = NEW.marker AND m.domain_id = NEW.domain_id AND m.item_id <> NEW.item_id)
        AND NOT EXISTS (SELECT 1 FROM content.item_text i JOIN content.ingestion_batch b ON b.id = i.batch_id AND b.domain_id = i.domain_id
                        WHERE i.id = NEW.item_id AND i.domain_id = NEW.domain_id AND b.declared_form = 'conversation') THEN
        RAISE EXCEPTION 'a marker of an item outside a conversation is held by no other item'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF TG_OP = 'DELETE' AND NOT (public.custody_event_of_this_transaction('item_text', OLD.item_id, 'item_emptied')
        OR public.custody_event_of_this_transaction('item_text', OLD.item_id, 'item_resanitized')
        OR EXISTS (SELECT 1 FROM content.item_text i JOIN content.ingestion_batch b ON b.id = i.batch_id AND b.domain_id = i.domain_id
                   WHERE i.id = OLD.item_id AND i.domain_id = OLD.domain_id AND b.state = 'rejected'
                     AND public.batch_event_of_this_transaction(b.id, 'batch_closed', 'batch_rejected', b.motive))) THEN
        RAISE EXCEPTION 'the markers of an item go only with the event of its emptying or of its rerun, or with its batch rejected, in the same transaction'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF TG_OP = 'DELETE' THEN
        RETURN OLD;
    END IF;

    RETURN NEW;
END
$refuse$;

-- The load of a restore puts the markers and the rerun back, each marker held before the items that hold it and each request before its items (the 202611261601 as it was, with the
-- four tables among the ones it accepts).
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
                              'content.reversal_map', 'content.item_emptied', 'content.replication_occurrence', 'content.replication_mark', 'content.marker_in_use',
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
