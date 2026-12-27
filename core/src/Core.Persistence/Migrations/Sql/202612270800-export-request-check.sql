-- How the check of what a request to export would let out ended. None yet is null, apart from a check that could not be made, so that a request still to be checked is never taken for a checked one.
-- The findings are the number of the item, none when it is in no item, and the kind of each: never the text, where it is nor a name.
ALTER TABLE content.export_request
    ADD COLUMN check_outcome text,
    ADD COLUMN check_findings text,
    ADD CONSTRAINT export_request_check_outcome_listed CHECK (check_outcome IN ('clear', 'blocked', 'changed', 'unread')),
    ADD CONSTRAINT export_request_check_findings_form CHECK (check_findings ~ '^[0-9]*:(document|contact|map_name)(,[0-9]*:(document|contact|map_name)){0,20}$'),
    ADD CONSTRAINT export_request_check_whole CHECK ((check_findings IS NOT NULL) = (check_outcome IS NOT DISTINCT FROM 'blocked'));

COMMENT ON COLUMN content.export_request.check_outcome IS 'How the check of what would leave ended; null while it is still to be checked, and such a request is not to be approved.';

GRANT UPDATE (check_outcome, check_findings) ON content.export_request TO app;

CREATE OR REPLACE FUNCTION public.refuse_export_request_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF TG_OP <> 'UPDATE' OR (pg_catalog.to_jsonb(NEW) - 'dek_epoch' - 'dek_wrapped' - 'check_outcome' - 'check_findings')
        IS DISTINCT FROM (pg_catalog.to_jsonb(OLD) - 'dek_epoch' - 'dek_wrapped' - 'check_outcome' - 'check_findings') THEN
        RAISE EXCEPTION 'a request to export never changes nor goes: only the key that wraps its text is wrapped again, and its check is written'
            USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF NEW.check_outcome IS DISTINCT FROM OLD.check_outcome OR NEW.check_findings IS DISTINCT FROM OLD.check_findings THEN
        IF OLD.check_outcome IS NOT NULL OR NEW.dek_epoch <> OLD.dek_epoch OR NEW.dek_wrapped <> OLD.dek_wrapped
            OR (pg_catalog.current_setting('app.actor', true) LIKE 'system:_%') IS NOT TRUE THEN
            RAISE EXCEPTION 'the check of a request to export is written once, by the system, and with nothing else'
                USING ERRCODE = 'CE006', CONSTRAINT = 'export_request_check_once', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
        END IF;

        RETURN NEW;
    END IF;

    IF NOT (public.custody_event_of_this_transaction('content_epoch', NEW.dek_epoch, 'epoch_rotated')
        OR (NEW.dek_epoch = OLD.dek_epoch AND public.custody_event_of_this_transaction('domain', NEW.domain_id, 'domain_rewrapped'))) THEN
        RAISE EXCEPTION 'a key is wrapped again only with the event of the rotation or of the rewrap in the same transaction'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;
