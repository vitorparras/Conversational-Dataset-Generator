-- No annotation reaches another before the comparison, and the database is what refuses it, not a filter each query must remember: a person reads only the annotations they wrote;
-- the person who arbitrates in the domain reads those of an item once two or more people annotated it and they are none of them; the works of the system, which the policy of the
-- domain already lets read the whole domain, read on. Annotating the same target again is marked not independent, and a person holds one grant in force per domain, so that no one
-- arbitrates their own item.

-- Whether the person of the session reaches the annotation. Any actor that is not a person is a work of the system or the probe of the owner, the only others the domain policy
-- gives a domain to. The count of who annotated the item reads past this policy by the probe of the owner, whose token no session of the application knows.
CREATE FUNCTION public.annotation_reachable(author bigint, of_item bigint, of_batch bigint, of_domain integer) RETURNS boolean
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog
AS $reach$
DECLARE
    declared text := coalesce(pg_catalog.current_setting('app.actor', true), '');
    person bigint;
    closed boolean;
BEGIN
    IF declared !~ '^person:[1-9][0-9]{0,17}$' THEN
        RETURN true;
    END IF;

    person := pg_catalog.substr(declared, 8)::bigint;
    IF author = person THEN
        RETURN true;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM public.domain_grant g
            JOIN public.person p ON p.id = g.person_id AND p.active AND p.function_name NOT IN ('Administração técnica', 'Auditoria')
        WHERE g.person_id = person AND g.domain_id = of_domain AND g.revoked_at IS NULL AND g.expires_at > pg_catalog.now()
            AND coalesce(g.function_name, p.function_name) = 'Arbitragem') THEN
        RETURN false;
    END IF;

    PERFORM pg_catalog.set_config('app.event_domain_probe', t.token::text, true) FROM public.event_domain_probe t;
    PERFORM pg_catalog.set_config('app.actor', 'system:event_domain', true);
    SELECT pg_catalog.count(DISTINCT a.author_id) >= 2 AND NOT coalesce(pg_catalog.bool_or(a.author_id = person), false) INTO closed
    FROM content.annotation a
    WHERE a.domain_id = of_domain AND (a.item_id, a.batch_id) IS NOT DISTINCT FROM (of_item, of_batch);
    PERFORM pg_catalog.set_config('app.event_domain_probe', '', true);
    PERFORM pg_catalog.set_config('app.actor', declared, true);
    RETURN closed;
END
$reach$;

REVOKE ALL ON FUNCTION public.annotation_reachable(bigint, bigint, bigint, integer) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.annotation_reachable(bigint, bigint, bigint, integer) TO app;

CREATE POLICY annotation_of_another_unreachable ON content.annotation AS RESTRICTIVE FOR SELECT
    USING (public.annotation_reachable(author_id, item_id, batch_id, domain_id));

-- A second annotation of the same person on the same target is not independent, whatever the writer declares; the person's own annotations are the only ones it looks at. A
-- correction declares it itself, refused otherwise. The load of a restore puts back what the copy has.
CREATE FUNCTION public.mark_annotation_second_pass() RETURNS trigger
LANGUAGE plpgsql
AS $mark$
BEGIN
    IF NEW.corrects IS NULL AND NOT public.restore_window_is_open() AND EXISTS (
        SELECT 1 FROM content.annotation a
        WHERE a.domain_id = NEW.domain_id AND a.author_id = NEW.author_id
            AND (a.target_kind, a.item_id, a.batch_id, a.span_start, a.span_end) IS NOT DISTINCT FROM (NEW.target_kind, NEW.item_id, NEW.batch_id, NEW.span_start, NEW.span_end)) THEN
        NEW.not_independent := true;
    END IF;

    RETURN NEW;
END
$mark$;

CREATE TRIGGER annotation_second_pass_is_not_independent BEFORE INSERT ON content.annotation FOR EACH ROW EXECUTE FUNCTION public.mark_annotation_second_pass();
ALTER TABLE content.annotation ENABLE ALWAYS TRIGGER annotation_second_pass_is_not_independent;

-- One grant in force per person and domain, checked after the statement wrote the row, so that the renewal, which revokes the old grant and writes the new one in one statement,
-- passes. The lock is the one the writing of the application takes for the pair, so two writings outside it meet here too. The load of a restore puts back what the copy has.
CREATE FUNCTION public.refuse_second_grant_in_force() RETURNS trigger
LANGUAGE plpgsql
AS $one$
BEGIN
    IF public.restore_window_is_open() THEN
        RETURN NULL;
    END IF;

    PERFORM pg_catalog.pg_advisory_xact_lock(pg_catalog.hashtext(p.name), pg_catalog.hashtext(d.name))
    FROM public.person p, public.domain d WHERE p.id = NEW.person_id AND d.id = NEW.domain_id;
    IF (SELECT pg_catalog.count(*) FROM public.domain_grant g
        WHERE g.person_id = NEW.person_id AND g.domain_id = NEW.domain_id AND g.revoked_at IS NULL AND g.expires_at > pg_catalog.now()) > 1 THEN
        RAISE EXCEPTION 'a person holds one grant in force per domain'
            USING ERRCODE = 'exclusion_violation', CONSTRAINT = 'domain_grant_one_in_force', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NULL;
END
$one$;

CREATE TRIGGER domain_grant_one_in_force AFTER INSERT ON public.domain_grant FOR EACH ROW EXECUTE FUNCTION public.refuse_second_grant_in_force();
ALTER TABLE public.domain_grant ENABLE ALWAYS TRIGGER domain_grant_one_in_force;
