-- The digest the origin informed for the file it handed over (issue 1119), kept beside the receipt with the algorithm it was computed with, as the origin informed it: MD5 or SHA-1, in
-- lowercase hexadecimal. It is kept and shown, never checked against the bytes and never part of the chain: the SHA-256 the submission computed (0039) is the one digest that recognizes a
-- repeat and backs the custody. Both or none, only with a submission, written in the very insert of the batch and never changed. A batch opened before, or one whose origin informed no
-- digest, has none: null, never a value made up.
ALTER TABLE content.ingestion_batch
    ADD COLUMN declared_digest_algorithm text,
    ADD COLUMN declared_digest text,
    ADD CONSTRAINT ingestion_batch_declared_digest CHECK (
        (declared_digest_algorithm IS NULL) = (declared_digest IS NULL)
        AND (declared_digest_algorithm IS NULL OR (submission IS NOT NULL AND ((declared_digest_algorithm = 'md5' AND declared_digest ~ '^[0-9a-f]{32}$')
            OR (declared_digest_algorithm = 'sha1' AND declared_digest ~ '^[0-9a-f]{40}$')))));

GRANT INSERT (declared_digest_algorithm, declared_digest) ON content.ingestion_batch TO app;

-- What the origin informed never changes after the opening, by any statement and any session, the owner and a replica one included, as the receipt never does (0039).
CREATE FUNCTION public.refuse_batch_declared_digest_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF NEW.declared_digest_algorithm IS DISTINCT FROM OLD.declared_digest_algorithm OR NEW.declared_digest IS DISTINCT FROM OLD.declared_digest THEN
        RAISE EXCEPTION 'the digest the origin informed never changes after the opening of its batch'
            USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

CREATE TRIGGER batch_declared_digest_is_never_changed BEFORE UPDATE ON content.ingestion_batch FOR EACH ROW EXECUTE FUNCTION public.refuse_batch_declared_digest_change();
ALTER TABLE content.ingestion_batch ENABLE ALWAYS TRIGGER batch_declared_digest_is_never_changed;
