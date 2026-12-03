-- How many items of the batch, not emptied, are withheld, for its detail: a number alone. None for a batch of a domain other than the declared one.
CREATE FUNCTION public.batch_withheld_count(of_batch bigint, of_domain integer) RETURNS bigint
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog
AS $count$
DECLARE
    previous text := pg_catalog.current_setting('app.content_scope', true);
    held bigint;
BEGIN
    IF of_domain IS DISTINCT FROM public.declared_domain() THEN
        RETURN 0;
    END IF;

    PERFORM pg_catalog.set_config('app.content_scope', 'system', true);
    SELECT pg_catalog.count(*) INTO held
    FROM content.item_text i
    WHERE i.batch_id = of_batch AND i.domain_id = of_domain AND i.emptied_at IS NULL
      AND NOT EXISTS (SELECT 1 FROM content.item_cleared c WHERE c.item_id = i.id AND c.version = i.sanitization_version);
    PERFORM pg_catalog.set_config('app.content_scope', COALESCE(previous, ''), true);
    RETURN held;
END
$count$;

REVOKE ALL ON FUNCTION public.batch_withheld_count(bigint, integer) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.batch_withheld_count(bigint, integer) TO app;
