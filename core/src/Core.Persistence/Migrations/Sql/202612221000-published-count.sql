-- The last counts the progress published, of each batch and of each campaign, with the moment: the screen shows these and not the counts of the reading, and a count is replaced only when every
-- part stayed the same or changed by the limit (0088), so that two readings apart never give back a count hidden. Whole numbers only, never a word of the material.
SELECT public.create_content_table('published_count',
    $columns$batch_id bigint,
     campaign_id bigint,
     parts integer[] NOT NULL,
     published_at timestamptz NOT NULL DEFAULT pg_catalog.clock_timestamp(),
     CONSTRAINT published_count_of_one CHECK (pg_catalog.num_nonnulls(batch_id, campaign_id) = 1),
     CONSTRAINT published_count_once UNIQUE NULLS NOT DISTINCT (batch_id, campaign_id),
     CONSTRAINT published_count_of_batch FOREIGN KEY (batch_id, domain_id) REFERENCES content.ingestion_batch (id, domain_id),
     CONSTRAINT published_count_of_campaign FOREIGN KEY (campaign_id, domain_id) REFERENCES content.campaign (id, domain_id),
     CONSTRAINT published_count_parts CHECK (pg_catalog.cardinality(parts) > 0 AND 0 <= ALL (parts) AND pg_catalog.array_position(parts, NULL) IS NULL)$columns$);

-- The moment is not the application's to write.
GRANT SELECT ON content.published_count TO app;
GRANT INSERT (domain_id, batch_id, campaign_id, parts) ON content.published_count TO app;
GRANT UPDATE (parts) ON content.published_count TO app;

CREATE FUNCTION public.stamp_published_count() RETURNS trigger
LANGUAGE plpgsql
AS $stamp$
BEGIN
    -- A restore puts the moment back as it was copied.
    IF NOT public.restore_window_is_open() THEN
        NEW.published_at := pg_catalog.clock_timestamp();
    END IF;

    RETURN NEW;
END
$stamp$;

CREATE FUNCTION public.refuse_published_count_removal() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    RAISE EXCEPTION 'a published count is replaced and never removed'
        USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
END
$refuse$;

CREATE TRIGGER published_count_stamped BEFORE INSERT OR UPDATE ON content.published_count FOR EACH ROW EXECUTE FUNCTION public.stamp_published_count();
CREATE TRIGGER published_count_never_removed BEFORE DELETE ON content.published_count FOR EACH ROW EXECUTE FUNCTION public.refuse_published_count_removal();
CREATE TRIGGER published_count_never_truncated BEFORE TRUNCATE ON content.published_count FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_published_count_removal();
ALTER TABLE content.published_count ENABLE ALWAYS TRIGGER published_count_stamped;
ALTER TABLE content.published_count ENABLE ALWAYS TRIGGER published_count_never_removed;
ALTER TABLE content.published_count ENABLE ALWAYS TRIGGER published_count_never_truncated;

-- The load of a restore, as the 202612212000 had it, with the published counts among the tables it puts back.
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
                              'content.campaign', 'content.campaign_person', 'content.campaign_item', 'content.divergence', 'content.resolution', 'content.measurement', 'content.published_count') THEN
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
