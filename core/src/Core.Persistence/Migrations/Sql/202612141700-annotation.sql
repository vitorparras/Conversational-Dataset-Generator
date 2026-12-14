-- The annotation (issue 122): who annotated, under which version of the taxonomy of the domain, on which target, and what was decided, written once with its event in the same
-- transaction. Every column the annotations of the phase need is born here, since a column missing once there are annotations is information no one can give back: the target is the
-- item, the conversation (the batch) or a span of an item in code points; the provenance of the label and the version of the mechanism that suggested; the annotation it corrects,
-- which is then never independent; and the principal with whether a tie derived it. Only identifiers of a closed form, never free text: the table holds no word of the material.
SELECT public.create_content_table('annotation',
    $columns$author_id bigint NOT NULL REFERENCES public.person (id),
     taxonomy_version text NOT NULL,
     target_kind text NOT NULL,
     item_id bigint,
     batch_id bigint,
     span_start integer,
     span_end integer,
     span_unit text,
     outcome text NOT NULL,
     undecided_reason text,
     categories text,
     principal text,
     principal_derived boolean,
     axis_values text,
     provenance text NOT NULL,
     suggestion_version text,
     corrects bigint,
     not_independent boolean NOT NULL DEFAULT false,
     recorded_at timestamp with time zone NOT NULL DEFAULT pg_catalog.now(),
     CONSTRAINT annotation_id_domain UNIQUE (id, domain_id),
     CONSTRAINT annotation_corrected_once UNIQUE (corrects),
     CONSTRAINT annotation_of_version FOREIGN KEY (domain_id, taxonomy_version) REFERENCES content.taxonomy_version (domain_id, version),
     CONSTRAINT annotation_of_item FOREIGN KEY (item_id, domain_id) REFERENCES content.item_text (id, domain_id),
     CONSTRAINT annotation_of_batch FOREIGN KEY (batch_id, domain_id) REFERENCES content.ingestion_batch (id, domain_id),
     CONSTRAINT annotation_corrects FOREIGN KEY (corrects, domain_id) REFERENCES content.annotation (id, domain_id),
     CONSTRAINT annotation_target CHECK (
        (target_kind = 'item' AND item_id IS NOT NULL AND batch_id IS NULL AND num_nonnulls(span_start, span_end, span_unit) = 0)
        OR (target_kind = 'batch' AND batch_id IS NOT NULL AND item_id IS NULL AND num_nonnulls(span_start, span_end, span_unit) = 0)
        OR (target_kind = 'span' AND item_id IS NOT NULL AND batch_id IS NULL AND span_unit = 'code_point' AND span_start >= 0 AND span_start < span_end)),
     CONSTRAINT annotation_outcome CHECK (
        (outcome = 'decided' AND undecided_reason IS NULL AND num_nonnulls(categories, principal, principal_derived) = 3)
        OR (outcome = 'undecided' AND undecided_reason IS NOT NULL AND num_nonnulls(categories, principal, principal_derived, axis_values) = 0)),
     CONSTRAINT annotation_categories_form CHECK (categories ~ '^[a-z0-9][a-z0-9._-]{0,63}(\n[a-z0-9][a-z0-9._-]{0,63})*$'),
     CONSTRAINT annotation_principal_in_the_set CHECK (principal = ANY (pg_catalog.string_to_array(categories, E'\n'))),
     CONSTRAINT annotation_derived_principal CHECK (NOT principal_derived OR (principal = pg_catalog.split_part(categories, E'\n', 1) AND pg_catalog.strpos(categories, E'\n') > 0)),
     CONSTRAINT annotation_axis_values_form CHECK (axis_values ~ '^[a-z0-9][a-z0-9._-]{0,63}/[a-z0-9][a-z0-9._-]{0,63}(\n[a-z0-9][a-z0-9._-]{0,63}/[a-z0-9][a-z0-9._-]{0,63})*$'),
     CONSTRAINT annotation_reason_form CHECK (undecided_reason ~ '^[a-z0-9][a-z0-9._-]{0,63}$'),
     CONSTRAINT annotation_provenance CHECK (provenance IN ('created', 'accepted', 'corrected') AND (provenance = 'created' OR suggestion_version IS NOT NULL)),
     CONSTRAINT annotation_suggestion_version_form CHECK (suggestion_version ~ '^[a-z0-9][a-z0-9._+-]{0,63}$'),
     CONSTRAINT annotation_correction_not_independent CHECK (corrects IS NULL OR not_independent)$columns$);

CREATE INDEX annotation_of_item_target ON content.annotation (item_id);

