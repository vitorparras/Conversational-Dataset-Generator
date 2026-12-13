-- A grant the application writes always says who granted it: the command writes as the owner and keeps the person null, the screen writes as the application and names the person.
-- The rows from before the application could write a grant were all written by the owner, so the check holds for them as it is.
ALTER TABLE public.domain_grant
    ADD CONSTRAINT domain_grant_has_author CHECK (granted_by_person IS NOT NULL OR granted_by <> 'app');

-- The function required from the moment of the grant-function migration moves from a check to a trigger, so the load of a restore puts back a grant without function written
-- after that moment in the database the copy came from: a check holds in the window of the load too, the trigger lets it through as every guard of the restore does.
DO $required$
DECLARE
    since timestamptz;
BEGIN
    SELECT pg_catalog.substring(pg_catalog.pg_get_constraintdef(c.oid), '''([^'']+)''')::timestamptz INTO STRICT since
    FROM pg_catalog.pg_constraint c
    WHERE c.conrelid = 'public.domain_grant'::regclass AND c.conname = 'domain_grant_function_required';

    ALTER TABLE public.domain_grant DROP CONSTRAINT domain_grant_function_required;

    EXECUTE pg_catalog.format($function$
        CREATE FUNCTION public.domain_grant_function_required() RETURNS trigger
        LANGUAGE plpgsql
        AS $body$
        BEGIN
            IF NEW.function_name IS NULL AND NEW.granted_at >= %L::timestamptz AND NOT public.restore_window_is_open() THEN
                RAISE EXCEPTION 'a grant written from now on says the function held in its domain'
                    USING ERRCODE = 'check_violation', CONSTRAINT = 'domain_grant_function_required';
            END IF;

            RETURN NEW;
        END
        $body$
        $function$, since);
END
$required$;

CREATE TRIGGER domain_grant_function_required BEFORE INSERT ON public.domain_grant FOR EACH ROW EXECUTE FUNCTION public.domain_grant_function_required();
ALTER TABLE public.domain_grant ENABLE ALWAYS TRIGGER domain_grant_function_required;
