-- The token that tells the probe of public.event_domain from a session that names the same work: only the owner reads it, and the probe declares it only for as long as it runs.
CREATE TABLE public.event_domain_probe (token uuid NOT NULL);
REVOKE ALL ON public.event_domain_probe FROM PUBLIC;
-- A default privilege of the schema may have given the table to another role as it was created, the read-only role of the operation among them: taken back from all but the owner.
DO $only_owner$
DECLARE grantee text;
BEGIN
    FOR grantee IN SELECT DISTINCT g.grantee FROM information_schema.role_table_grants g
                   WHERE g.table_schema = 'public' AND g.table_name = 'event_domain_probe' AND g.grantee <> current_user LOOP
        EXECUTE pg_catalog.format('REVOKE ALL ON public.event_domain_probe FROM %I', grantee);
    END LOOP;
END
$only_owner$;
INSERT INTO public.event_domain_probe (token) VALUES (pg_catalog.gen_random_uuid());

-- Whether the transaction runs inside the probe of public.event_domain: the token it declared is the one only the owner reads. An application session that names the same work
-- does not know the token, so it gets false, under any function of the owner it calls as well.
CREATE FUNCTION public.event_domain_probing() RETURNS boolean
LANGUAGE sql STABLE PARALLEL SAFE SECURITY DEFINER SET search_path = pg_catalog
RETURN EXISTS (SELECT 1 FROM public.event_domain_probe p WHERE p.token::text = pg_catalog.current_setting('app.event_domain_probe', true));

REVOKE ALL ON FUNCTION public.event_domain_probing() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.event_domain_probing() TO app;

-- The domain a transaction declared is given only to the actor it declared with it (app.actor): a person, person:<id>, active and holding a grant in force in that domain, a work
-- of the system, system:<name>, from the closed list below, or the probe of public.event_domain while it runs. Any other actor gets null, and so does a transaction that declares
-- no actor, the transition being over; every row policy of content, which compares the row with this function, then matches no row, for the owner too. The 202612140500 as it was,
-- without the transition.
-- shortcut: the grant is looked up once per row the policy filters, not once per statement; wrap the call in a subquery in each policy if a count over a large domain gets slow.
CREATE OR REPLACE FUNCTION public.declared_domain() RETURNS integer
LANGUAGE sql STABLE PARALLEL SAFE
RETURN (
    SELECT declared.domain_id
    FROM (SELECT nullif(pg_catalog.current_setting('app.domain', true), '')::integer AS domain_id,
                 coalesce(pg_catalog.current_setting('app.actor', true), '') AS actor) declared
    WHERE declared.actor IN ('system:sanitization_rerun', 'system:rotation', 'system:rewrap', 'system:copy', 'system:recovery_rehearsal', 'system:guarantee_check')
        OR (declared.actor = 'system:event_domain' AND public.event_domain_probing())
        OR EXISTS (SELECT 1 FROM public.domain_grant g JOIN public.person p ON p.id = g.person_id AND p.active
                   WHERE g.person_id = CASE WHEN declared.actor ~ '^person:[1-9][0-9]{0,17}$' THEN substr(declared.actor, 8)::bigint END
                       AND g.domain_id = declared.domain_id AND g.revoked_at IS NULL AND g.expires_at > now()));

-- The domain of the item of an event, as the 202612140500 had it, with the token of the probe declared beside the work while the domains are probed, and taken back with them.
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

-- The load of a restore declares who puts the rows back, the copy, beside the domain of each part, as every transaction of content does (the 202612132200 as it was, with the actor).
CREATE OR REPLACE FUNCTION public.restore_load(table_name text, rows jsonb) RETURNS bigint LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $load$
DECLARE
    target regclass;
    declared integer;
    part bigint;
    loaded bigint := 0;
BEGIN
    PERFORM public.restore_require_open();
    BEGIN
        IF table_name NOT IN ('public.domain', 'public.derivation_label', 'public.derivation_label_revocation', 'public.person', 'public.person_change', 'public.person_credential', 'public.domain_grant',
                              'public.custodian', 'public.sign_in_attempt', 'public.configuration_change', 'content.ingestion_batch', 'content.batch_origin', 'content.sanitization_version',
                              'content.item_text', 'content.item_listing', 'content.item_cleared', 'content.reversal_map', 'content.item_emptied', 'content.replication_occurrence',
                              'content.replication_mark', 'content.marker_in_use', 'content.item_marker', 'content.sanitization_rerun', 'content.sanitization_rerun_item', 'content.date_shift',
                              'content.reversal_request', 'content.reversal_authorization', 'content.reversal_revelation') THEN
            RAISE EXCEPTION 'the table is not one the load puts back' USING ERRCODE = 'CE005';
        END IF;

        target := table_name::regclass;
        IF table_name LIKE 'content.%' THEN
            PERFORM pg_catalog.set_config('app.actor', 'system:copy', true);
            FOR declared IN SELECT DISTINCT (r ->> 'domain_id')::integer FROM jsonb_array_elements(rows) r LOOP
                PERFORM pg_catalog.set_config('app.domain', declared::text, true);
                EXECUTE format('INSERT INTO %s OVERRIDING SYSTEM VALUE SELECT * FROM jsonb_populate_recordset(NULL::%s, $1) WHERE domain_id = $2', target, target) USING rows, declared;
                GET DIAGNOSTICS part = ROW_COUNT;
                loaded := loaded + part;
            END LOOP;
        ELSE
            EXECUTE format('INSERT INTO %s OVERRIDING SYSTEM VALUE SELECT * FROM jsonb_populate_recordset(NULL::%s, $1)', target, target) USING rows;
            GET DIAGNOSTICS loaded = ROW_COUNT;
        END IF;

        IF table_name = 'public.person' THEN
            INSERT INTO public.restore_inactive SELECT id FROM public.person WHERE NOT active;
            UPDATE public.person SET active = true WHERE NOT active;
        END IF;

        IF table_name NOT IN ('public.derivation_label', 'public.derivation_label_revocation', 'public.person_credential') AND loaded > 0 THEN
            PERFORM pg_catalog.setval(pg_catalog.pg_get_serial_sequence(table_name, 'id')::regclass, (SELECT max((r ->> 'id')::bigint) FROM jsonb_array_elements(rows) r));
        END IF;
    EXCEPTION WHEN OTHERS THEN
        PERFORM public.restore_close(false);
        RETURN -1;
    END;

    RETURN loaded;
END
$load$;

-- The close of a restore counts again, domain by domain, under the same actor as the load (the 0027 as it was, with the actor).
CREATE OR REPLACE FUNCTION public.restore_close(approved boolean) RETURNS void LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $close$
DECLARE declared integer;
BEGIN
    PERFORM public.restore_require_open();
    IF approved THEN
        UPDATE public.person SET active = false WHERE id IN (SELECT person_id FROM public.restore_inactive);
        DELETE FROM public.content_domain;
        PERFORM pg_catalog.set_config('app.actor', 'system:copy', true);
        FOR declared IN SELECT id FROM public.domain LOOP
            PERFORM pg_catalog.set_config('app.domain', declared::text, true);
            INSERT INTO public.content_domain SELECT declared, 'item_text', count(*) FROM content.item_text WHERE emptied_at IS NULL HAVING count(*) > 0;
            INSERT INTO public.content_domain SELECT declared, 'reversal_map', count(*) FROM content.reversal_map WHERE emptied_at IS NULL HAVING count(*) > 0;
        END LOOP;
    END IF;

    INSERT INTO public.restore_window (state, approved) VALUES ('closed', approved);
END
$close$;
