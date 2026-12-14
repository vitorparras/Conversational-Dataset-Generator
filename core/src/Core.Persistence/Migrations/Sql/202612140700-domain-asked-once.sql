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
