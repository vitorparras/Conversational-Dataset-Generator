-- The domain a transaction declared is given only to the actor it declared with it (app.actor): a person, person:<id>, who holds a grant in force in that domain, or a work of the
-- system, system:<name>, from the closed list below. Any other actor, a person without the grant and a name off the list included, gets null, and every row policy of content,
-- which compares the row with this function, matches no row, for the owner too. A transaction that declares no actor still gets the domain, for the transition. The 0004 as it
-- was, with the actor beside the domain.
-- shortcut: the grant is looked up once per row the policy filters, not once per statement; wrap the call in a subquery in each policy if a count over a large domain gets slow.
CREATE OR REPLACE FUNCTION public.declared_domain() RETURNS integer
LANGUAGE sql STABLE PARALLEL SAFE
RETURN (
    SELECT declared.domain_id
    FROM (SELECT nullif(pg_catalog.current_setting('app.domain', true), '')::integer AS domain_id,
                 coalesce(pg_catalog.current_setting('app.actor', true), '') AS actor) declared
    WHERE declared.actor = ''
        OR declared.actor IN ('system:sanitization_rerun', 'system:rotation', 'system:rewrap', 'system:copy', 'system:recovery_rehearsal', 'system:guarantee_check',
                              'system:event_domain')
        OR EXISTS (SELECT 1 FROM public.domain_grant g
                   WHERE g.person_id = CASE WHEN declared.actor ~ '^person:[1-9][0-9]{0,17}$' THEN substr(declared.actor, 8)::bigint END
                       AND g.domain_id = declared.domain_id AND g.revoked_at IS NULL AND g.expires_at > now()));

-- The domain of the item of an event, as the 202612140200 had it: the domains are probed in turn as a work of the system of its own, since the person of the transaction may hold
-- a grant in none of them, and the actor and the domain the transaction had declared are declared again before the answer.
CREATE OR REPLACE FUNCTION public.event_domain(item_kind text, item_id bigint) RETURNS integer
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
    previous_actor text := pg_catalog.current_setting('app.actor', true);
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

    PERFORM pg_catalog.set_config('app.actor', 'system:event_domain', true);
    FOR declared IN SELECT d.id FROM public.domain d ORDER BY d.id LOOP
        PERFORM pg_catalog.set_config('app.domain', declared::text, true);
        EXECUTE probe INTO answer USING event_domain.item_id;
        EXIT WHEN answer IS NOT NULL;
    END LOOP;

    PERFORM pg_catalog.set_config('app.domain', coalesce(previous, ''), true);
    PERFORM pg_catalog.set_config('app.actor', coalesce(previous_actor, ''), true);
    RETURN answer;
END
$domain$;

-- The reading of a person names a grant of that same person, in force at the instant of the reading and of the domain of the item read, which public.event_domain finds; the reading
-- of counts names the domain itself, so the same rule covers it. Any other is refused, and so is the reading with none. The 202612140300 as it was, with the domain of every item.
CREATE OR REPLACE FUNCTION public.custody_event_read_under_grant() RETURNS trigger
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog
AS $grant$
BEGIN
    IF NEW.actor_person_id IS NOT NULL
        AND NEW.step IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read', 'metrics_read')
        AND (NEW.reference IS NULL OR NEW.reference ~ '^concessao/[1-9][0-9]{0,17}(/lote/[1-9][0-9]{0,17})?$')
        AND NOT public.restore_window_is_open()
        AND NOT EXISTS (SELECT 1 FROM public.domain_grant g
                        WHERE split_part(NEW.reference, '/', 2) = g.id::text AND g.person_id = NEW.actor_person_id AND g.revoked_at IS NULL AND g.expires_at > now()
                            AND g.domain_id = public.event_domain(NEW.item_kind, NEW.item_id)) THEN
        RAISE EXCEPTION 'the reading of a person names no grant of that person in force in the domain read'
            USING ERRCODE = 'check_violation', CONSTRAINT = 'custody_event_read_under_grant', SCHEMA = 'public', TABLE = 'custody_event';
    END IF;

    RETURN NEW;
END
$grant$;
