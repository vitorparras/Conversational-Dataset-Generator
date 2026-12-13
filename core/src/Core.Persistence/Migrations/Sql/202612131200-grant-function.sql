-- A grant says the function the person holds in its domain, one of the four that work in a domain: the same person may annotate in one domain and curate in another, and
-- holds in each the function of the grant there (privacidade/006). Every grant written from now on carries it; the grants that existed before this migration keep it null,
-- and only they, standing for the function of the registry until their term, as the null purpose does. The moment of the migration is fixed in the check, so that the
-- grants of a copy taken before it are still put back by a restore.
ALTER TABLE public.domain_grant
    ADD COLUMN function_name text,
    ADD CONSTRAINT domain_grant_function_with_domain
        CHECK (function_name IS NULL OR function_name IN ('Anotação', 'Arbitragem', 'Curadoria do acervo', 'Avaliação'));

DO $required$
BEGIN
    EXECUTE pg_catalog.format(
        'ALTER TABLE public.domain_grant ADD CONSTRAINT domain_grant_function_required CHECK (function_name IS NOT NULL OR granted_at < %L::timestamptz)', pg_catalog.now());
END
$required$;

-- The one change a row takes is still its revocation: the function joins the columns that must stay as they were.
CREATE OR REPLACE FUNCTION public.domain_grant_only_revoked() RETURNS trigger
LANGUAGE plpgsql
AS $revoke$
BEGIN
    -- Nested, because NEW and OLD are null in the statement trigger of TRUNCATE.
    IF TG_OP = 'UPDATE' THEN
        IF OLD.revoked_at IS NULL
            AND (NEW.id, NEW.person_id, NEW.domain_id, NEW.granted_at, NEW.granted_by, NEW.expires_at, NEW.purpose, NEW.term_reference, NEW.function_name)
            IS NOT DISTINCT FROM (OLD.id, OLD.person_id, OLD.domain_id, OLD.granted_at, OLD.granted_by, OLD.expires_at, OLD.purpose, OLD.term_reference, OLD.function_name) THEN
            NEW.revoked_at := now();
            NEW.revoked_by := session_user;
            RETURN NEW;
        END IF;
    END IF;

    RAISE EXCEPTION 'a grant is only revoked, once, and never changed nor dropped (% on %)', TG_OP, TG_TABLE_NAME
        USING ERRCODE = 'restrict_violation';
END
$revoke$;

-- The administration of the system and the audit hold no domain: a person whose registry holds either gets no grant. The load of a restore puts back what was granted
-- before a change of function, so the window of the load is let through.
CREATE FUNCTION public.domain_grant_to_a_domain_function() RETURNS trigger
LANGUAGE plpgsql
AS $domainless$
BEGIN
    IF EXISTS (SELECT 1 FROM public.person WHERE id = NEW.person_id AND function_name IN ('Administração técnica', 'Auditoria'))
        AND NOT (EXISTS (SELECT 1 FROM public.restore_window WHERE state = 'opened') AND NOT EXISTS (SELECT 1 FROM public.restore_window WHERE state = 'closed')) THEN
        RAISE EXCEPTION 'a person of a function without domain gets no grant' USING ERRCODE = 'check_violation';
    END IF;

    RETURN NEW;
END
$domainless$;

CREATE TRIGGER domain_grant_to_a_domain_function BEFORE INSERT ON public.domain_grant FOR EACH ROW EXECUTE FUNCTION public.domain_grant_to_a_domain_function();
ALTER TABLE public.domain_grant ENABLE ALWAYS TRIGGER domain_grant_to_a_domain_function;
