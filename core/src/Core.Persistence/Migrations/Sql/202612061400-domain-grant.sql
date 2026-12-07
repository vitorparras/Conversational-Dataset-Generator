-- The grant of a domain to a person: what the person reaches is the domains granted, valid and not revoked. Rows are only added, and renewing is granting again, so the past
-- is never rewritten. Who granted and who revoked are the server's; the owner writes, everyone reads, and the one change a row takes is its revocation, once.
CREATE TABLE public.domain_grant (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    person_id bigint NOT NULL REFERENCES public.person (id),
    domain_id integer NOT NULL REFERENCES public.domain (id),
    granted_at timestamptz NOT NULL DEFAULT now(),
    granted_by text NOT NULL DEFAULT session_user,
    expires_at timestamptz NOT NULL,
    revoked_at timestamptz,
    revoked_by text,
    CONSTRAINT domain_grant_expires_after_granted CHECK (expires_at > granted_at),
    CONSTRAINT domain_grant_revoked_whole CHECK ((revoked_at IS NULL) = (revoked_by IS NULL))
);

CREATE INDEX domain_grant_of_person ON public.domain_grant (person_id) WHERE revoked_at IS NULL;

GRANT SELECT ON public.domain_grant TO PUBLIC;
REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON public.domain_grant FROM PUBLIC;

CREATE FUNCTION public.domain_grant_only_revoked() RETURNS trigger
LANGUAGE plpgsql
AS $revoke$
BEGIN
    -- Nested, because NEW and OLD are null in the statement trigger of TRUNCATE.
    IF TG_OP = 'UPDATE' THEN
        IF OLD.revoked_at IS NULL AND (NEW.id, NEW.person_id, NEW.domain_id, NEW.granted_at, NEW.granted_by, NEW.expires_at)
            IS NOT DISTINCT FROM (OLD.id, OLD.person_id, OLD.domain_id, OLD.granted_at, OLD.granted_by, OLD.expires_at) THEN
            NEW.revoked_at := now();
            NEW.revoked_by := session_user;
            RETURN NEW;
        END IF;
    END IF;

    RAISE EXCEPTION 'a grant is only revoked, once, and never changed nor dropped (% on %)', TG_OP, TG_TABLE_NAME
        USING ERRCODE = 'restrict_violation';
END
$revoke$;

CREATE TRIGGER domain_grant_only_revoked BEFORE UPDATE OR DELETE ON public.domain_grant FOR EACH ROW EXECUTE FUNCTION public.domain_grant_only_revoked();
CREATE TRIGGER domain_grant_never_emptied BEFORE TRUNCATE ON public.domain_grant FOR EACH STATEMENT EXECUTE FUNCTION public.domain_grant_only_revoked();
ALTER TABLE public.domain_grant ENABLE ALWAYS TRIGGER domain_grant_only_revoked;
ALTER TABLE public.domain_grant ENABLE ALWAYS TRIGGER domain_grant_never_emptied;

-- The load of a restore puts the grants back after the people (the 202611261606 as it was, with the table among the ones it accepts).
CREATE OR REPLACE FUNCTION public.restore_load(table_name text, rows jsonb) RETURNS bigint LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $load$
DECLARE
    target regclass;
    declared integer;
    part bigint;
    loaded bigint := 0;
BEGIN
    PERFORM public.restore_require_open();
    BEGIN
        IF table_name NOT IN ('public.domain', 'public.derivation_label', 'public.derivation_label_revocation', 'public.person', 'public.person_change', 'public.person_credential', 'public.domain_grant',
                              'public.sign_in_attempt', 'public.configuration_change', 'content.ingestion_batch', 'content.batch_origin', 'content.sanitization_version', 'content.item_text',
                              'content.item_cleared', 'content.reversal_map', 'content.item_emptied', 'content.replication_occurrence', 'content.replication_mark', 'content.marker_in_use',
                              'content.item_marker', 'content.sanitization_rerun', 'content.sanitization_rerun_item', 'content.date_shift',
                              'content.reversal_request', 'content.reversal_authorization', 'content.reversal_revelation') THEN
            RAISE EXCEPTION 'the table is not one the load puts back' USING ERRCODE = 'CE005';
        END IF;

        target := table_name::regclass;
        IF table_name LIKE 'content.%' THEN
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

    RETURN loaded;
END
$load$;
