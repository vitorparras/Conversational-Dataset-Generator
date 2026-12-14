-- The kinds of item an event names that belong to a domain, in one place: the table that holds each, the column that names the item, the column that says its domain, and whether
-- the row is seen only under its declared domain. The function that finds the domain of an event and the one that lists the items of a domain both read it, so a kind added here
-- reaches the two at once.
CREATE FUNCTION public.event_item_sources() RETURNS TABLE (kind text, relation text, key_column text, domain_column text, probed boolean)
LANGUAGE sql
IMMUTABLE
PARALLEL SAFE
AS $sources$
    VALUES ('domain', 'public.domain', 'id', 'id', false),
           ('domain_grant', 'public.domain_grant', 'id', 'domain_id', false),
           ('item_text', 'content.item_listing', 'item_id', 'domain_id', true),
           ('ingestion_batch', 'content.ingestion_batch', 'id', 'domain_id', true),
           ('sanitization_rerun', 'content.sanitization_rerun', 'id', 'domain_id', true),
           ('reversal_request', 'content.reversal_request', 'id', 'domain_id', true),
           ('reversal_authorization', 'content.reversal_authorization', 'id', 'domain_id', true),
           ('reversal_revelation', 'content.reversal_revelation', 'id', 'domain_id', true)
$sources$;

REVOKE ALL ON FUNCTION public.event_item_sources() FROM PUBLIC;

-- The domain of the item of an event, as the 202612140600 had it, with the kinds read from the list: a row seen in any domain is read once, a row seen only under its domain is
-- probed domain by domain with the token of the probe, and what the transaction declared is given back.
CREATE OR REPLACE FUNCTION public.event_domain(item_kind text, item_id bigint) RETURNS integer
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog
AS $domain$
DECLARE
    source record;
    probe text;
    declared integer;
    answer integer;
    previous text := pg_catalog.current_setting('app.domain', true);
    previous_actor text := pg_catalog.current_setting('app.actor', true);
BEGIN
    SELECT s.relation, s.key_column, s.domain_column, s.probed INTO source FROM public.event_item_sources() s WHERE s.kind = item_kind;
    IF NOT FOUND THEN
        RETURN NULL;
    END IF;

    probe := pg_catalog.format('SELECT %I FROM %s WHERE %I = $1', source.domain_column, source.relation, source.key_column);
    IF NOT source.probed THEN
        EXECUTE probe INTO answer USING event_domain.item_id;
        RETURN answer;
    END IF;

    PERFORM pg_catalog.set_config('app.event_domain_probe', p.token::text, true) FROM public.event_domain_probe p;
    PERFORM pg_catalog.set_config('app.actor', 'system:event_domain', true);
    FOR declared IN SELECT d.id FROM public.domain d ORDER BY d.id LOOP
        PERFORM pg_catalog.set_config('app.domain', declared::text, true);
        EXECUTE probe INTO answer USING event_domain.item_id;
        EXIT WHEN answer IS NOT NULL;
    END LOOP;

    PERFORM pg_catalog.set_config('app.event_domain_probe', '', true);
    PERFORM pg_catalog.set_config('app.domain', coalesce(previous, ''), true);
    PERFORM pg_catalog.set_config('app.actor', coalesce(previous_actor, ''), true);
    RETURN answer;
END
$domain$;

-- The items of one domain an event may name, as the 202612140700 had it, with the kinds read from the list.
CREATE OR REPLACE FUNCTION public.domain_event_items(of_domain integer) RETURNS TABLE (item_kind text, item_id bigint)
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog
AS $items$
DECLARE
    source record;
    previous text := pg_catalog.current_setting('app.domain', true);
    previous_actor text := pg_catalog.current_setting('app.actor', true);
BEGIN
    IF NOT EXISTS (SELECT 1 FROM public.domain d WHERE d.id = of_domain) THEN
        RETURN;
    END IF;

    PERFORM pg_catalog.set_config('app.event_domain_probe', p.token::text, true) FROM public.event_domain_probe p;
    PERFORM pg_catalog.set_config('app.actor', 'system:event_domain', true);
    PERFORM pg_catalog.set_config('app.domain', of_domain::text, true);
    FOR source IN SELECT s.kind, s.relation, s.key_column, s.domain_column FROM public.event_item_sources() s LOOP
        RETURN QUERY EXECUTE pg_catalog.format('SELECT %L::text, %I::bigint FROM %s WHERE %I = $1', source.kind, source.key_column, source.relation, source.domain_column)
            USING of_domain;
    END LOOP;

    PERFORM pg_catalog.set_config('app.event_domain_probe', '', true);
    PERFORM pg_catalog.set_config('app.domain', coalesce(previous, ''), true);
    PERFORM pg_catalog.set_config('app.actor', coalesce(previous_actor, ''), true);
END
$items$;
