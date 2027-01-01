-- The load of a restore confers the rows of the reversal with the events the chain has of them, before the window closes: the request, its authorization and its revelation, made by who asked.
-- Answers the first table with a row no event tells as it is, or without the row of an event; null when every one confers.
CREATE FUNCTION public.restore_reversal_unconferred() RETURNS text LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $confer$
DECLARE
    declared integer;
    told bigint[] := '{}';
    refused text;
    previous_actor text := pg_catalog.current_setting('app.actor', true);
    previous_domain text := pg_catalog.current_setting('app.domain', true);
BEGIN
    PERFORM public.restore_require_open();
    PERFORM pg_catalog.set_config('app.actor', 'system:copy', true);
    FOR declared IN SELECT d.id FROM public.domain d ORDER BY d.id LOOP
        PERFORM pg_catalog.set_config('app.domain', declared::text, true);
        WITH kept (place, item_kind, item_id, step, person, reference) AS (
            SELECT 1, 'reversal_request', r.id, 'reversal_requested', r.requested_by, r.marker FROM content.reversal_request r
            UNION ALL SELECT 2, 'reversal_authorization', a.id, 'reversal_authorized', a.authorized_by, a.request_id::text FROM content.reversal_authorization a
            UNION ALL SELECT 3, 'reversal_revelation', v.id, 'reversal_revealed', r.requested_by, v.authorization_id::text
                FROM content.reversal_revelation v JOIN content.reversal_authorization a ON a.id = v.authorization_id JOIN content.reversal_request r ON r.id = a.request_id
        )
        SELECT (array_agg('content.' || k.item_kind ORDER BY k.place) FILTER (WHERE e.sequence IS NULL))[1], told || coalesce(array_agg(e.sequence) FILTER (WHERE e.sequence IS NOT NULL), '{}')
        INTO refused, told
        FROM kept k LEFT JOIN public.custody_event e ON e.item_kind = k.item_kind AND e.item_id = k.item_id AND e.step = k.step
            AND e.actor_person_id = k.person AND e.reference = k.reference;
        EXIT WHEN refused IS NOT NULL;
    END LOOP;

    IF refused IS NULL THEN
        SELECT 'content.' || e.item_kind INTO refused FROM public.custody_event e
        WHERE e.step IN ('reversal_requested', 'reversal_authorized', 'reversal_revealed') AND e.sequence <> ALL (told)
        ORDER BY e.sequence LIMIT 1;
    END IF;

    PERFORM pg_catalog.set_config('app.actor', coalesce(previous_actor, ''), true);
    PERFORM pg_catalog.set_config('app.domain', coalesce(previous_domain, ''), true);
    RETURN refused;
END
$confer$;

REVOKE ALL ON FUNCTION public.restore_reversal_unconferred() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.restore_reversal_unconferred() TO app;
