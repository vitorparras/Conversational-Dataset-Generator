-- The load of a restore confers the rows of the export with the events the chain has of them, before the window closes: the request, the decision on it, its productions and what was released in them.
-- Answers the first table with a row no event tells as it is, or without the row of an event; null when every one confers.
CREATE FUNCTION public.restore_export_unconferred() RETURNS text LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $confer$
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
        WITH asked AS (
            SELECT r.id, r.requested_by, 'campanha=' || r.campaign_id || ';itens=' || substring(r.counts FROM '"items":([0-9]+)') || ';fora='
                || (SELECT coalesce(sum(n[1]::numeric), 0) FROM regexp_matches(substring(r.counts FROM '"leftOut":\{([^}]*)\}'), '":([0-9]+)', 'g') n)
                || ';conjunto=' || r.selection_digest AS reference
            FROM content.export_request r
        ), kept (place, table_name, request_id, step, person, reference) AS (
            SELECT 1, 'content.export_request', a.id, 'export_requested', a.requested_by, a.reference FROM asked a
            UNION ALL SELECT 2, 'content.export_decision', d.request_id, 'export_' || d.outcome, d.decided_by, public.export_decision_reference(d) FROM content.export_decision d
            UNION ALL SELECT 3, 'content.export_run', u.request_id, 'export_requested', u.asked_by, a.reference FROM content.export_run u JOIN asked a ON a.id = u.request_id
            UNION ALL SELECT 3, 'content.export_run', u.request_id, CASE u.state WHEN 'ready' THEN 'export_produced' ELSE 'export_blocked' END, NULL, public.export_run_reference(u)
                FROM content.export_run u WHERE u.ended_at IS NOT NULL
            UNION ALL SELECT 4, 'content.export_finding', f.request_id, 'export_released', f.released_by, 'achado=' || f.id || ';motivo=' || f.reason
                FROM content.export_finding f WHERE f.released_by IS NOT NULL
        )
        SELECT (array_agg(k.table_name ORDER BY k.place) FILTER (WHERE e.sequence IS NULL))[1], told || coalesce(array_agg(e.sequence) FILTER (WHERE e.sequence IS NOT NULL), '{}')
        INTO refused, told
        FROM kept k LEFT JOIN public.custody_event e ON e.item_kind = 'export_request' AND e.item_id = k.request_id AND e.step = k.step
            AND e.actor_person_id IS NOT DISTINCT FROM k.person AND e.reference = k.reference;
        EXIT WHEN refused IS NOT NULL;

        -- What was found in an item goes with its emptying, and the event of its release stays.
        told := told || ARRAY(
            SELECT e.sequence FROM public.custody_event e JOIN content.export_request r ON r.id = e.item_id
            WHERE e.item_kind = 'export_request' AND e.step = 'export_released'
                AND NOT EXISTS (SELECT 1 FROM content.export_finding f WHERE e.reference LIKE 'achado=' || f.id || ';%')
                AND EXISTS (SELECT 1 FROM content.campaign_item i JOIN public.custody_event x ON x.item_kind = 'item_text' AND x.item_id = i.item_id AND x.step = 'item_emptied'
                    WHERE i.campaign_id = r.campaign_id AND x.sequence > e.sequence));
    END LOOP;

    IF refused IS NULL THEN
        SELECT CASE e.step WHEN 'export_requested' THEN 'content.export_request' WHEN 'export_released' THEN 'content.export_finding'
            WHEN 'export_approved' THEN 'content.export_decision' WHEN 'export_refused' THEN 'content.export_decision' ELSE 'content.export_run' END
        INTO refused FROM public.custody_event e
        WHERE e.item_kind = 'export_request' AND e.step IN ('export_requested', 'export_approved', 'export_refused', 'export_produced', 'export_blocked', 'export_released')
            AND e.sequence <> ALL (told)
        ORDER BY e.sequence LIMIT 1;
    END IF;

    PERFORM pg_catalog.set_config('app.actor', coalesce(previous_actor, ''), true);
    PERFORM pg_catalog.set_config('app.domain', coalesce(previous_domain, ''), true);
    RETURN refused;
END
$confer$;

REVOKE ALL ON FUNCTION public.restore_export_unconferred() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.restore_export_unconferred() TO app;
