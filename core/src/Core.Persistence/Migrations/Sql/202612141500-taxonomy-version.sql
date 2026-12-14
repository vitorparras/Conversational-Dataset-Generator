-- The versions of the taxonomy of each domain (issue 120, decision 0004): the start loads the file of every domain and writes here, once, each version it has not seen, as the work
-- of the system system:taxonomy; a row never changes. The row keeps what an annotation names and what tells two files apart: the version the file declares, the SHA-256 of its
-- bytes, the identifiers of the categories in the order of the file (decision 0031), each after its parent and a slash when it has one, the values of the axes as axis/value and
-- the reasons for not deciding, one per line. Identifiers only, never a label or a definition, so the table holds no word of the content and every session may read it.
SELECT public.create_content_table('taxonomy_version',
    $columns$version text NOT NULL,
     digest text NOT NULL,
     categories text NOT NULL,
     axis_values text,
     undecided_reasons text NOT NULL,
     loaded_at timestamp with time zone NOT NULL DEFAULT now(),
     CONSTRAINT taxonomy_version_digest_unique UNIQUE (domain_id, digest),
     CONSTRAINT taxonomy_version_unique UNIQUE (domain_id, version),
     CONSTRAINT taxonomy_version_form CHECK (version ~ '^[a-z0-9][a-z0-9._-]{0,63}$'),
     CONSTRAINT taxonomy_version_digest CHECK (digest ~ '^[0-9a-f]{64}$'),
     CONSTRAINT taxonomy_version_categories CHECK (categories ~ '^([a-z0-9][a-z0-9._-]{0,63}/)?[a-z0-9][a-z0-9._-]{0,63}(\n([a-z0-9][a-z0-9._-]{0,63}/)?[a-z0-9][a-z0-9._-]{0,63})*$'),
     CONSTRAINT taxonomy_version_axis_values CHECK (axis_values ~ '^[a-z0-9][a-z0-9._-]{0,63}/[a-z0-9][a-z0-9._-]{0,63}(\n[a-z0-9][a-z0-9._-]{0,63}/[a-z0-9][a-z0-9._-]{0,63})*$'),
     CONSTRAINT taxonomy_version_undecided_reasons CHECK (undecided_reasons ~ '^[a-z0-9][a-z0-9._-]{0,63}(\n[a-z0-9][a-z0-9._-]{0,63})*$')$columns$);

GRANT SELECT ON content.taxonomy_version TO PUBLIC;
GRANT INSERT (domain_id, version, digest, categories, axis_values, undecided_reasons) ON content.taxonomy_version TO app;

-- Written once: no UPDATE, no DELETE, by any session, and no TRUNCATE (CE006, as the other refusals of the content).
CREATE FUNCTION public.refuse_taxonomy_version_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    RAISE EXCEPTION 'a version of the taxonomy is written once and never changes'
        USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
END
$refuse$;

CREATE TRIGGER taxonomy_version_is_written_once BEFORE UPDATE OR DELETE ON content.taxonomy_version FOR EACH ROW EXECUTE FUNCTION public.refuse_taxonomy_version_change();
CREATE TRIGGER taxonomy_version_is_never_truncated BEFORE TRUNCATE ON content.taxonomy_version FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_taxonomy_version_change();
ALTER TABLE content.taxonomy_version ENABLE ALWAYS TRIGGER taxonomy_version_is_written_once;
ALTER TABLE content.taxonomy_version ENABLE ALWAYS TRIGGER taxonomy_version_is_never_truncated;

