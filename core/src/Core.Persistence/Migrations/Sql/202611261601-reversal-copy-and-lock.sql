-- The refusals of the reversal by the database name what they refuse (issue 915): each CE007 carries a constraint of its own, so that the application tells a term not to come, an own
-- request, a request closed and an authorization that no longer holds apart, instead of taking every one for a request closed. A writer outside the serializable transaction of the storage no
-- longer leaves two authorizations in force: the check of the one in force runs under a lock on the request. The copy carries the shift of the dates and the reversal (issue 909), and
-- the load puts them back while the window of the restore is open, the one time a row comes back as the copy had it: an authorization already expired, a revelation by it and rows
-- whose events are not of the transaction of the load. Every other clause is the one of the 202611251200, of the 202611261400 and of the 202611191200, as it was.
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

    IF NEW.valid_until <= pg_catalog.now() THEN
        RAISE EXCEPTION 'an authorization holds until a moment to come'
            USING ERRCODE = 'CE007', CONSTRAINT = 'reversal_authorization_term', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF EXISTS (SELECT 1 FROM content.reversal_request r WHERE r.id = NEW.request_id AND r.domain_id = NEW.domain_id AND r.requested_by = NEW.authorized_by) THEN
        RAISE EXCEPTION 'who asked for a reversal does not authorize it'
            USING ERRCODE = 'CE007', CONSTRAINT = 'reversal_authorization_self', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    -- Under read committed each statement below reads what committed before it, so the lock on the request makes a second writer wait for the first and then see its row. Under
    -- repeatable read the check reads the snapshot of the start, which no lock renews; the serializable transaction meets the other at its commit.
    IF pg_catalog.current_setting('transaction_isolation') = 'repeatable read' THEN
        RAISE EXCEPTION 'an authorization is written under read committed or serializable'
            USING ERRCODE = 'CE007', CONSTRAINT = 'reversal_authorization_isolation', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    ELSIF pg_catalog.current_setting('transaction_isolation') <> 'serializable' THEN
        PERFORM pg_catalog.pg_advisory_xact_lock(pg_catalog.hashtextextended('reversal_authorization/' || NEW.request_id, 0));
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
    IF public.restore_window_is_open() THEN
        RETURN NEW;
    END IF;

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

CREATE OR REPLACE FUNCTION public.refuse_reversal_without_event() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF public.restore_window_is_open() THEN
        RETURN NULL;
    END IF;

    IF NOT public.custody_event_of_this_transaction(TG_ARGV[0], NEW.id, TG_ARGV[1]) THEN
        RAISE EXCEPTION 'a request to reverse a marker and its authorization are written only with their event in the same transaction'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NULL;
END
$refuse$;

-- The load of a restore puts the shift and the reversal back, each request before its authorizations and each authorization before its revelation (the 202611191200 as it was, with
-- the four tables among the ones it accepts).
CREATE OR REPLACE FUNCTION public.restore_load(table_name text, rows jsonb) RETURNS bigint LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $load$
DECLARE
    target regclass;
    declared integer;
    part bigint;
    loaded bigint := 0;
BEGIN
    PERFORM public.restore_require_open();
    BEGIN
        IF table_name NOT IN ('public.domain', 'public.derivation_label', 'public.derivation_label_revocation', 'public.person', 'public.person_change', 'public.person_credential',
                              'public.sign_in_attempt', 'public.configuration_change', 'content.ingestion_batch', 'content.batch_origin', 'content.sanitization_version', 'content.item_text',
                              'content.reversal_map', 'content.item_emptied', 'content.replication_occurrence', 'content.replication_mark', 'content.date_shift',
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
