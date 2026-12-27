-- The version of the model has one form, its name, an at sign and its version, in the two columns that keep it: what leaves the system says it, and who receives it reads the name and the
-- version apart. One already kept with a hyphen before the version is written again in the form, the same model and the same version; one that says no version is none, as one the answer never gave.
-- The column is written again as a whole, and not by an update: no guard of the row is set aside, and the row policy hides no domain.
ALTER TABLE content.item_text
    DROP CONSTRAINT item_text_model_version,
    ALTER COLUMN model_version TYPE text USING CASE
        WHEN model_version ~ '^[A-Za-z0-9][A-Za-z0-9._-]*@[A-Za-z0-9][A-Za-z0-9._+-]*$' THEN model_version
        WHEN model_version ~ '^[A-Za-z0-9][A-Za-z0-9._-]*-[0-9][A-Za-z0-9._+]*$' THEN pg_catalog.regexp_replace(model_version, '-([0-9][A-Za-z0-9._+]*)$', '@\1') END,
    ADD CONSTRAINT item_text_model_version CHECK (model_version ~ '^[A-Za-z0-9][A-Za-z0-9._-]*@[A-Za-z0-9][A-Za-z0-9._+-]*$' AND pg_catalog.char_length(model_version) <= 128);

ALTER TABLE content.sanitization_rerun_item
    DROP CONSTRAINT sanitization_rerun_item_model_version,
    ALTER COLUMN model_version TYPE text USING CASE
        WHEN model_version ~ '^[A-Za-z0-9][A-Za-z0-9._-]*@[A-Za-z0-9][A-Za-z0-9._+-]*$' THEN model_version
        WHEN model_version ~ '^[A-Za-z0-9][A-Za-z0-9._-]*-[0-9][A-Za-z0-9._+]*$' THEN pg_catalog.regexp_replace(model_version, '-([0-9][A-Za-z0-9._+]*)$', '@\1') END,
    ADD CONSTRAINT sanitization_rerun_item_model_version CHECK (model_version ~ '^[A-Za-z0-9][A-Za-z0-9._-]*@[A-Za-z0-9][A-Za-z0-9._+-]*$' AND pg_catalog.char_length(model_version) <= 128);
