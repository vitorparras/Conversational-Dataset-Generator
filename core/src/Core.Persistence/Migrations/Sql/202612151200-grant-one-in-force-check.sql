-- A person holds one grant in force per domain, and the trigger that holds it sees only the grants written after it: the ones already in force are checked here. Which of two in
-- force should stay is a decision of whoever grants, so the step chooses none and revokes none: it stops, and applies once a single one is left. The migration shows only the step
-- and the SQLSTATE; the pairs are in the log of the server, and the SELECT inside the FROM below lists them.
DO $check$
DECLARE
    repeated text;
BEGIN
    SELECT pg_catalog.string_agg(g.person_id || '/' || g.domain_id, ', ' ORDER BY g.person_id, g.domain_id) INTO repeated
    FROM (
        SELECT person_id, domain_id FROM public.domain_grant
        WHERE revoked_at IS NULL AND expires_at > pg_catalog.now()
        GROUP BY person_id, domain_id HAVING pg_catalog.count(*) > 1) AS g;

    IF repeated IS NOT NULL THEN
        RAISE EXCEPTION 'more than one grant in force for a person in a domain (person/domain: %): the step 202612151200 does not apply over it', repeated
            USING ERRCODE = 'exclusion_violation', CONSTRAINT = 'domain_grant_one_in_force', SCHEMA = 'public', TABLE = 'domain_grant';
    END IF;
END
$check$;
