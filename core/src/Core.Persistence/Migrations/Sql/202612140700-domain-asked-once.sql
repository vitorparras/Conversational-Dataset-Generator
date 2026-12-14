-- The domain a transaction declared, as the 202612140600 had it, with one more work of the system: the clean-up of a submission, which rejects the batch of a submission whose
-- writing failed even when the grant of who submitted was revoked meanwhile, so the batch is not left open.
CREATE OR REPLACE FUNCTION public.declared_domain() RETURNS integer
LANGUAGE sql STABLE PARALLEL SAFE
RETURN (
    SELECT declared.domain_id
    FROM (SELECT nullif(pg_catalog.current_setting('app.domain', true), '')::integer AS domain_id,
                 coalesce(pg_catalog.current_setting('app.actor', true), '') AS actor) declared
    WHERE declared.actor IN ('system:sanitization_rerun', 'system:rotation', 'system:rewrap', 'system:copy', 'system:recovery_rehearsal', 'system:guarantee_check',
                             'system:submission_cleanup')
        OR (declared.actor = 'system:event_domain' AND public.event_domain_probing())
        OR EXISTS (SELECT 1 FROM public.domain_grant g JOIN public.person p ON p.id = g.person_id AND p.active
                   WHERE g.person_id = CASE WHEN declared.actor ~ '^person:[1-9][0-9]{0,17}$' THEN substr(declared.actor, 8)::bigint END
                       AND g.domain_id = declared.domain_id AND g.revoked_at IS NULL AND g.expires_at > now()));

-- Every policy of content asks the domain inside a subquery, so the grant is looked up once per statement and not once per row the policy filters.
DO $once$
DECLARE target record;
BEGIN
    FOR target IN SELECT p.schemaname, p.tablename FROM pg_catalog.pg_policies p WHERE p.schemaname = 'content' AND p.policyname = 'domain_isolation' LOOP
        EXECUTE pg_catalog.format(
            'ALTER POLICY domain_isolation ON %I.%I USING (domain_id = (SELECT public.declared_domain())) WITH CHECK (domain_id = (SELECT public.declared_domain()))',
            target.schemaname, target.tablename);
    END LOOP;
END
$once$;

-- The mold of a content table, as the 0013 had it, with the domain asked once per statement: a table born later is born with the same policy.
CREATE OR REPLACE FUNCTION public.create_content_table(table_name text, columns text) RETURNS void
LANGUAGE plpgsql
AS $mold$
BEGIN
    EXECUTE format(
        'CREATE TABLE content.%I (id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY, domain_id integer NOT NULL REFERENCES public.domain (id), %s)',
        table_name, columns);
    EXECUTE format('ALTER TABLE content.%I ENABLE ROW LEVEL SECURITY', table_name);
    EXECUTE format('ALTER TABLE content.%I FORCE ROW LEVEL SECURITY', table_name);
    EXECUTE format(
        'CREATE POLICY domain_isolation ON content.%I USING (domain_id = (SELECT public.declared_domain())) WITH CHECK (domain_id = (SELECT public.declared_domain()))',
        table_name);
    EXECUTE format(
        'CREATE TRIGGER content_write_needs_intact_chain BEFORE INSERT OR UPDATE OR DELETE OR TRUNCATE ON content.%I '
        || 'FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_content_write_while_chain_broken()',
        table_name);
    EXECUTE format('ALTER TABLE content.%I ENABLE ALWAYS TRIGGER content_write_needs_intact_chain', table_name);
END
$mold$;

-- The load of a restore, as the 202612140600 had it, giving back at the end the actor and the domain the transaction declared before it. When the load fails, the rollback of
-- the block already takes back what it declared.
CREATE OR REPLACE FUNCTION public.restore_load(table_name text, rows jsonb) RETURNS bigint LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $load$
DECLARE
    target regclass;
    declared integer;
    part bigint;
    loaded bigint := 0;
    previous_actor text := pg_catalog.current_setting('app.actor', true);
    previous_domain text := pg_catalog.current_setting('app.domain', true);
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

    PERFORM pg_catalog.set_config('app.actor', coalesce(previous_actor, ''), true);
    PERFORM pg_catalog.set_config('app.domain', coalesce(previous_domain, ''), true);
    RETURN loaded;
END
$load$;

-- The close of a restore, as the 202612140600 had it, giving back at the end the actor and the domain the transaction declared before it.
CREATE OR REPLACE FUNCTION public.restore_close(approved boolean) RETURNS void LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $close$
DECLARE
    declared integer;
    previous_actor text := pg_catalog.current_setting('app.actor', true);
    previous_domain text := pg_catalog.current_setting('app.domain', true);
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
        PERFORM pg_catalog.set_config('app.actor', coalesce(previous_actor, ''), true);
        PERFORM pg_catalog.set_config('app.domain', coalesce(previous_domain, ''), true);
    END IF;

    INSERT INTO public.restore_window (state, approved) VALUES ('closed', approved);
END
$close$;

-- The items of one domain an event may name, for the filter of the audit by domain: the domain asked once, so the page is filtered before it is cut, and not by asking the
-- domain of every event. Answers the kind and the identifier of each item and nothing else, under the probe of public.event_domain, and gives back what the transaction declared.
CREATE FUNCTION public.domain_event_items(of_domain integer) RETURNS TABLE (item_kind text, item_id bigint)
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog
AS $items$
DECLARE
    previous text := pg_catalog.current_setting('app.domain', true);
    previous_actor text := pg_catalog.current_setting('app.actor', true);
BEGIN
    IF NOT EXISTS (SELECT 1 FROM public.domain d WHERE d.id = of_domain) THEN
        RETURN;
    END IF;

    PERFORM pg_catalog.set_config('app.event_domain_probe', p.token::text, true) FROM public.event_domain_probe p;
    PERFORM pg_catalog.set_config('app.actor', 'system:event_domain', true);
    PERFORM pg_catalog.set_config('app.domain', of_domain::text, true);
    RETURN QUERY
        SELECT 'domain'::text, of_domain::bigint
        UNION ALL SELECT 'domain_grant', g.id FROM public.domain_grant g WHERE g.domain_id = of_domain
        UNION ALL SELECT 'item_text', l.item_id FROM content.item_listing l WHERE l.domain_id = of_domain
        UNION ALL SELECT 'ingestion_batch', b.id FROM content.ingestion_batch b WHERE b.domain_id = of_domain
        UNION ALL SELECT 'sanitization_rerun', r.id FROM content.sanitization_rerun r WHERE r.domain_id = of_domain
        UNION ALL SELECT 'reversal_request', q.id FROM content.reversal_request q WHERE q.domain_id = of_domain
        UNION ALL SELECT 'reversal_authorization', a.id FROM content.reversal_authorization a WHERE a.domain_id = of_domain
        UNION ALL SELECT 'reversal_revelation', v.id FROM content.reversal_revelation v WHERE v.domain_id = of_domain;

    PERFORM pg_catalog.set_config('app.event_domain_probe', '', true);
    PERFORM pg_catalog.set_config('app.domain', coalesce(previous, ''), true);
    PERFORM pg_catalog.set_config('app.actor', coalesce(previous_actor, ''), true);
END
$items$;

REVOKE ALL ON FUNCTION public.domain_event_items(integer) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.domain_event_items(integer) TO app;
