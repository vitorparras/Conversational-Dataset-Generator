-- The code an event says was looked up. The chain keeps the person behind it, and whoever audits is told the code and never the person: the answer is for an event of a lookup
-- alone, so that nobody asks the code of a person here. The row is seen only under its domain, and is probed domain by domain with the token of public.event_domain.
CREATE FUNCTION public.label_looked_up(of_event bigint) RETURNS text
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog
AS $label$
DECLARE
    looked record;
    declared integer;
    answer text;
    previous text := pg_catalog.current_setting('app.domain', true);
    previous_actor text := pg_catalog.current_setting('app.actor', true);
BEGIN
    SELECT e.item_id AS campaign, substr(e.reference, 8)::bigint AS person INTO looked
    FROM public.custody_event e WHERE e.sequence = of_event AND e.step = 'campaign_label_read';
    IF NOT FOUND THEN
        RETURN NULL;
    END IF;

    PERFORM pg_catalog.set_config('app.event_domain_probe', p.token::text, true) FROM public.event_domain_probe p;
    PERFORM pg_catalog.set_config('app.actor', 'system:event_domain', true);
    FOR declared IN SELECT d.id FROM public.domain d ORDER BY d.id LOOP
        PERFORM pg_catalog.set_config('app.domain', declared::text, true);
        SELECT m.label INTO answer FROM content.campaign_person m WHERE m.campaign_id = looked.campaign AND m.person_id = looked.person;
        EXIT WHEN answer IS NOT NULL;
    END LOOP;

    PERFORM pg_catalog.set_config('app.event_domain_probe', '', true);
    PERFORM pg_catalog.set_config('app.domain', coalesce(previous, ''), true);
    PERFORM pg_catalog.set_config('app.actor', coalesce(previous_actor, ''), true);
    RETURN answer;
END
$label$;

REVOKE ALL ON FUNCTION public.label_looked_up(bigint) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.label_looked_up(bigint) TO app;
