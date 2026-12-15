-- The scope of an annotation: the block its item is in, by the first and the last item of it and never by the number of the block, which another size would give to other items; whether
-- any item outside the block was read; and how many items were read. An annotation of a material as a whole has no block nor neighbour. Every annotation from now on carries it: the
-- ones recorded before this migration keep it null, and only they, since what was not observed is not rebuilt. The moment of the migration is fixed in the check, so that the
-- annotations of a copy taken before it are still put back by a restore.
ALTER TABLE content.annotation
    ADD COLUMN scope_first_item bigint,
    ADD COLUMN scope_last_item bigint,
    ADD COLUMN scope_neighbour_read boolean,
    ADD COLUMN scope_items_read integer,
    ADD CONSTRAINT annotation_scope_first_item FOREIGN KEY (scope_first_item, domain_id) REFERENCES content.item_text (id, domain_id),
    ADD CONSTRAINT annotation_scope_last_item FOREIGN KEY (scope_last_item, domain_id) REFERENCES content.item_text (id, domain_id),
    ADD CONSTRAINT annotation_scope_form CHECK (
        num_nonnulls(scope_first_item, scope_last_item, scope_neighbour_read, scope_items_read) = 0
        OR (coalesce(scope_items_read, -1) >= 0 AND num_nonnulls(scope_first_item, scope_last_item, scope_neighbour_read) = CASE WHEN target_kind = 'batch' THEN 0 ELSE 3 END)),
    ADD CONSTRAINT annotation_scope_neighbour_is_read CHECK (NOT scope_neighbour_read OR scope_items_read > 0);

DO $required$
BEGIN
    EXECUTE pg_catalog.format(
        'ALTER TABLE content.annotation ADD CONSTRAINT annotation_scope_required CHECK (scope_items_read IS NOT NULL OR recorded_at < %L::timestamptz)', pg_catalog.now());
END
$required$;

GRANT INSERT (scope_first_item, scope_last_item, scope_neighbour_read, scope_items_read) ON content.annotation TO app;

-- The draft says whether it was marked for the whole material, so that it never comes back as a draft of the item; the ones kept before were all of an item.
ALTER TABLE content.annotation_draft ADD COLUMN whole boolean NOT NULL DEFAULT false;
GRANT INSERT (whole), UPDATE (whole) ON content.annotation_draft TO app;

-- As the 202612151400 had it, and the annotation of a material as a whole takes with it the drafts its author marked for the whole, on whichever item of it they were.
CREATE OR REPLACE FUNCTION public.remove_recorded_draft() RETURNS trigger
LANGUAGE plpgsql
AS $remove$
BEGIN
    DELETE FROM content.annotation_draft d
    WHERE d.person_id = NEW.author_id
        AND (d.item_id = NEW.item_id OR (d.whole AND d.item_id IN (SELECT l.item_id FROM content.item_listing l WHERE l.batch_id = NEW.batch_id)));
    RETURN NULL;
END
$remove$;

DROP TRIGGER annotation_removes_its_draft ON content.annotation;
CREATE TRIGGER annotation_removes_its_draft AFTER INSERT ON content.annotation FOR EACH ROW WHEN (NEW.target_kind <> 'span') EXECUTE FUNCTION public.remove_recorded_draft();
