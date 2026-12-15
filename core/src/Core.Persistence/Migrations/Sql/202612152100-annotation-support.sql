-- What in the text supported an annotation (requirement 024): spans of the messages the person read, each by its limits in code points, tied to the annotation and never to the item, so
-- that two people mark the same message without seeing the marking of each other. An annotation that marked none says so, in a column of its own, and the absence of a span is never read
-- as it. A span whose text changed points to other words, so it keeps its limits and is marked stale, as the annotation of a span is. No word of the span is kept.
SELECT public.create_content_table('annotation_support',
    $columns$annotation_id bigint NOT NULL,
     item_id bigint NOT NULL,
     span_start integer NOT NULL,
     span_end integer NOT NULL,
     span_unit text NOT NULL,
     stale_at timestamp with time zone,
     CONSTRAINT annotation_support_once UNIQUE (annotation_id, item_id, span_start, span_end),
     CONSTRAINT annotation_support_of_annotation FOREIGN KEY (annotation_id, domain_id) REFERENCES content.annotation (id, domain_id),
     CONSTRAINT annotation_support_of_item FOREIGN KEY (item_id, domain_id) REFERENCES content.item_text (id, domain_id),
     CONSTRAINT annotation_support_limits CHECK (span_unit = 'code-point' AND span_start >= 0 AND span_start < span_end)$columns$);

CREATE INDEX annotation_support_by_item ON content.annotation_support (item_id);

GRANT SELECT ON content.annotation_support TO app;
GRANT INSERT (domain_id, annotation_id, item_id, span_start, span_end, span_unit) ON content.annotation_support TO app;

-- The support is reached only by who reaches its annotation: the author, and who arbitrates once the item is closed.
CREATE POLICY annotation_support_as_its_annotation ON content.annotation_support AS RESTRICTIVE FOR SELECT
    USING (EXISTS (SELECT 1 FROM content.annotation a WHERE a.id = annotation_id));

-- Written once with its annotation: the one change is the mark of the text that changed, put once.
CREATE TRIGGER annotation_support_is_written_once BEFORE DELETE ON content.annotation_support FOR EACH ROW EXECUTE FUNCTION public.refuse_annotation_change();
CREATE TRIGGER annotation_support_is_only_marked_stale BEFORE UPDATE ON content.annotation_support
    FOR EACH ROW WHEN (OLD.stale_at IS NOT NULL OR NEW.stale_at IS NULL
        OR (OLD.id, OLD.domain_id, OLD.annotation_id, OLD.item_id, OLD.span_start, OLD.span_end, OLD.span_unit)
            IS DISTINCT FROM (NEW.id, NEW.domain_id, NEW.annotation_id, NEW.item_id, NEW.span_start, NEW.span_end, NEW.span_unit))
    EXECUTE FUNCTION public.refuse_annotation_change();
CREATE TRIGGER annotation_support_is_never_truncated BEFORE TRUNCATE ON content.annotation_support FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_annotation_change();
ALTER TABLE content.annotation_support ENABLE ALWAYS TRIGGER annotation_support_is_written_once;
ALTER TABLE content.annotation_support ENABLE ALWAYS TRIGGER annotation_support_is_only_marked_stale;
ALTER TABLE content.annotation_support ENABLE ALWAYS TRIGGER annotation_support_is_never_truncated;

-- Whether the support is the whole the annotation is of. Who did not decide, and who annotated a span, which already says its words, marked nothing beside it. What was recorded before
-- this migration said neither, and stays null: the moment is fixed in the check, so that a copy taken before it is still put back by a restore.
ALTER TABLE content.annotation
    ADD COLUMN support_whole boolean,
    ADD CONSTRAINT annotation_support_of_a_decision CHECK (support_whole IS NOT FALSE OR (outcome = 'decided' AND target_kind <> 'span'));

DO $required$
BEGIN
    EXECUTE pg_catalog.format(
        'ALTER TABLE content.annotation ADD CONSTRAINT annotation_support_required CHECK (support_whole IS NOT NULL OR recorded_at < %L::timestamptz)', pg_catalog.now());
