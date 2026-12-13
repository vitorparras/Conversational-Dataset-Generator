-- The curation of the collection grants, renews and revokes through the screen (#601), as a person: the grant keeps who granted it and who revoked it, null in a row of the
-- command, which the owner credential writes. No one grants to themselves nor revokes their own grant, and the table holds to that whatever wrote the row.
ALTER TABLE public.domain_grant
    ADD COLUMN granted_by_person bigint REFERENCES public.person (id),
    ADD COLUMN revoked_by_person bigint REFERENCES public.person (id),
    ADD CONSTRAINT domain_grant_never_to_self
        CHECK (granted_by_person IS DISTINCT FROM person_id AND revoked_by_person IS DISTINCT FROM person_id);

-- The one change a row takes is still its revocation, now said by who revoked: who granted joins the columns that must stay as they were, and the revocation is still put
-- by the server, whatever the statement wrote in it.
CREATE OR REPLACE FUNCTION public.domain_grant_only_revoked() RETURNS trigger
LANGUAGE plpgsql
AS $revoke$
BEGIN
    -- Nested, because NEW and OLD are null in the statement trigger of TRUNCATE.
    IF TG_OP = 'UPDATE' THEN
        IF OLD.revoked_at IS NULL
            AND (NEW.id, NEW.person_id, NEW.domain_id, NEW.granted_at, NEW.granted_by, NEW.expires_at, NEW.purpose, NEW.term_reference, NEW.function_name, NEW.granted_by_person)
            IS NOT DISTINCT FROM (OLD.id, OLD.person_id, OLD.domain_id, OLD.granted_at, OLD.granted_by, OLD.expires_at, OLD.purpose, OLD.term_reference, OLD.function_name, OLD.granted_by_person) THEN
            NEW.revoked_at := now();
            NEW.revoked_by := session_user;
            RETURN NEW;
        END IF;
    END IF;

    RAISE EXCEPTION 'a grant is only revoked, once, and never changed nor dropped (% on %)', TG_OP, TG_TABLE_NAME
        USING ERRCODE = 'restrict_violation';
END
$revoke$;

-- The application writes a grant and its revocation, and nothing else of the row: the revocation is the person who revoked, and the trigger puts when.
GRANT INSERT (person_id, domain_id, expires_at, purpose, term_reference, function_name, granted_by_person) ON public.domain_grant TO app;
GRANT UPDATE (revoked_by_person) ON public.domain_grant TO app;

-- The event of a grant or of its revocation is the system's, by the command, or the person's who did it through the screen.
ALTER TABLE public.custody_event
    DROP CONSTRAINT custody_event_grant_shape,
    ADD CONSTRAINT custody_event_grant_shape CHECK (
        (step IN ('domain_granted', 'domain_grant_revoked')) = (item_kind = 'domain_grant')
        AND (item_kind <> 'domain_grant' OR ((actor_system OR actor_person_id IS NOT NULL) AND reason = 'administrative_act' AND corrects IS NULL)));
