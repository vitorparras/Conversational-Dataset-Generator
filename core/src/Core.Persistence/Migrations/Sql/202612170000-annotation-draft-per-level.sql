-- A person keeps one draft of an item for each level, the item and the whole material of it, so that neither takes the place of the other. A draft kept before stays at the level it says it
-- was marked for.
ALTER TABLE content.annotation_draft
    DROP CONSTRAINT annotation_draft_one_for_each,
    ADD CONSTRAINT annotation_draft_one_for_each UNIQUE (item_id, person_id, whole);

-- As the 202612151800 had it, and the annotation of an item takes with it only the draft of the item, and leaves the one its author marked for the whole material.
CREATE OR REPLACE FUNCTION public.remove_recorded_draft() RETURNS trigger
LANGUAGE plpgsql
AS $remove$
BEGIN
    DELETE FROM content.annotation_draft d
    WHERE d.person_id = NEW.author_id
        AND ((NOT d.whole AND d.item_id = NEW.item_id) OR (d.whole AND d.item_id IN (SELECT l.item_id FROM content.item_listing l WHERE l.batch_id = NEW.batch_id)));
    RETURN NULL;
END
$remove$;
