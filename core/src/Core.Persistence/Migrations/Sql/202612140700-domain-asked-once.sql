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
