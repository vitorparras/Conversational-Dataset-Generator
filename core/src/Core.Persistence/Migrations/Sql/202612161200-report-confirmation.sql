-- The confirmation of a report of personal data: the span reported leaves the pseudonymized text, with a marker in its place, and nothing else of the item changes. The database cannot
-- read the sealed text, so it holds the replacement to its path: a report of the item confirmed in the same transaction, with its event.
CREATE FUNCTION public.report_confirmed_in_this_transaction(of_item bigint, of_domain integer) RETURNS boolean
LANGUAGE sql STABLE
RETURN EXISTS (SELECT 1 FROM content.personal_data_report r
               WHERE r.item_id = of_item AND r.domain_id = of_domain AND r.state = 'confirmed' AND r.xmin = pg_catalog.pg_current_xact_id()::pg_catalog.xid
                   AND public.custody_event_of_this_transaction('report', r.id, 'report_confirmed'));

REVOKE ALL ON FUNCTION public.report_confirmed_in_this_transaction(bigint, integer) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.report_confirmed_in_this_transaction(bigint, integer) TO app;

-- As the 202611201200 had it, with the replacement of a confirmed report, which changes the pseudonymized text alone.
CREATE OR REPLACE FUNCTION public.refuse_resanitization_without_rerun() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF OLD.pseudonymized_text IS NOT NULL AND NEW.pseudonymized_text IS NOT NULL
        AND pg_catalog.to_jsonb(NEW) - 'pseudonymized_text' = pg_catalog.to_jsonb(OLD) - 'pseudonymized_text'
        AND public.report_confirmed_in_this_transaction(NEW.id, NEW.domain_id) THEN
        RETURN NEW;
    END IF;

    IF NOT public.custody_event_of_this_transaction('item_text', NEW.id, 'item_resanitized')
        OR NOT EXISTS (SELECT 1 FROM content.sanitization_rerun_item q
                       WHERE q.item_id = NEW.id AND q.domain_id = NEW.domain_id AND q.state = 'done' AND q.xmin = pg_catalog.pg_current_xact_id()::pg_catalog.xid) THEN
        RAISE EXCEPTION 'the sanitization of an item changes only with the event of its rerun and its conclusion in the queue, in the same transaction'
            USING ERRCODE = 'CE004', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

-- As the 202611241200 had it, with the replacement of a confirmed report, which leaves the map of the item as it is.
CREATE OR REPLACE FUNCTION public.refuse_pseudonymized_without_map() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF NOT public.restore_window_is_open() AND NOT EXISTS (
        SELECT 1 FROM content.reversal_map m
        WHERE m.item_id = NEW.id AND m.domain_id = NEW.domain_id AND m.emptied_at IS NULL AND m.xmin = pg_catalog.pg_current_xact_id()::pg_catalog.xid)
        AND NOT (TG_OP = 'UPDATE' AND public.report_confirmed_in_this_transaction(NEW.id, NEW.domain_id)) THEN
        RAISE EXCEPTION 'an item holds a pseudonymized text only with a map of its own written in the same transaction'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NULL;
END
$refuse$;

-- The rerun would write the pseudonymized text again from the raw one and bring back the span a confirmed report replaced, so the item is refused with a reason of its own.
ALTER TABLE content.sanitization_rerun_item DROP CONSTRAINT sanitization_rerun_item_refusal,
    ADD CONSTRAINT sanitization_rerun_item_refusal CHECK (refusal IN ('emptied', 'key_lost', 'failed', 'undecided', 'pseudonym_without_pair', 'report_confirmed'));

-- How many annotations in force point to words of the item, by their span or by a span of their support, and go stale with its text. Who curates reaches none of them by the policy, so
-- they are counted past it by the probe of the owner, in the domain declared; who does not curate it is told none.
CREATE FUNCTION public.annotations_on_spans_of(of_item bigint) RETURNS bigint
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog
AS $count$
DECLARE
    declared text := coalesce(pg_catalog.current_setting('app.actor', true), '');
    in_force bigint;
BEGIN
    IF public.function_in(public.declared_person(), public.declared_domain()) IS DISTINCT FROM 'Curadoria do acervo' THEN
        RETURN NULL;
    END IF;

    PERFORM pg_catalog.set_config('app.event_domain_probe', t.token::text, true) FROM public.event_domain_probe t;
    PERFORM pg_catalog.set_config('app.actor', 'system:event_domain', true);
    SELECT count(*) INTO in_force FROM content.annotation a
    WHERE a.domain_id = public.declared_domain()
        AND NOT EXISTS (SELECT 1 FROM content.annotation later WHERE later.corrects = a.id)
        AND ((a.item_id = of_item AND a.target_kind = 'span' AND NOT EXISTS (SELECT 1 FROM content.annotation_stale s WHERE s.annotation_id = a.id))
            OR EXISTS (SELECT 1 FROM content.annotation_support s WHERE s.annotation_id = a.id AND s.item_id = of_item AND s.stale_at IS NULL));
    PERFORM pg_catalog.set_config('app.event_domain_probe', '', true);
    PERFORM pg_catalog.set_config('app.actor', declared, true);
    RETURN in_force;
END
$count$;

REVOKE ALL ON FUNCTION public.annotations_on_spans_of(bigint) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.annotations_on_spans_of(bigint) TO app;