-- The domain a transaction declared, as the 202612140700 had it, with one more work of the system: the load of the taxonomies at the start, which goes through every domain.
CREATE OR REPLACE FUNCTION public.declared_domain() RETURNS integer
LANGUAGE sql STABLE PARALLEL SAFE
RETURN (
    SELECT declared.domain_id
    FROM (SELECT nullif(pg_catalog.current_setting('app.domain', true), '')::integer AS domain_id,
                 coalesce(pg_catalog.current_setting('app.actor', true), '') AS actor) declared
    WHERE declared.actor IN ('system:sanitization_rerun', 'system:rotation', 'system:rewrap', 'system:copy', 'system:recovery_rehearsal', 'system:guarantee_check',
                             'system:submission_cleanup', 'system:taxonomy')
        OR (declared.actor = 'system:event_domain' AND public.event_domain_probing())
        OR EXISTS (SELECT 1 FROM public.domain_grant g JOIN public.person p ON p.id = g.person_id AND p.active
                   WHERE g.person_id = CASE WHEN declared.actor ~ '^person:[1-9][0-9]{0,17}$' THEN substr(declared.actor, 8)::bigint END
                       AND g.domain_id = declared.domain_id AND g.revoked_at IS NULL AND g.expires_at > now()));

-- The load of a restore, as the 202612140700 had it, with the versions of the taxonomy among the tables it puts back.
CREATE OR REPLACE FUNCTION public.restore_load(table_name text, rows jsonb) RETURNS bigint LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $load$
DECLARE
    target regclass;
    declared integer;
    part bigint;
    loaded bigint := 0;
    previous_actor text := pg_catalog.current_setting('app.actor', true);
    previous_domain text := pg_catalog.current_setting('app.domain', true);
BEGIN
    PERFORM public.restore_require_open();
    BEGIN
        IF table_name NOT IN ('public.domain', 'public.derivation_label', 'public.derivation_label_revocation', 'public.person', 'public.person_change', 'public.person_credential', 'public.domain_grant',
                              'public.custodian', 'public.sign_in_attempt', 'public.configuration_change', 'content.ingestion_batch', 'content.batch_origin', 'content.sanitization_version',
                              'content.item_text', 'content.item_listing', 'content.item_cleared', 'content.reversal_map', 'content.item_emptied', 'content.replication_occurrence',
                              'content.replication_mark', 'content.marker_in_use', 'content.item_marker', 'content.sanitization_rerun', 'content.sanitization_rerun_item', 'content.date_shift',
                              'content.reversal_request', 'content.reversal_authorization', 'content.reversal_revelation',
                              'content.taxonomy_version') THEN
            RAISE EXCEPTION 'the table is not one the load puts back' USING ERRCODE = 'CE005';
        END IF;

        target := table_name::regclass;
        IF table_name LIKE 'content.%' THEN
            PERFORM pg_catalog.set_config('app.actor', 'system:copy', true);
            FOR declared IN SELECT DISTINCT (r ->> 'domain_id')::integer FROM jsonb_array_elements(rows) r LOOP
                PERFORM pg_catalog.set_config('app.domain', declared::text, true);
                EXECUTE format('INSERT INTO %s OVERRIDING SYSTEM VALUE SELECT * FROM jsonb_populate_recordset(NULL::%s, $1) WHERE domain_id = $2', target, target) USING rows, declared;
                GET DIAGNOSTICS part = ROW_COUNT;
                loaded := loaded + part;
            END LOOP;
        ELSE
            EXECUTE format('INSERT INTO %s OVERRIDING SYSTEM VALUE SELECT * FROM jsonb_populate_recordset(NULL::%s, $1)', target, target) USING rows;
            GET DIAGNOSTICS loaded = ROW_COUNT;
        END IF;

        IF table_name = 'public.person' THEN
            INSERT INTO public.restore_inactive SELECT id FROM public.person WHERE NOT active;
            UPDATE public.person SET active = true WHERE NOT active;
        END IF;

        IF table_name NOT IN ('public.derivation_label', 'public.derivation_label_revocation', 'public.person_credential') AND loaded > 0 THEN
            PERFORM pg_catalog.setval(pg_catalog.pg_get_serial_sequence(table_name, 'id')::regclass, (SELECT max((r ->> 'id')::bigint) FROM jsonb_array_elements(rows) r));
        END IF;
    EXCEPTION WHEN OTHERS THEN
        PERFORM public.restore_close(false);
        RETURN -1;
    END;

    PERFORM pg_catalog.set_config('app.actor', coalesce(previous_actor, ''), true);
    PERFORM pg_catalog.set_config('app.domain', coalesce(previous_domain, ''), true);
    RETURN loaded;
END
$load$;
