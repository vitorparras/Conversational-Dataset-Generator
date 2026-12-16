-- What was marked on an item and not recorded goes with the text of the item: whichever way the item is emptied, the drafts of everyone on it are removed in the same transaction. It runs
-- as the discard of the drafts, the one actor who reaches the draft of another, and gives the actor back.
CREATE FUNCTION public.remove_drafts_of_emptied_item() RETURNS trigger
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog
AS $remove$
DECLARE
    declared text := coalesce(pg_catalog.current_setting('app.actor', true), '');
BEGIN
    PERFORM pg_catalog.set_config('app.actor', 'system:draft_discard', true);
    DELETE FROM content.annotation_draft d WHERE d.item_id = NEW.id AND d.domain_id = NEW.domain_id;
    PERFORM pg_catalog.set_config('app.actor', declared, true);
    RETURN NULL;
END
$remove$;
REVOKE ALL ON FUNCTION public.remove_drafts_of_emptied_item() FROM PUBLIC;

CREATE TRIGGER item_emptied_removes_its_drafts AFTER UPDATE ON content.item_text
    FOR EACH ROW WHEN (OLD.emptied_at IS NULL AND NEW.emptied_at IS NOT NULL) EXECUTE FUNCTION public.remove_drafts_of_emptied_item();
ALTER TABLE content.item_text ENABLE ALWAYS TRIGGER item_emptied_removes_its_drafts;
