-- An annotation of a span points to words by their place, so a text that changes leaves it pointing to other words: the annotation is never changed nor moved, and a mark beside it
-- says it is stale. The mark is written by the database at the change, whoever changes the text, and by nothing else: the rerun and the emptying already have their event in the
-- chain, and the mark only follows from them. No word of the span is kept, nor a digest of it, since a short span has a digest anyone can guess.
SELECT public.create_content_table('annotation_stale',
    $columns$annotation_id bigint NOT NULL,
     marked_at timestamp with time zone NOT NULL DEFAULT pg_catalog.now(),
     CONSTRAINT annotation_stale_once UNIQUE (annotation_id),
     CONSTRAINT annotation_stale_of_annotation FOREIGN KEY (annotation_id, domain_id) REFERENCES content.annotation (id, domain_id)$columns$);

GRANT SELECT ON content.annotation_stale TO app;

-- The mark is reached only by who reaches its annotation, so it tells no one that another annotated the item.
CREATE POLICY annotation_stale_as_its_annotation ON content.annotation_stale AS RESTRICTIVE FOR SELECT
    USING (EXISTS (SELECT 1 FROM content.annotation a WHERE a.id = annotation_id));

CREATE TRIGGER annotation_stale_is_written_once BEFORE UPDATE OR DELETE ON content.annotation_stale FOR EACH ROW EXECUTE FUNCTION public.refuse_annotation_change();
CREATE TRIGGER annotation_stale_is_never_truncated BEFORE TRUNCATE ON content.annotation_stale FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_annotation_change();
ALTER TABLE content.annotation_stale ENABLE ALWAYS TRIGGER annotation_stale_is_written_once;
ALTER TABLE content.annotation_stale ENABLE ALWAYS TRIGGER annotation_stale_is_never_truncated;

-- Marks every annotation of a span of the item whose text changed. Who changes the text, such as the curator who empties it, reaches none of them by the policy, so they are read
-- past it by the probe of the owner, in the domain the change declared, which is given back as it was. The text is compared sealed: the same words sealed again mark it too, which
-- refuses a span that still holds and never gives the wrong words.
CREATE FUNCTION public.mark_annotation_stale() RETURNS trigger
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog
AS $mark$
DECLARE
    declared text := coalesce(pg_catalog.current_setting('app.actor', true), '');
BEGIN
    PERFORM pg_catalog.set_config('app.event_domain_probe', t.token::text, true) FROM public.event_domain_probe t;
    PERFORM pg_catalog.set_config('app.actor', 'system:event_domain', true);
    INSERT INTO content.annotation_stale (domain_id, annotation_id)
    SELECT a.domain_id, a.id FROM content.annotation a
    WHERE a.item_id = NEW.id AND a.domain_id = NEW.domain_id AND a.target_kind = 'span'
        AND NOT EXISTS (SELECT 1 FROM content.annotation_stale s WHERE s.annotation_id = a.id);
    PERFORM pg_catalog.set_config('app.event_domain_probe', '', true);
    PERFORM pg_catalog.set_config('app.actor', declared, true);
    RETURN NULL;
END
$mark$;

REVOKE ALL ON FUNCTION public.mark_annotation_stale() FROM PUBLIC;

CREATE TRIGGER annotation_stale_when_text_changes AFTER UPDATE ON content.item_text
    FOR EACH ROW WHEN (OLD.pseudonymized_text IS DISTINCT FROM NEW.pseudonymized_text) EXECUTE FUNCTION public.mark_annotation_stale();
ALTER TABLE content.item_text ENABLE ALWAYS TRIGGER annotation_stale_when_text_changes;

-- The unit of the limits, by the name the core gives it; no span was written before this one.
ALTER TABLE content.annotation
    DROP CONSTRAINT annotation_target,
    ADD CONSTRAINT annotation_target CHECK (
        (target_kind = 'item' AND item_id IS NOT NULL AND batch_id IS NULL AND num_nonnulls(span_start, span_end, span_unit) = 0)
        OR (target_kind = 'batch' AND batch_id IS NOT NULL AND item_id IS NULL AND num_nonnulls(span_start, span_end, span_unit) = 0)
        OR (target_kind = 'span' AND item_id IS NOT NULL AND batch_id IS NULL AND num_nonnulls(span_start, span_end, span_unit) = 3
            AND span_unit = 'code-point' AND span_start >= 0 AND span_start < span_end));

-- The load of a restore, as the 202612151000 had it, with the marks of the stale annotations among the tables it puts back.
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
                              'content.taxonomy_version', 'content.annotation', 'content.annotation_stale', 'content.assignment') THEN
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
