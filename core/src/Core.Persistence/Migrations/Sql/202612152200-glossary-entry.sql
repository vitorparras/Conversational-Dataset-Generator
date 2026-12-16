-- The entries of the glossary of a domain: a term, what it means in that material, in which context it appears, a synthetic example and, when the term has a common meaning too, that
-- meaning and what tells the two apart, each sealed with the key of the row. An entry holds from the moment the database writes it. Nothing changes one after: an entry that replaces
-- another is a row of its own that names it, and the one replaced stays.
SELECT public.create_content_table('glossary_entry',
    $columns$term bytea NOT NULL,
     meaning bytea NOT NULL,
     usage_context bytea NOT NULL,
     example bytea NOT NULL,
     common_meaning bytea,
     distinction bytea,
     dek_epoch integer NOT NULL,
     dek_wrapped bytea NOT NULL,
     written_by bigint NOT NULL REFERENCES public.person (id),
     written_at timestamptz NOT NULL DEFAULT pg_catalog.clock_timestamp(),
     replaces bigint,
     CONSTRAINT glossary_entry_key CHECK (dek_epoch > 0),
     CONSTRAINT glossary_entry_senses_are_told_apart CHECK ((common_meaning IS NULL) = (distinction IS NULL)),
     CONSTRAINT glossary_entry_replaces_an_earlier CHECK (replaces < id),
     CONSTRAINT glossary_entry_id_domain UNIQUE (id, domain_id),
     CONSTRAINT glossary_entry_replaced_once UNIQUE (replaces),
     CONSTRAINT glossary_entry_replaces_of_the_domain FOREIGN KEY (replaces, domain_id) REFERENCES content.glossary_entry (id, domain_id)$columns$);

COMMENT ON COLUMN content.glossary_entry.term IS 'protected:texto-bruto';
COMMENT ON COLUMN content.glossary_entry.meaning IS 'protected:texto-bruto';
COMMENT ON COLUMN content.glossary_entry.usage_context IS 'protected:texto-bruto';
COMMENT ON COLUMN content.glossary_entry.example IS 'protected:texto-bruto';
COMMENT ON COLUMN content.glossary_entry.common_meaning IS 'protected:texto-bruto';
COMMENT ON COLUMN content.glossary_entry.distinction IS 'protected:texto-bruto';
COMMENT ON COLUMN content.glossary_entry.dek_wrapped IS 'protected:texto-bruto';

-- An entry never changes: only the key that wraps its text is wrapped again, and only with the event of the rotation or of the rewrap in the same transaction.
CREATE FUNCTION public.refuse_glossary_entry_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF TG_OP <> 'UPDATE' THEN
        RAISE EXCEPTION 'an entry of the glossary is never removed: another one replaces it'
            USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF pg_catalog.to_jsonb(NEW) - '{dek_epoch,dek_wrapped}'::text[] IS DISTINCT FROM pg_catalog.to_jsonb(OLD) - '{dek_epoch,dek_wrapped}'::text[] THEN
        RAISE EXCEPTION 'an entry of the glossary never changes: another one replaces it'
            USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF NOT (public.custody_event_of_this_transaction('content_epoch', NEW.dek_epoch, 'epoch_rotated')
        OR (NEW.dek_epoch = OLD.dek_epoch AND public.custody_event_of_this_transaction('domain', NEW.domain_id, 'domain_rewrapped'))) THEN
        RAISE EXCEPTION 'a key is wrapped again only with the event of the rotation or of the rewrap in the same transaction'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

-- Only who curates the domain writes an entry, in their own name.
CREATE FUNCTION public.refuse_glossary_entry_of_another() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    -- A row of a domain other than the declared one, or with none declared, is the row policy's to refuse, with its own refusal.
    IF public.restore_window_is_open() OR public.declared_domain() IS NULL OR NEW.domain_id IS DISTINCT FROM public.declared_domain() THEN
        RETURN NEW;
    END IF;

    IF NEW.written_by IS DISTINCT FROM public.declared_person() OR public.function_in(NEW.written_by, NEW.domain_id) IS DISTINCT FROM 'Curadoria do acervo' THEN
        RAISE EXCEPTION 'an entry of the glossary is written by who curates the domain, in their own name'
            USING ERRCODE = 'CE007', CONSTRAINT = 'glossary_entry_written_by_the_curation', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

CREATE TRIGGER glossary_entry_change_is_bounded BEFORE UPDATE ON content.glossary_entry FOR EACH ROW EXECUTE FUNCTION public.refuse_glossary_entry_change();
CREATE TRIGGER glossary_entry_is_never_removed BEFORE DELETE ON content.glossary_entry FOR EACH ROW EXECUTE FUNCTION public.refuse_glossary_entry_change();
CREATE TRIGGER glossary_entries_are_never_emptied BEFORE TRUNCATE ON content.glossary_entry FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_glossary_entry_change();
CREATE TRIGGER glossary_entry_is_of_the_curation BEFORE INSERT ON content.glossary_entry FOR EACH ROW EXECUTE FUNCTION public.refuse_glossary_entry_of_another();
ALTER TABLE content.glossary_entry ENABLE ALWAYS TRIGGER glossary_entry_change_is_bounded;
ALTER TABLE content.glossary_entry ENABLE ALWAYS TRIGGER glossary_entry_is_never_removed;
ALTER TABLE content.glossary_entry ENABLE ALWAYS TRIGGER glossary_entries_are_never_emptied;
ALTER TABLE content.glossary_entry ENABLE ALWAYS TRIGGER glossary_entry_is_of_the_curation;

