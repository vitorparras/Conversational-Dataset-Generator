-- Whether the sample of a batch has the pseudonymized text answers only about a batch of the domain the session declared, and a batch that is not there is no sample with the text (issue 946).
-- The function of the 202611261600 read under the scope of the system any batch it was given, so that the application learned of a batch of another domain whether its sample had an item
-- without the text, and a batch that did not exist came back as a whole sample. The callers pass the domain of the row or the declared one, and nothing changes for them.

CREATE OR REPLACE FUNCTION public.batch_sample_pseudonymized(of_batch bigint, of_domain integer, up_to integer) RETURNS boolean
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog
AS $whole$
DECLARE
    previous text := pg_catalog.current_setting('app.content_scope', true);
    whole boolean;
BEGIN
    IF of_domain IS DISTINCT FROM public.declared_domain() THEN
        RETURN false;
    END IF;

    PERFORM pg_catalog.set_config('app.content_scope', 'system', true);
    SELECT EXISTS (SELECT 1 FROM content.ingestion_batch b WHERE b.id = of_batch AND b.domain_id = of_domain)
        AND NOT EXISTS (
            SELECT 1
            FROM content.ingestion_batch b
            CROSS JOIN LATERAL pg_catalog.unnest(pg_catalog.string_to_array(b.review_sample, ',')::pg_catalog.int8[]) WITH ORDINALITY AS s(item, place)
            LEFT JOIN content.item_text i ON i.id = s.item AND i.batch_id = b.id AND i.domain_id = b.domain_id
            WHERE b.id = of_batch AND b.domain_id = of_domain AND s.place <= up_to
              AND (i.id IS NULL OR (i.pseudonymized_text IS NULL AND i.emptied_at IS NULL))) INTO whole;
    PERFORM pg_catalog.set_config('app.content_scope', COALESCE(previous, ''), true);
    RETURN whole;
END
$whole$;