END
$required$;

GRANT INSERT (support_whole) ON content.annotation TO app;

-- A span of the support is written in the transaction of its annotation, when that one says it has spans, and of a message of its target. It is judged after the row policy and the keys,
-- which refuse first what they refuse. The load of a restore puts back what was judged when it was written.
CREATE FUNCTION public.refuse_support_outside_its_annotation() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF public.restore_window_is_open() THEN
        RETURN NULL;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM content.annotation a
        WHERE a.id = NEW.annotation_id AND a.domain_id = NEW.domain_id AND NOT a.support_whole AND a.xmin = pg_catalog.pg_current_xact_id()::pg_catalog.xid
            AND (a.item_id = NEW.item_id OR EXISTS (SELECT 1 FROM content.item_listing l WHERE l.batch_id = a.batch_id AND l.item_id = NEW.item_id))) THEN
        RAISE EXCEPTION 'a span of the support is written with its annotation and is of a message of its target'
            USING ERRCODE = 'CE007', CONSTRAINT = 'annotation_support_of_its_target', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NULL;
END
$refuse$;

CREATE TRIGGER annotation_support_is_of_its_annotation AFTER INSERT ON content.annotation_support FOR EACH ROW EXECUTE FUNCTION public.refuse_support_outside_its_annotation();
ALTER TABLE content.annotation_support ENABLE ALWAYS TRIGGER annotation_support_is_of_its_annotation;

-- An annotation that says it has spans has at least one, checked at the commit, since the spans name the row the insert numbered.
CREATE FUNCTION public.refuse_annotation_without_its_support() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF NOT public.restore_window_is_open() AND NOT EXISTS (SELECT 1 FROM content.annotation_support s WHERE s.annotation_id = NEW.id) THEN
        RAISE EXCEPTION 'an annotation that does not say its support is the whole has the spans of it'
            USING ERRCODE = 'CE007', CONSTRAINT = 'annotation_support_has_spans', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NULL;
END
$refuse$;

CREATE CONSTRAINT TRIGGER annotation_needs_its_support AFTER INSERT ON content.annotation DEFERRABLE INITIALLY DEFERRED
    FOR EACH ROW WHEN (NOT NEW.support_whole) EXECUTE FUNCTION public.refuse_annotation_without_its_support();
ALTER TABLE content.annotation ENABLE ALWAYS TRIGGER annotation_needs_its_support;

-- As the 202612151100 had it, and the spans of the support on the item are marked with the annotations of a span of it.
CREATE OR REPLACE FUNCTION public.mark_annotation_stale() RETURNS trigger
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
    UPDATE content.annotation_support s SET stale_at = pg_catalog.now() WHERE s.item_id = NEW.id AND s.domain_id = NEW.domain_id AND s.stale_at IS NULL;
    PERFORM pg_catalog.set_config('app.event_domain_probe', '', true);
    PERFORM pg_catalog.set_config('app.actor', declared, true);
    RETURN NULL;
END
$mark$;

-- The draft keeps the spans marked and not recorded, one per line: the item, the number of the unit in it, its two limits and the clearance of the text they were measured on.
ALTER TABLE content.annotation_draft
    ADD COLUMN support text,
    ADD CONSTRAINT annotation_draft_support_form CHECK (
        support ~ '^[1-9][0-9]{0,17}:[0-9]{1,9}:[0-9]{1,9}:[0-9]{1,9}:[1-9][0-9]{0,17}(\n[1-9][0-9]{0,17}:[0-9]{1,9}:[0-9]{1,9}:[0-9]{1,9}:[1-9][0-9]{0,17})*$');
GRANT INSERT (support), UPDATE (support) ON content.annotation_draft TO app;

-- The load of a restore, as the 202612151100 had it, with the spans of the support among the tables it puts back.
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
                              'content.taxonomy_version', 'content.annotation', 'content.annotation_stale', 'content.annotation_support', 'content.assignment', 'content.criterion_decision') THEN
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