GRANT SELECT ON content.annotation TO app;
GRANT INSERT (domain_id, author_id, taxonomy_version, target_kind, item_id, batch_id, span_start, span_end, span_unit, outcome, undecided_reason, categories, principal,
              principal_derived, axis_values, provenance, suggestion_version, corrects, not_independent) ON content.annotation TO app;

-- Written once: no UPDATE, no DELETE, by any session, and no TRUNCATE.
CREATE FUNCTION public.refuse_annotation_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    RAISE EXCEPTION 'an annotation is written once and never changes'
        USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
END
$refuse$;

-- What the version of the taxonomy the annotation names declares: each category one of the version, once and in the order of the version, so that no order among them is the
-- person's; one value of each axis of the version and no other; the reason for not deciding one of the version. A correction points to an annotation of the same person on the
-- same target. The application judges the same before it writes; this holds for a label that comes by any other way.
CREATE FUNCTION public.refuse_annotation_outside_its_version() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
DECLARE
    declared record;
    places integer[];
    given_axes text[] := coalesce(pg_catalog.string_to_array(NEW.axis_values, E'\n'), '{}');
    known_axes text[];
BEGIN
    IF NEW.corrects IS NOT NULL AND NOT EXISTS (
        SELECT 1 FROM content.annotation a
        WHERE a.id = NEW.corrects AND a.domain_id = NEW.domain_id AND a.author_id = NEW.author_id
            AND (a.target_kind, a.item_id, a.batch_id, a.span_start, a.span_end) IS NOT DISTINCT FROM (NEW.target_kind, NEW.item_id, NEW.batch_id, NEW.span_start, NEW.span_end)) THEN
        RAISE EXCEPTION 'a correction points to an annotation of the same person on the same target'
            USING ERRCODE = 'CE007', CONSTRAINT = 'annotation_correction_of_the_same', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    SELECT v.categories, v.axis_values, v.undecided_reasons INTO declared FROM content.taxonomy_version v WHERE v.domain_id = NEW.domain_id AND v.version = NEW.taxonomy_version;
    IF NOT FOUND THEN
        -- The key to the version refuses it, with its own refusal.
        RETURN NEW;
    END IF;

    IF NEW.outcome = 'undecided' THEN
        IF NOT NEW.undecided_reason = ANY (pg_catalog.string_to_array(declared.undecided_reasons, E'\n')) THEN
            RAISE EXCEPTION 'the reason for not deciding is not one of the version of the taxonomy'
                USING ERRCODE = 'CE007', CONSTRAINT = 'annotation_reason_of_the_version', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
        END IF;

        RETURN NEW;
    END IF;

    places := ARRAY(
        SELECT pg_catalog.array_position(
                   ARRAY(SELECT pg_catalog.regexp_replace(k.category, '^.*/', '') FROM pg_catalog.unnest(pg_catalog.string_to_array(declared.categories, E'\n')) WITH ORDINALITY AS k (category, place) ORDER BY k.place),
                   g.category)
        FROM pg_catalog.unnest(pg_catalog.string_to_array(NEW.categories, E'\n')) WITH ORDINALITY AS g (category, place)
        ORDER BY g.place);
    IF pg_catalog.array_position(places, NULL) IS NOT NULL THEN
        RAISE EXCEPTION 'a category is not one of the version of the taxonomy'
            USING ERRCODE = 'CE007', CONSTRAINT = 'annotation_category_of_the_version', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF places <> ARRAY(SELECT DISTINCT p FROM pg_catalog.unnest(places) AS p ORDER BY p) THEN
        RAISE EXCEPTION 'each category goes once, in the order of the version of the taxonomy'
            USING ERRCODE = 'CE007', CONSTRAINT = 'annotation_categories_in_order', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    known_axes := coalesce(pg_catalog.string_to_array(declared.axis_values, E'\n'), '{}');
    IF NOT given_axes <@ known_axes
        OR ARRAY(SELECT DISTINCT pg_catalog.split_part(a, '/', 1) FROM pg_catalog.unnest(known_axes) AS a ORDER BY 1)
            <> ARRAY(SELECT pg_catalog.split_part(a, '/', 1) FROM pg_catalog.unnest(given_axes) AS a ORDER BY 1) THEN
        RAISE EXCEPTION 'each axis of the version of the taxonomy has one of its values, and no other axis is named'
            USING ERRCODE = 'CE007', CONSTRAINT = 'annotation_one_value_per_axis', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

