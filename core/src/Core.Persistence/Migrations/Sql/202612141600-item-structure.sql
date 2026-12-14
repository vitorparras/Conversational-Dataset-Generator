-- Where an item stands in its material (issue 126): its position, the message it answers, the moment it was said and the marker of its author, written in the very insert of the item and
-- never changed, so that the reading shows a conversation by its moments and never by the order of the file. The author is the marker the pseudonymization drew for that name, never the
-- name: the column holds only a marker of a person, which keeps nothing of an original, as content.item_marker does. An item written before this step holds none of the four, and the
-- reading says its structure was not declared instead of inventing an order; the ingestion writes them for every item it adds from here on, which its tests prove.
ALTER TABLE content.item_text
    ADD COLUMN position integer,
    ADD COLUMN replies_to integer,
    ADD COLUMN said_at timestamptz,
    ADD COLUMN author_marker text,
    ADD CONSTRAINT item_text_position_counted CHECK (position >= 0),
    ADD CONSTRAINT item_text_replies_to_another CHECK (replies_to >= 0 AND replies_to <> position),
    ADD CONSTRAINT item_text_author_is_a_marker CHECK (author_marker ~ '^PESSOA_[0-9]{8}$'),
    ADD CONSTRAINT item_text_structure_needs_position CHECK (position IS NOT NULL OR (replies_to IS NULL AND said_at IS NULL AND author_marker IS NULL));

-- The four never change after the insert, by any statement and any session, the owner and a replica one included, as the form received never does (0045).
CREATE FUNCTION public.refuse_item_structure_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF NEW.position IS DISTINCT FROM OLD.position OR NEW.replies_to IS DISTINCT FROM OLD.replies_to OR NEW.said_at IS DISTINCT FROM OLD.said_at
       OR NEW.author_marker IS DISTINCT FROM OLD.author_marker THEN
        RAISE EXCEPTION 'the structure of an item never changes after the insert'
            USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

CREATE TRIGGER item_structure_is_never_changed BEFORE UPDATE ON content.item_text FOR EACH ROW EXECUTE FUNCTION public.refuse_item_structure_change();
ALTER TABLE content.item_text ENABLE ALWAYS TRIGGER item_structure_is_never_changed;

-- The list of the items carries the structure too, so that the outline of a material is read without a read of the table of the texts, which the audit of the server counts as one (202612131600).
ALTER TABLE content.item_listing
    ADD COLUMN position integer,
    ADD COLUMN replies_to integer,
    ADD COLUMN said_at timestamptz,
    ADD COLUMN author_marker text;

CREATE OR REPLACE FUNCTION public.record_item_listing() RETURNS trigger
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog
AS $record$
BEGIN
    IF NOT public.restore_window_is_open() THEN
        INSERT INTO content.item_listing (domain_id, item_id, batch_id, recorded_at, accommodated_into, position, replies_to, said_at, author_marker)
        VALUES (NEW.domain_id, NEW.id, NEW.batch_id, NEW.recorded_at, NEW.accommodated_into, NEW.position, NEW.replies_to, NEW.said_at, NEW.author_marker)
        ON CONFLICT (item_id) DO NOTHING;
    END IF;

    RETURN NULL;
END
$record$;
