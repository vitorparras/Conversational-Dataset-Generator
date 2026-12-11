-- The versions of the model and of the contract of the recognizer a batch went to the analysis under (issue 1117), as the language service declared them at the opening: written with the
-- batch and never changed after, whoever writes. A batch opened before, one turned back as it opens, or one whose service gave no version has none: null, never a value made up.
ALTER TABLE content.ingestion_batch
    ADD COLUMN model_version text,
    ADD COLUMN contract_version text,
    ADD CONSTRAINT ingestion_batch_model_version CHECK (model_version IS NULL OR pg_catalog.char_length(model_version) BETWEEN 1 AND 128),
    ADD CONSTRAINT ingestion_batch_contract_version CHECK (contract_version IS NULL OR pg_catalog.char_length(contract_version) BETWEEN 1 AND 128);

GRANT INSERT (model_version, contract_version) ON content.ingestion_batch TO app;

-- The versions never change after the opening, by any statement and any session, the owner and a replica one included, as what a submission brought never does (0039).
CREATE FUNCTION public.refuse_batch_versions_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF NEW.model_version IS DISTINCT FROM OLD.model_version OR NEW.contract_version IS DISTINCT FROM OLD.contract_version THEN
        RAISE EXCEPTION 'the versions of the recognizer of a batch never change after its opening'
            USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

CREATE TRIGGER batch_versions_are_never_changed BEFORE UPDATE ON content.ingestion_batch FOR EACH ROW EXECUTE FUNCTION public.refuse_batch_versions_change();
ALTER TABLE content.ingestion_batch ENABLE ALWAYS TRIGGER batch_versions_are_never_changed;
