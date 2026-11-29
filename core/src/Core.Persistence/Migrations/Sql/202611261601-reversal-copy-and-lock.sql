-- The refusals of the reversal by the database name what they refuse (issue 915): each CE007 carries a constraint of its own, so that the application tells a term not to come, an own
-- request, a request closed and an authorization that no longer holds apart, instead of taking every one for a request closed. Every other clause is the one of the 202611251200 and of the
-- 202611261400, as it was.
CREATE OR REPLACE FUNCTION public.refuse_reversal_authorization() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    -- A row of a domain other than the declared one, or with none declared, is the row policy's to refuse, with its own refusal.
    IF public.declared_domain() IS NULL OR NEW.domain_id IS DISTINCT FROM public.declared_domain() THEN
        RETURN NEW;
    END IF;

    IF NEW.valid_until <= pg_catalog.now() THEN
        RAISE EXCEPTION 'an authorization holds until a moment to come'
            USING ERRCODE = 'CE007', CONSTRAINT = 'reversal_authorization_term', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF EXISTS (SELECT 1 FROM content.reversal_request r WHERE r.id = NEW.request_id AND r.domain_id = NEW.domain_id AND r.requested_by = NEW.authorized_by) THEN
        RAISE EXCEPTION 'who asked for a reversal does not authorize it'
            USING ERRCODE = 'CE007', CONSTRAINT = 'reversal_authorization_self', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF EXISTS (SELECT 1 FROM content.reversal_authorization a WHERE a.request_id = NEW.request_id AND a.domain_id = NEW.domain_id AND a.valid_until > pg_catalog.now())
        OR EXISTS (SELECT 1 FROM public.custody_event e WHERE e.item_kind = 'reversal_request' AND e.item_id = NEW.request_id AND e.step = 'reversal_declined') THEN
        RAISE EXCEPTION 'a request is authorized once the authorization before expired, and never once declined'
            USING ERRCODE = 'CE007', CONSTRAINT = 'reversal_authorization_closed', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

CREATE OR REPLACE FUNCTION public.refuse_reversal_revelation() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    -- A row of a domain other than the declared one, or with none declared, is the row policy's to refuse, with its own refusal.
    IF public.declared_domain() IS NULL OR NEW.domain_id IS DISTINCT FROM public.declared_domain() THEN
        RETURN NEW;
    END IF;

    IF NOT EXISTS (SELECT 1 FROM content.reversal_authorization a WHERE a.id = NEW.authorization_id AND a.domain_id = NEW.domain_id AND a.valid_until > pg_catalog.now()) THEN
        RAISE EXCEPTION 'a marker is revealed only by an authorization that holds'
            USING ERRCODE = 'CE007', CONSTRAINT = 'reversal_revelation_in_force', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;
