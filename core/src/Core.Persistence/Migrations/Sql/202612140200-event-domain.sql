-- The domain of the item of an event, for the audit to filter the chain by domain without reaching content: the answer is the number of the domain, or null when the item is of no
-- domain or is not found. The item of a text is found in content.item_listing, never in content.item_text, and no table of material is read (content.reversal_map and
-- content.batch_origin included), so the audit of the server sees no reading of a text. The owner is held to the row policy too, so each domain is declared in turn, and the domain
-- the transaction had declared is declared again before the answer.
CREATE FUNCTION public.event_domain(item_kind text, item_id bigint) RETURNS integer
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog
AS $domain$
DECLARE
    probe text;
    declared integer;
    answer integer;
    previous text := pg_catalog.current_setting('app.domain', true);
BEGIN
    IF item_kind = 'domain' THEN
        RETURN (SELECT d.id FROM public.domain d WHERE d.id = event_domain.item_id);
    ELSIF item_kind = 'domain_grant' THEN
        RETURN (SELECT g.domain_id FROM public.domain_grant g WHERE g.id = event_domain.item_id);
    END IF;

    probe := CASE item_kind
        WHEN 'item_text' THEN 'SELECT domain_id FROM content.item_listing WHERE item_id = $1'
        WHEN 'ingestion_batch' THEN 'SELECT domain_id FROM content.ingestion_batch WHERE id = $1'
        WHEN 'sanitization_rerun' THEN 'SELECT domain_id FROM content.sanitization_rerun WHERE id = $1'
        WHEN 'reversal_request' THEN 'SELECT domain_id FROM content.reversal_request WHERE id = $1'
        WHEN 'reversal_authorization' THEN 'SELECT domain_id FROM content.reversal_authorization WHERE id = $1'
        WHEN 'reversal_revelation' THEN 'SELECT domain_id FROM content.reversal_revelation WHERE id = $1'
    END;
    IF probe IS NULL THEN
        RETURN NULL;
    END IF;

    FOR declared IN SELECT d.id FROM public.domain d ORDER BY d.id LOOP
        PERFORM pg_catalog.set_config('app.domain', declared::text, true);
        EXECUTE probe INTO answer USING event_domain.item_id;
        EXIT WHEN answer IS NOT NULL;
    END LOOP;

    PERFORM pg_catalog.set_config('app.domain', coalesce(previous, ''), true);
    RETURN answer;
END
$domain$;

REVOKE ALL ON FUNCTION public.event_domain(text, bigint) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.event_domain(text, bigint) TO app;