-- An annotation is written only with its event in the same transaction, by the person who wrote it, checked at the commit, since the event names the row the insert numbered. The
-- load of a restore puts back rows whose events are already in the chain.
CREATE FUNCTION public.refuse_annotation_without_event() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF public.restore_window_is_open() THEN
        RETURN NULL;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM public.custody_event e
        WHERE e.item_kind = 'annotation' AND e.item_id = NEW.id AND e.step = 'annotation_recorded' AND e.actor_person_id = NEW.author_id
            AND e.xmin = pg_catalog.pg_current_xact_id()::pg_catalog.xid AND e.occurred_at >= pg_catalog.transaction_timestamp()) THEN
        RAISE EXCEPTION 'an annotation is written only with its event, by its author, in the same transaction'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NULL;
END
$refuse$;

CREATE TRIGGER annotation_is_written_once BEFORE UPDATE OR DELETE ON content.annotation FOR EACH ROW EXECUTE FUNCTION public.refuse_annotation_change();
CREATE TRIGGER annotation_is_never_truncated BEFORE TRUNCATE ON content.annotation FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_annotation_change();
CREATE TRIGGER annotation_is_within_its_version BEFORE INSERT ON content.annotation FOR EACH ROW EXECUTE FUNCTION public.refuse_annotation_outside_its_version();
CREATE CONSTRAINT TRIGGER annotation_needs_event AFTER INSERT ON content.annotation DEFERRABLE INITIALLY DEFERRED
    FOR EACH ROW EXECUTE FUNCTION public.refuse_annotation_without_event();
ALTER TABLE content.annotation ENABLE ALWAYS TRIGGER annotation_is_written_once;
ALTER TABLE content.annotation ENABLE ALWAYS TRIGGER annotation_is_never_truncated;
ALTER TABLE content.annotation ENABLE ALWAYS TRIGGER annotation_is_within_its_version;
ALTER TABLE content.annotation ENABLE ALWAYS TRIGGER annotation_needs_event;

-- The chain learns the annotation: the recording, by the person who annotated, about the annotation, with the reason of an act and no reference. Only the lists grow, from the
-- 202612132200 (kinds) and the 202612140300 (steps); every kind, step and clause they fix stays.
ALTER TABLE public.custody_event
    DROP CONSTRAINT custody_event_item_kind_listed,
    DROP CONSTRAINT custody_event_step_listed,
    ADD CONSTRAINT custody_event_item_kind_listed CHECK (item_kind IN
        ('person', 'item_text', 'reversal_map', 'custody_chain', 'content_epoch', 'domain', 'sign_in_attempt', 'master_key', 'ingestion_batch', 'configuration_change',
         'sanitization_rerun', 'reversal_request', 'reversal_authorization', 'reversal_revelation', 'domain_grant', 'custodian', 'annotation')),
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
         'access_refused', 'custodian_declared', 'metrics_read', 'annotation_recorded')),
    ADD CONSTRAINT custody_event_annotation_shape CHECK (
        (item_kind <> 'annotation' OR step IN ('annotation_recorded', 'correction'))
        AND (step <> 'annotation_recorded'
            OR (item_kind = 'annotation' AND actor_person_id IS NOT NULL AND reason = 'administrative_act' AND reference IS NULL AND corrects IS NULL)));

-- The kinds of item an event names that belong to a domain, as the 202612141000 had them, with the annotation, seen only under its declared domain.
CREATE OR REPLACE FUNCTION public.event_item_sources() RETURNS TABLE (kind text, relation text, key_column text, domain_column text, probed boolean)
LANGUAGE sql
IMMUTABLE
PARALLEL SAFE
AS $sources$
    VALUES ('domain', 'public.domain', 'id', 'id', false),
           ('domain_grant', 'public.domain_grant', 'id', 'domain_id', false),
           ('item_text', 'content.item_listing', 'item_id', 'domain_id', true),
           ('ingestion_batch', 'content.ingestion_batch', 'id', 'domain_id', true),
           ('sanitization_rerun', 'content.sanitization_rerun', 'id', 'domain_id', true),
           ('reversal_request', 'content.reversal_request', 'id', 'domain_id', true),
           ('reversal_authorization', 'content.reversal_authorization', 'id', 'domain_id', true),
           ('reversal_revelation', 'content.reversal_revelation', 'id', 'domain_id', true),
           ('annotation', 'content.annotation', 'id', 'domain_id', true)
$sources$;

-- The load of a restore, as the 202612141500 had it, with the annotations among the tables it puts back.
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
                              'content.taxonomy_version', 'content.annotation') THEN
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
