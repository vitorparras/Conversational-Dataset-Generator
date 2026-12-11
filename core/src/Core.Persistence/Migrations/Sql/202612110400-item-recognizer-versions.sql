-- The versions of the model and of the contract of the recognizer that analysed an item (issue 1117): beside the item and not beside the batch, as decision 0015 has the version of the
-- model in each material processed, and two items of one batch can be answered by different models. The model is the one the answer of the analysis gave; the contract, the one the
-- analysis was asked under, which the recognizer confirms before it answers. Both are written in the very insert of the item and never change. An item written before the step, one not
-- analysed, or one whose answer gave no version the item can keep has none: null, never a value made up. The insert of the item is granted on the whole table (202612101500).
ALTER TABLE content.item_text
    ADD COLUMN model_version text,
    ADD COLUMN contract_version text,
    ADD CONSTRAINT item_text_model_version CHECK (model_version IS NULL OR pg_catalog.char_length(model_version) BETWEEN 1 AND 128),
    ADD CONSTRAINT item_text_contract_version CHECK (contract_version IS NULL OR pg_catalog.char_length(contract_version) BETWEEN 1 AND 128);

-- The versions never change after the insert, by any statement and any session, the owner and a replica one included, as what an item declares never does (0045).
CREATE FUNCTION public.refuse_item_versions_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF NEW.model_version IS DISTINCT FROM OLD.model_version OR NEW.contract_version IS DISTINCT FROM OLD.contract_version THEN
        RAISE EXCEPTION 'the versions of the recognizer of an item never change after the insert'
            USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

CREATE TRIGGER item_versions_are_never_changed BEFORE UPDATE ON content.item_text FOR EACH ROW EXECUTE FUNCTION public.refuse_item_versions_change();
ALTER TABLE content.item_text ENABLE ALWAYS TRIGGER item_versions_are_never_changed;
