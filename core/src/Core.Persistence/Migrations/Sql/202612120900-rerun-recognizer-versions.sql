-- The versions of the model and of the contract of the recognizer that answered the new analysis of an item rerun: in the row of the item in its request, so
-- that the item keeps the versions of the analysis it came in with (202612110400), never changed, and each rerun keeps its own. They are written with the conclusion of the item, and
-- only for an item rerun with a new analysis: the contract is the one it was asked under, so a row with none says the rerun asked no new analysis, and the model, the one the answer
-- gave, none when it gave none the row can keep. A row concluded before the step has none.
ALTER TABLE content.sanitization_rerun_item
    ADD COLUMN model_version text,
    ADD COLUMN contract_version text,
    ADD CONSTRAINT sanitization_rerun_item_model_version CHECK (model_version IS NULL OR pg_catalog.char_length(model_version) BETWEEN 1 AND 128),
    ADD CONSTRAINT sanitization_rerun_item_contract_version CHECK (contract_version IS NULL OR pg_catalog.char_length(contract_version) BETWEEN 1 AND 128),
    ADD CONSTRAINT sanitization_rerun_item_versions CHECK ((model_version IS NULL OR contract_version IS NOT NULL)
        AND (contract_version IS NULL OR result IN ('identical', 'replaced')));

GRANT UPDATE (model_version, contract_version) ON content.sanitization_rerun_item TO app;
