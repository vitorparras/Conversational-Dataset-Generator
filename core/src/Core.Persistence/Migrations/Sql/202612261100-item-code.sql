-- The code of an item: sixteen letters and digits drawn when the item is written, which say nothing of its number, its batch nor the order it came in, and by which the draw of a campaign is
-- redone outside the system. The digest comes before the letters because a random uuid has bits that are always the same.
CREATE FUNCTION public.draw_item_code() RETURNS text
LANGUAGE sql VOLATILE
SET search_path = pg_catalog
AS $draw$
    WITH drawn AS MATERIALIZED (SELECT sha256(uuid_send(gen_random_uuid())) AS random)
    SELECT string_agg(substr('ABCDEFGHJKLMNPQRSTUVWXYZ23456789', (get_byte(d.random, n.place) & 31) + 1, 1), '' ORDER BY n.place) FROM drawn d CROSS JOIN generate_series(0, 15) AS n (place)
$draw$;

-- The default is asked once for each row, so the items already here get a code of their own in this very statement.
ALTER TABLE content.item_text
    ADD COLUMN code text NOT NULL DEFAULT public.draw_item_code(),
    ADD CONSTRAINT item_text_code_is_drawn CHECK (code ~ '^[A-HJ-NP-Z2-9]{16}$'),
    ADD CONSTRAINT item_text_code_is_of_one_item UNIQUE (domain_id, code);

-- The code never changes either, by any statement and any session.
CREATE OR REPLACE FUNCTION public.refuse_item_structure_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF NEW.code IS DISTINCT FROM OLD.code OR NEW.position IS DISTINCT FROM OLD.position OR NEW.replies_to IS DISTINCT FROM OLD.replies_to OR NEW.said_at IS DISTINCT FROM OLD.said_at
       OR NEW.author_marker IS DISTINCT FROM OLD.author_marker THEN
        RAISE EXCEPTION 'the code and the structure of an item never change after the insert'
            USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

-- The list of the items carries the code too, so that a draw reads it without a read of the table of the texts, which the audit of the server counts as one. The row policy is lifted for the
-- owner only while the migration looks at every domain, in this transaction.
ALTER TABLE content.item_listing ADD COLUMN code text;
ALTER TABLE content.item_text NO FORCE ROW LEVEL SECURITY;
ALTER TABLE content.item_listing NO FORCE ROW LEVEL SECURITY;
UPDATE content.item_listing l SET code = t.code FROM content.item_text t WHERE t.id = l.item_id;
ALTER TABLE content.item_listing FORCE ROW LEVEL SECURITY;
ALTER TABLE content.item_text FORCE ROW LEVEL SECURITY;
ALTER TABLE content.item_listing ALTER COLUMN code SET NOT NULL;

CREATE OR REPLACE FUNCTION public.record_item_listing() RETURNS trigger
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog
AS $record$
BEGIN
    IF NOT public.restore_window_is_open() THEN
        INSERT INTO content.item_listing (domain_id, item_id, batch_id, recorded_at, accommodated_into, position, replies_to, said_at, author_marker, code)
        VALUES (NEW.domain_id, NEW.id, NEW.batch_id, NEW.recorded_at, NEW.accommodated_into, NEW.position, NEW.replies_to, NEW.said_at, NEW.author_marker, NEW.code)
        ON CONFLICT (item_id) DO NOTHING;
    END IF;

    RETURN NULL;
END
$record$;

-- By what the items of a campaign were drawn: every campaign opened until here by the number of the item, and it stays so, since a draw is only redone by what it was made with.
ALTER TABLE content.campaign ADD COLUMN drawn_by text NOT NULL DEFAULT 'number', ADD CONSTRAINT campaign_drawn_by_known CHECK (drawn_by IN ('number', 'code'));
ALTER TABLE content.campaign ALTER COLUMN drawn_by DROP DEFAULT;
GRANT INSERT (drawn_by) ON content.campaign TO app;
