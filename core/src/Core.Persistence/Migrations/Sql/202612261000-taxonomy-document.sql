-- The file of each version of the taxonomy, whole as the start read it: the identifiers and digests of the row do not say what a category meant once the file is changed or lost.
-- The digest the row already has proves the text, so no session writes another in its place. A version recorded before this has none until a start loads its own file.
ALTER TABLE content.taxonomy_version
    ADD COLUMN document text,
    ADD CONSTRAINT taxonomy_version_document CHECK (pg_catalog.encode(pg_catalog.sha256(pg_catalog.convert_to(document, 'UTF8')), 'hex') = digest);

GRANT INSERT (document), UPDATE (document) ON content.taxonomy_version TO app;

-- As the 202612181200 had it, with one more completion a version takes: each of the two columns goes once from nothing to its value, and nothing else changes.
CREATE OR REPLACE FUNCTION public.refuse_taxonomy_version_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF TG_OP = 'UPDATE' THEN
        IF NEW IS DISTINCT FROM OLD
            AND NEW.category_digests IS NOT DISTINCT FROM coalesce(OLD.category_digests, NEW.category_digests)
            AND NEW.document IS NOT DISTINCT FROM coalesce(OLD.document, NEW.document)
            AND pg_catalog.to_jsonb(NEW) - 'category_digests' - 'document' = pg_catalog.to_jsonb(OLD) - 'category_digests' - 'document' THEN
            RETURN NEW;
        END IF;
    END IF;

    RAISE EXCEPTION 'a version of the taxonomy is written once and never changes'
        USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
END
$refuse$;
