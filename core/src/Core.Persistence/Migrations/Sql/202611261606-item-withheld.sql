-- An item is read only when cleared for the version of the sanitizer it was written with (202611261606-item-cleared). An item not emptied without the clearance of its version is
-- withheld: the review of the sample stops at it, does not refuse or find anything at it, and a batch is not accepted with it. An item written before the clearance is withheld until
-- it is written again, which a rerun does when it changes the text or writes it under another version of the steps.

-- Whether an item of the sample, at a place from from_place to up_to, is withheld; an item emptied since is no text to show. False for a batch of a domain other than the declared one.
CREATE FUNCTION public.batch_sample_withheld(of_batch bigint, of_domain integer, up_to integer, from_place integer DEFAULT 1) RETURNS boolean
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog
AS $withheld$
DECLARE
    previous text := pg_catalog.current_setting('app.content_scope', true);
    held boolean;
BEGIN
    IF of_domain IS DISTINCT FROM public.declared_domain() THEN
        RETURN false;
    END IF;

    PERFORM pg_catalog.set_config('app.content_scope', 'system', true);
    SELECT EXISTS (
        SELECT 1
        FROM content.ingestion_batch b
        CROSS JOIN LATERAL pg_catalog.unnest(pg_catalog.string_to_array(b.review_sample, ',')::pg_catalog.int8[]) WITH ORDINALITY AS s(item, place)
        JOIN content.item_text i ON i.id = s.item AND i.batch_id = b.id AND i.domain_id = b.domain_id
        WHERE b.id = of_batch AND b.domain_id = of_domain AND s.place BETWEEN from_place AND up_to AND i.emptied_at IS NULL
          AND NOT EXISTS (SELECT 1 FROM content.item_cleared c WHERE c.item_id = i.id AND c.version = i.sanitization_version)) INTO held;
    PERFORM pg_catalog.set_config('app.content_scope', COALESCE(previous, ''), true);
    RETURN held;
END
$withheld$;

-- Whether the item at the place of the sample is withheld.
CREATE FUNCTION public.batch_sample_item_withheld(of_batch bigint, of_domain integer, at_place integer) RETURNS boolean
LANGUAGE sql
AS $item$ SELECT public.batch_sample_withheld(of_batch, of_domain, at_place, at_place) $item$;

REVOKE ALL ON FUNCTION public.batch_sample_withheld(bigint, integer, integer, integer), public.batch_sample_item_withheld(bigint, integer, integer) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.batch_sample_withheld(bigint, integer, integer, integer), public.batch_sample_item_withheld(bigint, integer, integer) TO app;

-- The reading of an item of the sample (202611261600) tells a withheld item before one without the pseudonymized text, and opens no text of a withheld item.
CREATE OR REPLACE FUNCTION public.batch_sample_step(of_batch bigint, of_domain integer, of_item bigint) RETURNS text
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog
AS $step$
DECLARE
    previous text := pg_catalog.current_setting('app.content_scope', true);
    taken text;
BEGIN
    PERFORM pg_catalog.set_config('app.content_scope', 'system', true);
    SELECT CASE
               WHEN NOT EXISTS (SELECT 1 FROM content.item_cleared c WHERE c.item_id = i.id AND c.version = i.sanitization_version) THEN 'withheld'
               WHEN i.pseudonymized_text IS NOT NULL THEN 'pseudonymized_text_read'
               ELSE 'pseudonymized_text_absent' END INTO taken
    FROM content.item_text i
    JOIN content.ingestion_batch b ON b.id = i.batch_id AND b.domain_id = i.domain_id
    WHERE i.id = of_item AND i.batch_id = of_batch AND i.domain_id = of_domain AND i.emptied_at IS NULL
      AND b.state = 'open' AND b.review_sample IS NOT NULL AND b.reviewed_by IS NULL
      AND of_item = ANY (pg_catalog.string_to_array(b.review_sample, ',')::pg_catalog.int8[]);
    PERFORM pg_catalog.set_config('app.content_scope', COALESCE(previous, ''), true);
    RETURN taken;
END
$step$;

CREATE OR REPLACE FUNCTION public.batch_sample_text(of_batch bigint, of_domain integer, of_item bigint) RETURNS TABLE (read_step text, sealed_text bytea, key_epoch integer, key_wrapped bytea)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog
AS $text$
DECLARE
    previous text := pg_catalog.current_setting('app.content_scope', true);
BEGIN
    PERFORM pg_catalog.set_config('app.content_scope', 'system', true);
    RETURN QUERY
        SELECT 'pseudonymized_text_read'::text, i.pseudonymized_text, i.dek_epoch, i.dek_wrapped
        FROM content.item_text i
        JOIN content.ingestion_batch b ON b.id = i.batch_id AND b.domain_id = i.domain_id
        WHERE i.id = of_item AND i.batch_id = of_batch AND i.domain_id = of_domain AND i.emptied_at IS NULL
          AND b.state = 'open' AND b.review_sample IS NOT NULL AND b.reviewed_by IS NULL
          AND of_item = ANY (pg_catalog.string_to_array(b.review_sample, ',')::pg_catalog.int8[])
          AND i.pseudonymized_text IS NOT NULL
          AND EXISTS (SELECT 1 FROM content.item_cleared c WHERE c.item_id = i.id AND c.version = i.sanitization_version)
          AND public.custody_event_of_this_transaction('item_text', i.id, 'pseudonymized_text_read');
    PERFORM pg_catalog.set_config('app.content_scope', COALESCE(previous, ''), true);
END
$text$;

-- A batch is accepted only with no item of its sample withheld, and a review does not stop at a withheld item with a finding or a refusal, since it does not read it.
CREATE FUNCTION public.refuse_batch_change_at_withheld() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF (NEW.state = 'accepted' AND public.batch_sample_withheld(NEW.id, NEW.domain_id, COALESCE(pg_catalog.cardinality(pg_catalog.string_to_array(OLD.review_sample, ',')), 0)))
        OR (OLD.reviewed_by IS NULL AND NEW.reviewed_by IS NOT NULL AND NEW.finding_position IS NOT NULL
            AND public.batch_sample_item_withheld(NEW.id, NEW.domain_id, NEW.finding_position)) THEN
        RAISE EXCEPTION 'a batch is accepted only with no item of its sample withheld, and a review stops at a withheld item neither with a finding nor with a refusal'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

CREATE TRIGGER batch_passes_no_withheld_item BEFORE UPDATE ON content.ingestion_batch
    FOR EACH ROW WHEN (OLD.state = 'open') EXECUTE FUNCTION public.refuse_batch_change_at_withheld();
ALTER TABLE content.ingestion_batch ENABLE ALWAYS TRIGGER batch_passes_no_withheld_item;
