-- The term has a ceiling. A request asks for at most 365 days, and an authorization holds at most until the last day of the term asked, counted from the day the database writes it,
-- in universal time, as the screens write the day; whoever authorizes may give less, never more. The exclusion of two authorizations in force needs no change, since a term made
-- shorter is the valid_until itself. The check is validated: a request of more than 365 days already written stops the step, and a copy holding one does not load. Every other clause
-- of the function is the one of the 202611261601, as it was.
ALTER TABLE content.reversal_request DROP CONSTRAINT reversal_request_term, ADD CONSTRAINT reversal_request_term CHECK (term_days BETWEEN 1 AND 365);

CREATE OR REPLACE FUNCTION public.refuse_reversal_authorization() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF public.restore_window_is_open() THEN
        RETURN NEW;
    END IF;

    -- A row of a domain other than the declared one, or with none declared, is the row policy's to refuse, with its own refusal.
    IF public.declared_domain() IS NULL OR NEW.domain_id IS DISTINCT FROM public.declared_domain() THEN
        RETURN NEW;
    END IF;

    -- The term starts when the database writes it, so that a writer does not move it out of the way of another not yet committed.
    NEW.authorized_at := pg_catalog.now();

    IF NEW.valid_until <= pg_catalog.now() THEN
        RAISE EXCEPTION 'an authorization holds until a moment to come'
            USING ERRCODE = 'CE007', CONSTRAINT = 'reversal_authorization_term', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF EXISTS (SELECT 1 FROM content.reversal_request r WHERE r.id = NEW.request_id AND r.domain_id = NEW.domain_id AND r.requested_by = NEW.authorized_by) THEN
        RAISE EXCEPTION 'who asked for a reversal does not authorize it'
            USING ERRCODE = 'CE007', CONSTRAINT = 'reversal_authorization_self', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF EXISTS (SELECT 1 FROM content.reversal_request r WHERE r.id = NEW.request_id AND r.domain_id = NEW.domain_id
               AND (NEW.valid_until AT TIME ZONE 'UTC')::date > (pg_catalog.now() AT TIME ZONE 'UTC')::date + r.term_days) THEN
        RAISE EXCEPTION 'an authorization holds at most until the last day of the term asked'
            USING ERRCODE = 'CE007', CONSTRAINT = 'reversal_authorization_longer_than_asked', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF EXISTS (SELECT 1 FROM content.reversal_authorization a WHERE a.request_id = NEW.request_id AND a.domain_id = NEW.domain_id AND a.valid_until > pg_catalog.now())
        OR EXISTS (SELECT 1 FROM public.custody_event e WHERE e.item_kind = 'reversal_request' AND e.item_id = NEW.request_id AND e.step = 'reversal_declined') THEN
        RAISE EXCEPTION 'a request is authorized once the authorization before expired, and never once declined'
            USING ERRCODE = 'CE007', CONSTRAINT = 'reversal_authorization_closed', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;
