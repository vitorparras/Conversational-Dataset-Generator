-- The check of an entry of the glossary runs after it is written: the row says whether the entry waits for the check, holds or was refused, and how far the check went. The rows in checking are
-- the queue, so a process that ends leaves nothing to put back. The entries written until here were checked before they were written, and hold.
ALTER TABLE content.glossary_entry
    ADD COLUMN state text NOT NULL DEFAULT 'holds' CONSTRAINT glossary_entry_state_known CHECK (state IN ('checking', 'holds', 'refused')),
    ADD COLUMN checked_items integer NOT NULL DEFAULT 0,
    ADD COLUMN checked_to bigint NOT NULL DEFAULT 0,
    ADD COLUMN items_to_check integer NOT NULL DEFAULT 0,
    ADD COLUMN unopened_items integer NOT NULL DEFAULT 0,
    ADD CONSTRAINT glossary_entry_check_counts CHECK (unopened_items >= 0 AND unopened_items <= checked_items AND checked_items <= items_to_check AND checked_to >= 0),
    DROP CONSTRAINT glossary_entry_replaced_once;
ALTER TABLE content.glossary_entry ALTER COLUMN state SET DEFAULT 'checking';

-- One that was refused took the place of none, and leaves it to another.
CREATE UNIQUE INDEX glossary_entry_replaced_once ON content.glossary_entry (replaces) WHERE state <> 'refused';

-- How an entry is born is not the application's to say: only the check moves it on.
GRANT UPDATE (state, checked_items, checked_to, items_to_check, unopened_items) ON content.glossary_entry TO app;

-- Who annotates sees an entry only once it holds; who curates the domain and a work of the system see it from the start.
CREATE POLICY glossary_entry_holds_for_who_annotates ON content.glossary_entry AS RESTRICTIVE FOR SELECT
    USING (state = 'holds' OR (SELECT pg_catalog.current_setting('app.actor', true) LIKE 'system:_%'
        OR public.function_in(public.declared_person(), public.declared_domain()) IS NOT DISTINCT FROM 'Curadoria do acervo'));

-- As the 202612152200 had it, with the one change more an entry has: the check moves on the one that waits for it, and nothing else of the row.
CREATE OR REPLACE FUNCTION public.refuse_glossary_entry_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
DECLARE
    checked CONSTANT text[] := '{state,checked_items,checked_to,items_to_check,unopened_items}';
BEGIN
    IF TG_OP <> 'UPDATE' THEN
        RAISE EXCEPTION 'an entry of the glossary is never removed: another one replaces it'
            USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF OLD.state = 'checking' AND pg_catalog.current_setting('app.actor', true) = 'system:glossary_check' AND NEW.checked_to >= OLD.checked_to
        AND pg_catalog.to_jsonb(NEW) - checked IS NOT DISTINCT FROM pg_catalog.to_jsonb(OLD) - checked THEN
        RETURN NEW;
    END IF;

    IF pg_catalog.to_jsonb(NEW) - '{dek_epoch,dek_wrapped}'::text[] IS DISTINCT FROM pg_catalog.to_jsonb(OLD) - '{dek_epoch,dek_wrapped}'::text[] THEN
        RAISE EXCEPTION 'an entry of the glossary never changes: another one replaces it'
            USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF NOT (public.custody_event_of_this_transaction('content_epoch', NEW.dek_epoch, 'epoch_rotated')
        OR (NEW.dek_epoch = OLD.dek_epoch AND public.custody_event_of_this_transaction('domain', NEW.domain_id, 'domain_rewrapped'))) THEN
        RAISE EXCEPTION 'a key is wrapped again only with the event of the rotation or of the rewrap in the same transaction'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

-- As the 202612160000 had it, with a doubt open again once the entry that answered it was refused: another entry may answer it.
CREATE OR REPLACE FUNCTION public.refuse_glossary_doubt_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF TG_OP = 'UPDATE' THEN
        IF (NEW.id, NEW.domain_id, NEW.item_id, NEW.raised_by, NEW.raised_at) IS NOT DISTINCT FROM (OLD.id, OLD.domain_id, OLD.item_id, OLD.raised_by, OLD.raised_at) THEN
            IF NEW.term IS NULL AND NEW.answered_by IS NOT DISTINCT FROM OLD.answered_by THEN
                RETURN NEW;
            END IF;

            IF NEW.answered_by IS DISTINCT FROM OLD.answered_by AND NEW.answered_by IS NOT NULL
                AND (OLD.answered_by IS NULL OR EXISTS (SELECT 1 FROM content.glossary_entry e WHERE e.id = OLD.answered_by AND e.state = 'refused'))
                AND (NEW.term, NEW.dek_epoch, NEW.dek_wrapped) IS NOT DISTINCT FROM (OLD.term, OLD.dek_epoch, OLD.dek_wrapped) THEN
                IF public.function_in(public.declared_person(), NEW.domain_id) IS DISTINCT FROM 'Curadoria do acervo' THEN
                    RAISE EXCEPTION 'a doubt is answered by who curates the domain'
                        USING ERRCODE = 'CE007', CONSTRAINT = 'glossary_doubt_answered_by_the_curation', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
                END IF;

                RETURN NEW;
            END IF;

            IF (NEW.term, NEW.answered_by) IS NOT DISTINCT FROM (OLD.term, OLD.answered_by) THEN
                IF NOT (public.custody_event_of_this_transaction('content_epoch', NEW.dek_epoch, 'epoch_rotated')
                    OR (NEW.dek_epoch = OLD.dek_epoch AND public.custody_event_of_this_transaction('domain', NEW.domain_id, 'domain_rewrapped'))) THEN
                    RAISE EXCEPTION 'a key is wrapped again only with the event of the rotation or of the rewrap in the same transaction'
                        USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
                END IF;

                RETURN NEW;
            END IF;
        END IF;
    END IF;

    RAISE EXCEPTION 'a doubt is answered once, loses its term when the text changes, and never changes otherwise'
        USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
END
$refuse$;
