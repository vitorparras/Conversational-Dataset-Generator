-- What the list of the stock shows of each item (issue 611): its batch, the moment it came in and the form it was accommodated into, beside the item and never a word of its material. The list
-- reads this table and not the table of the texts: a read of content.item_text by the application means a read of a text, and the audit of the server (#60) counts it as that, as it does for the
-- items emptied (0016). The row is written by the database in the very insert of the item (the function runs as its owner, so that the application has no INSERT, UPDATE or DELETE on the table)
-- and never changes, since none of the four columns of an item ever does (0035, 0045); it goes with the item when the rejection of its batch removes it.
SELECT public.create_content_table('item_listing',
    $columns$item_id bigint NOT NULL,
     batch_id bigint NOT NULL,
     recorded_at timestamptz NOT NULL,
     accommodated_into text,
     CONSTRAINT item_listing_item UNIQUE (item_id),
     CONSTRAINT item_listing_item_fkey FOREIGN KEY (item_id, domain_id) REFERENCES content.item_text (id, domain_id) ON DELETE CASCADE$columns$);
GRANT SELECT ON content.item_listing TO app;

-- The load of a restore puts the rows back from the copy, right after the items, so the insert of an item in the restore window writes none.
CREATE FUNCTION public.record_item_listing() RETURNS trigger
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog
AS $record$
BEGIN
    IF NOT public.restore_window_is_open() THEN
        INSERT INTO content.item_listing (domain_id, item_id, batch_id, recorded_at, accommodated_into)
        VALUES (NEW.domain_id, NEW.id, NEW.batch_id, NEW.recorded_at, NEW.accommodated_into)
        ON CONFLICT (item_id) DO NOTHING;
    END IF;

    RETURN NULL;
END
$record$;

CREATE TRIGGER item_listing_is_recorded AFTER INSERT ON content.item_text FOR EACH ROW EXECUTE FUNCTION public.record_item_listing();
ALTER TABLE content.item_text ENABLE ALWAYS TRIGGER item_listing_is_recorded;

-- The items written before this step get their row here. The row policy is lifted for the owner only while the migration looks at every domain, in this transaction.
ALTER TABLE content.item_text NO FORCE ROW LEVEL SECURITY;
ALTER TABLE content.item_listing NO FORCE ROW LEVEL SECURITY;
INSERT INTO content.item_listing (domain_id, item_id, batch_id, recorded_at, accommodated_into)
    SELECT domain_id, id, batch_id, recorded_at, accommodated_into FROM content.item_text ORDER BY id;
ALTER TABLE content.item_listing FORCE ROW LEVEL SECURITY;
ALTER TABLE content.item_text FORCE ROW LEVEL SECURITY;

-- The load of a restore puts the rows of the list back right after the items (the 202612061400 as it was, with the table among the ones it accepts).
CREATE OR REPLACE FUNCTION public.restore_load(table_name text, rows jsonb) RETURNS bigint LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $load$
DECLARE
    target regclass;
    declared integer;
    part bigint;
    loaded bigint := 0;
BEGIN
    PERFORM public.restore_require_open();
    BEGIN
        IF table_name NOT IN ('public.domain', 'public.derivation_label', 'public.derivation_label_revocation', 'public.person', 'public.person_change', 'public.person_credential', 'public.domain_grant',
                              'public.sign_in_attempt', 'public.configuration_change', 'content.ingestion_batch', 'content.batch_origin', 'content.sanitization_version', 'content.item_text',
                              'content.item_listing', 'content.item_cleared', 'content.reversal_map', 'content.item_emptied', 'content.replication_occurrence', 'content.replication_mark',
                              'content.marker_in_use', 'content.item_marker', 'content.sanitization_rerun', 'content.sanitization_rerun_item', 'content.date_shift',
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