-- The moment is not the application's to write.
GRANT SELECT ON content.glossary_entry TO app;
GRANT INSERT (domain_id, term, meaning, usage_context, example, common_meaning, distinction, dek_epoch, dek_wrapped, written_by, replaces) ON content.glossary_entry TO app;
GRANT UPDATE (dek_epoch, dek_wrapped) ON content.glossary_entry TO app;

-- The chain learns the refusal of an example that occurs in the material: by the person who asked, about the domain, with no reference. The list grows from the 202612151000, and the shape of the events about a domain from the 202612140300.
ALTER TABLE public.custody_event
    DROP CONSTRAINT custody_event_step_listed,
    DROP CONSTRAINT custody_event_domain_shape,
    ADD CONSTRAINT custody_event_step_listed CHECK (step IN
        ('person_created', 'person_deactivated', 'person_function_changed', 'person_password_set', 'correction',
         'raw_text_read', 'sanitized_text_read', 'reversal_entries_read', 'verify_chain', 'item_emptied', 'item_emptying_refused', 'epoch_rotated',
         'domain_created', 'seal_recorded', 'domain_label_rotated',
         'sign_in_accepted', 'sign_in_refused', 'credential_recomputed', 'key_loss_declared', 'recovery_tested', 'verify_guarantees',
         'owner_window_opened', 'owner_window_closed', 'restored', 'restore_rehearsed', 'domain_label_revoked', 'domain_rewrapped',
         'batch_opened', 'batch_closed', 'password_changed', 'configuration_submitted', 'origin_read', 'configuration_approved', 'configuration_refused',
         'configuration_in_force', 'person_email_corrected', 'configuration_not_applied', 'occurrences_read', 'batch_sampled', 'batch_reviewed', 'batch_sanitized',
         'sanitization_rerun', 'item_resanitized', 'batch_pseudonymized',
         'reversal_requested', 'reversal_request_refused', 'reversal_request_read', 'reversal_authorized', 'reversal_authorization_refused', 'reversal_declined',
         'reversal_revealed', 'reversal_denied', 'pseudonymized_text_read', 'item_cleared', 'domain_granted', 'domain_grant_revoked', 'password_reset_issued',
         'access_refused', 'custodian_declared', 'metrics_read', 'annotation_recorded',
         'assignment_made', 'assignment_removed', 'assignment_refused', 'glossary_example_refused')),
    ADD CONSTRAINT custody_event_domain_shape CHECK (
        (step IN ('domain_created', 'domain_label_rotated', 'domain_label_revoked', 'domain_rewrapped'))
            = (item_kind = 'domain' AND step NOT IN ('reversal_request_refused', 'metrics_read', 'glossary_example_refused'))
        AND (step NOT IN ('domain_created', 'domain_label_rotated', 'domain_label_revoked', 'domain_rewrapped')
            OR (actor_system AND reason = 'administrative_act' AND corrects IS NULL))
        AND (step NOT IN ('domain_created', 'domain_rewrapped') OR reference IS NULL)
        AND (step <> 'domain_label_rotated' OR coalesce(reference ~ '^v[1-9][0-9]*$', false))
        AND (step <> 'domain_label_revoked' OR coalesce(reference ~ '^(texto-bruto|mapa-reversao|deslocamento-datas)/[1-9][0-9]*/v[1-9][0-9]*$', false))
        AND (step <> 'domain_label_revoked' OR split_part(reference, '/', 2) = item_id::text)),
    ADD CONSTRAINT custody_event_glossary_shape CHECK (
        step <> 'glossary_example_refused' OR (item_kind = 'domain' AND actor_person_id IS NOT NULL AND reason = 'administrative_act' AND corrects IS NULL));

-- The domain a transaction declared, as the 202612151400 had it, with one more work of the system: the check that looks for the example of an entry in the material.
CREATE OR REPLACE FUNCTION public.declared_domain() RETURNS integer
LANGUAGE sql STABLE PARALLEL SAFE
RETURN (
    SELECT declared.domain_id
    FROM (SELECT nullif(pg_catalog.current_setting('app.domain', true), '')::integer AS domain_id,
                 coalesce(pg_catalog.current_setting('app.actor', true), '') AS actor) declared
    WHERE declared.actor IN ('system:sanitization_rerun', 'system:rotation', 'system:rewrap', 'system:copy', 'system:recovery_rehearsal', 'system:guarantee_check',
                             'system:submission_cleanup', 'system:taxonomy', 'system:assignment', 'system:draft_discard', 'system:glossary_check')
        OR (declared.actor = 'system:event_domain' AND public.event_domain_probing())
        OR EXISTS (SELECT 1 FROM public.domain_grant g JOIN public.person p ON p.id = g.person_id AND p.active
                   WHERE g.person_id = CASE WHEN declared.actor ~ '^person:[1-9][0-9]{0,17}$' THEN substr(declared.actor, 8)::bigint END
                       AND g.domain_id = declared.domain_id AND g.revoked_at IS NULL AND g.expires_at > now()));

-- The load of a restore, as the 202612152100 had it, with the entries of the glossary among the tables it puts back.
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
                              'content.taxonomy_version', 'content.annotation', 'content.annotation_stale', 'content.annotation_support', 'content.assignment', 'content.criterion_decision',
                              'content.glossary_entry') THEN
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
