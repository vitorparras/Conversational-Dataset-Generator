-- The code and the structure the list of the items carries never change after the insert either, by any statement and any session, as in the table of the texts they are a copy of: a draw is
-- redone from the code of the list, and one changed there would say another draw. The other columns of the list are not held by this.
CREATE TRIGGER item_listing_structure_is_never_changed BEFORE UPDATE ON content.item_listing FOR EACH ROW EXECUTE FUNCTION public.refuse_item_structure_change();
ALTER TABLE content.item_listing ENABLE ALWAYS TRIGGER item_listing_structure_is_never_changed;
