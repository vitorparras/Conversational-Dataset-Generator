-- A person reads an item by its spans and records the whole reading at once: one row says who read which item, in which campaign and under which version of the taxonomy, and each span is an annotation
-- that names it. A reading without a span is an answer, "I read it and there is nothing to mark", and one that could not decide says the reason here and has no span. No word of the material is kept.
-- Nothing here stops a second reading of the same item by the same person: whether one is taken is the queue's to say.
SELECT public.create_content_table('span_reading',
    $columns$author_id bigint NOT NULL REFERENCES public.person (id),
     item_id bigint NOT NULL,
     campaign_id bigint NOT NULL,
     taxonomy_version text NOT NULL,
     undecided_reason text,
     recorded_at timestamp with time zone NOT NULL DEFAULT pg_catalog.now(),
     stale_at timestamp with time zone,
     CONSTRAINT span_reading_as_its_spans_name_it UNIQUE (id, domain_id, author_id, item_id, campaign_id, taxonomy_version),
     CONSTRAINT span_reading_of_item FOREIGN KEY (item_id, domain_id) REFERENCES content.item_text (id, domain_id),
     CONSTRAINT span_reading_of_campaign FOREIGN KEY (campaign_id, domain_id, taxonomy_version) REFERENCES content.campaign (id, domain_id, taxonomy_version),
     CONSTRAINT span_reading_reason_form CHECK (undecided_reason ~ '^[a-z0-9][a-z0-9._-]{0,63}$')$columns$);

CREATE INDEX span_reading_by_item ON content.span_reading (item_id);

GRANT SELECT ON content.span_reading TO app;
GRANT INSERT (domain_id, author_id, item_id, campaign_id, taxonomy_version, undecided_reason) ON content.span_reading TO app;

-- Who read what is reached as the annotations are: a person reaches only what they wrote.
CREATE POLICY span_reading_of_the_author ON content.span_reading AS RESTRICTIVE FOR SELECT
    USING (public.annotation_reachable(author_id, item_id, NULL, domain_id));

-- Written once with its event: the one change is the mark of the text that changed, put once.
CREATE TRIGGER span_reading_is_written_once BEFORE DELETE ON content.span_reading FOR EACH ROW EXECUTE FUNCTION public.refuse_annotation_change();
CREATE TRIGGER span_reading_is_only_marked_stale BEFORE UPDATE ON content.span_reading
    FOR EACH ROW WHEN (OLD.stale_at IS NOT NULL OR NEW.stale_at IS NULL
        OR (OLD.id, OLD.domain_id, OLD.author_id, OLD.item_id, OLD.campaign_id, OLD.taxonomy_version, OLD.undecided_reason, OLD.recorded_at)
            IS DISTINCT FROM (NEW.id, NEW.domain_id, NEW.author_id, NEW.item_id, NEW.campaign_id, NEW.taxonomy_version, NEW.undecided_reason, NEW.recorded_at))
    EXECUTE FUNCTION public.refuse_annotation_change();
CREATE TRIGGER span_reading_is_never_truncated BEFORE TRUNCATE ON content.span_reading FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_annotation_change();
CREATE CONSTRAINT TRIGGER span_reading_needs_event AFTER INSERT ON content.span_reading DEFERRABLE INITIALLY DEFERRED
    FOR EACH ROW EXECUTE FUNCTION public.refuse_row_without_its_event('reading_recorded', 'author_id');
ALTER TABLE content.span_reading ENABLE ALWAYS TRIGGER span_reading_is_written_once;
ALTER TABLE content.span_reading ENABLE ALWAYS TRIGGER span_reading_is_only_marked_stale;
ALTER TABLE content.span_reading ENABLE ALWAYS TRIGGER span_reading_is_never_truncated;
ALTER TABLE content.span_reading ENABLE ALWAYS TRIGGER span_reading_needs_event;

-- A reading without a span has no annotation to be judged, so the reading answers for itself to what an annotation answers to: the campaign open, its people and items, and the reasons of the version.
-- The refusals have the names of the ones of the annotation, since they say the same.
CREATE FUNCTION public.refuse_reading_outside_its_campaign() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF public.restore_window_is_open() THEN
        RETURN NEW;
    END IF;

    -- A reading without a campaign is the column's to refuse.
    IF NEW.campaign_id IS NULL THEN
        RETURN NEW;
    END IF;

    PERFORM 1 FROM content.campaign c WHERE c.id = NEW.campaign_id AND c.closed_at IS NULL FOR SHARE;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'a reading is recorded while its campaign is open'
            USING ERRCODE = 'CE007', CONSTRAINT = 'annotation_of_open_campaign', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF NOT EXISTS (SELECT 1 FROM content.campaign_person p WHERE p.campaign_id = NEW.campaign_id AND p.person_id = NEW.author_id)
        OR NOT EXISTS (SELECT 1 FROM content.campaign_item i WHERE i.campaign_id = NEW.campaign_id AND i.item_id = NEW.item_id) THEN
        RAISE EXCEPTION 'a reading is by a person of its campaign, of an item of it'
            USING ERRCODE = 'CE007', CONSTRAINT = 'annotation_within_its_campaign', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF NEW.undecided_reason IS NOT NULL AND NOT EXISTS (
        SELECT 1 FROM content.taxonomy_version v
        WHERE v.domain_id = NEW.domain_id AND v.version = NEW.taxonomy_version AND NEW.undecided_reason = ANY (pg_catalog.string_to_array(v.undecided_reasons, E'\n'))) THEN
        RAISE EXCEPTION 'the reason for not deciding is not one of the version of the taxonomy'
            USING ERRCODE = 'CE007', CONSTRAINT = 'annotation_reason_of_the_version', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

CREATE TRIGGER span_reading_is_of_its_campaign BEFORE INSERT ON content.span_reading FOR EACH ROW EXECUTE FUNCTION public.refuse_reading_outside_its_campaign();
ALTER TABLE content.span_reading ENABLE ALWAYS TRIGGER span_reading_is_of_its_campaign;

-- The span names the reading it was marked in, of the same person, item, campaign and version, and no two spans of a reading have the same limits; overlapping ones are taken.
ALTER TABLE content.annotation
    ADD COLUMN reading_id bigint,
    ADD CONSTRAINT annotation_of_reading FOREIGN KEY (reading_id, domain_id, author_id, item_id, campaign_id, taxonomy_version)
        REFERENCES content.span_reading (id, domain_id, author_id, item_id, campaign_id, taxonomy_version),
    ADD CONSTRAINT annotation_span_once_in_its_reading UNIQUE (reading_id, span_start, span_end);

GRANT INSERT (reading_id) ON content.annotation TO app;

-- A span recorded before this migration has no reading, and a correction of a span stands alone. The moment is fixed in the check, so that a copy taken before it is still put back by a restore.
DO $required$
BEGIN
    EXECUTE pg_catalog.format(
        'ALTER TABLE content.annotation ADD CONSTRAINT annotation_within_a_reading CHECK (CASE WHEN reading_id IS NOT NULL THEN target_kind = ''span'' AND outcome = ''decided'' AND corrects IS NULL '
        'ELSE target_kind <> ''span'' OR corrects IS NOT NULL OR recorded_at < %L::timestamptz END)', pg_catalog.now());
END
$required$;

-- The spans come in the transaction of their reading, so a reading recorded never grows, and one that did not decide has none. It is judged after the keys, which refuse first what they refuse.
CREATE FUNCTION public.refuse_span_outside_its_reading() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF NOT public.restore_window_is_open() AND NOT EXISTS (
        SELECT 1 FROM content.span_reading r
        WHERE r.id = NEW.reading_id AND r.undecided_reason IS NULL AND r.xmin = pg_catalog.pg_current_xact_id()::pg_catalog.xid) THEN
        RAISE EXCEPTION 'a span is written with its reading, and with none that did not decide'
            USING ERRCODE = 'CE007', CONSTRAINT = 'annotation_with_its_reading', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NULL;
END
$refuse$;

CREATE TRIGGER annotation_is_of_its_reading AFTER INSERT ON content.annotation
    FOR EACH ROW WHEN (NEW.reading_id IS NOT NULL) EXECUTE FUNCTION public.refuse_span_outside_its_reading();
ALTER TABLE content.annotation ENABLE ALWAYS TRIGGER annotation_is_of_its_reading;

-- As the 202612152100 had it, and the readings of the item are marked with the spans, so that the item comes back to who read it.
CREATE OR REPLACE FUNCTION public.mark_annotation_stale() RETURNS trigger
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog
AS $mark$
DECLARE
    declared text := coalesce(pg_catalog.current_setting('app.actor', true), '');
BEGIN
    PERFORM pg_catalog.set_config('app.event_domain_probe', t.token::text, true) FROM public.event_domain_probe t;
    PERFORM pg_catalog.set_config('app.actor', 'system:event_domain', true);
    INSERT INTO content.annotation_stale (domain_id, annotation_id)
    SELECT a.domain_id, a.id FROM content.annotation a
    WHERE a.item_id = NEW.id AND a.domain_id = NEW.domain_id AND a.target_kind = 'span'
        AND NOT EXISTS (SELECT 1 FROM content.annotation_stale s WHERE s.annotation_id = a.id);
    UPDATE content.annotation_support s SET stale_at = pg_catalog.now() WHERE s.item_id = NEW.id AND s.domain_id = NEW.domain_id AND s.stale_at IS NULL;
    UPDATE content.span_reading r SET stale_at = pg_catalog.now() WHERE r.item_id = NEW.id AND r.domain_id = NEW.domain_id AND r.stale_at IS NULL;
    PERFORM pg_catalog.set_config('app.event_domain_probe', '', true);
    PERFORM pg_catalog.set_config('app.actor', declared, true);
    RETURN NULL;
END
$mark$;

-- The chain learns the reading: by the person who read, about the reading, with the reason of an act and no reference. Only the lists grow, from the 202701011600; every kind and step they fix stays.
ALTER TABLE public.custody_event
    DROP CONSTRAINT custody_event_item_kind_listed,
    DROP CONSTRAINT custody_event_step_listed,
    ADD CONSTRAINT custody_event_item_kind_listed CHECK (item_kind IN
        ('person', 'item_text', 'reversal_map', 'custody_chain', 'content_epoch', 'domain', 'sign_in_attempt', 'master_key', 'ingestion_batch', 'configuration_change',
         'sanitization_rerun', 'reversal_request', 'reversal_authorization', 'reversal_revelation', 'domain_grant', 'custodian', 'annotation', 'report', 'campaign', 'divergence', 'measurement', 'readiness_opinion',
         'language_service', 'export_request', 'glossary_entry', 'glossary_doubt', 'criterion_decision', 'span_reading')),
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
         'assignment_made', 'assignment_removed', 'assignment_refused', 'glossary_example_refused',
         'report_recorded', 'report_confirmed', 'report_rejected', 'taxonomy_change_declared',
         'campaign_opened', 'campaign_closed', 'free_text_confirmed', 'divergence_opened', 'divergence_resolved',
         'campaign_redistributed', 'campaign_label_read', 'measurement_recorded', 'example_withheld', 'taxonomy_examples_checked', 'opinion_issued',
         'language_service_restarted', 'language_service_not_restarted', 'date_shift_drawn', 'export_requested', 'export_approved', 'export_refused', 'export_request_read',
         'export_produced', 'export_blocked', 'export_released', 'tampering_recorded', 'tampering_decided', 'export_delivered',
         'glossary_entry_written', 'glossary_doubt_raised', 'criterion_decided', 'glossary_entry_counted', 'glossary_doubt_counted', 'criterion_decision_counted',
         'reading_recorded')),
    ADD CONSTRAINT custody_event_span_reading_shape CHECK (
        (step = 'reading_recorded') = (item_kind = 'span_reading')
        AND (step <> 'reading_recorded' OR (actor_person_id IS NOT NULL AND reason = 'administrative_act' AND reference IS NULL AND corrects IS NULL)));

-- Where the item of an event lives, as the 202701011600 had it, with the reading.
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
           ('annotation', 'content.annotation', 'id', 'domain_id', true),
           ('report', 'content.personal_data_report', 'id', 'domain_id', true),
           ('campaign', 'content.campaign', 'id', 'domain_id', true),
           ('divergence', 'content.divergence', 'id', 'domain_id', true),
           ('measurement', 'content.measurement', 'id', 'domain_id', true),
           ('readiness_opinion', 'content.readiness_opinion', 'id', 'domain_id', true),
           ('export_request', 'content.export_request', 'id', 'domain_id', true),
           ('glossary_entry', 'content.glossary_entry', 'id', 'domain_id', true),
           ('glossary_doubt', 'content.glossary_doubt', 'id', 'domain_id', true),
           ('criterion_decision', 'content.criterion_decision', 'id', 'domain_id', true),
           ('span_reading', 'content.span_reading', 'id', 'domain_id', true)
$sources$;

-- A restore confers the readings too. The rest of the two functions is as the 202701011600 had it, and they keep their owner and who may run them.
CREATE OR REPLACE FUNCTION public.restore_conferred_steps() RETURNS TABLE (place integer, step text, relation text) LANGUAGE sql IMMUTABLE SET search_path = pg_catalog AS $steps$
    VALUES (1, 'reversal_requested', 'content.reversal_request'), (2, 'reversal_authorized', 'content.reversal_authorization'), (3, 'reversal_revealed', 'content.reversal_revelation'),
        (4, 'campaign_opened', 'content.campaign'), (5, 'campaign_closed', 'content.campaign'),
        (6, 'assignment_made', 'content.assignment'), (7, 'assignment_removed', 'content.assignment'),
        (8, 'annotation_recorded', 'content.annotation'), (9, 'divergence_opened', 'content.divergence'), (10, 'divergence_resolved', 'content.resolution'),
        (11, 'measurement_recorded', 'content.measurement'), (12, 'opinion_issued', 'content.readiness_opinion'), (13, 'example_withheld', 'content.example_withheld'),
        (14, 'configuration_submitted', 'public.configuration_change'),
        (15, 'batch_opened', 'content.ingestion_batch'), (16, 'batch_reviewed', 'content.ingestion_batch'), (17, 'batch_closed', 'content.ingestion_batch'),
        (18, 'report_recorded', 'content.personal_data_report'), (19, 'report_confirmed', 'content.personal_data_report'), (20, 'report_rejected', 'content.personal_data_report'),
        (21, 'date_shift_drawn', 'content.date_shift'), (22, 'item_emptied', 'content.item_text'),
        (23, 'criterion_decided', 'content.criterion_decision'), (24, 'criterion_decision_counted', 'content.criterion_decision'),
        (25, 'glossary_entry_written', 'content.glossary_entry'), (26, 'glossary_entry_counted', 'content.glossary_entry'),
        (27, 'glossary_doubt_raised', 'content.glossary_doubt'), (28, 'glossary_doubt_counted', 'content.glossary_doubt'),
        (29, 'reading_recorded', 'content.span_reading')
$steps$;

CREATE OR REPLACE FUNCTION public.restore_told_rows() RETURNS TABLE (item_kind text, item_id bigint, step text, person bigint, reference text) LANGUAGE sql STABLE SET search_path = pg_catalog AS $told$
    SELECT 'reversal_request', r.id, 'reversal_requested', r.requested_by, r.marker FROM content.reversal_request r
    UNION ALL SELECT 'reversal_authorization', a.id, 'reversal_authorized', a.authorized_by, a.request_id::text FROM content.reversal_authorization a
    UNION ALL SELECT 'reversal_revelation', v.id, 'reversal_revealed', r.requested_by, v.authorization_id::text
        FROM content.reversal_revelation v JOIN content.reversal_authorization a ON a.id = v.authorization_id JOIN content.reversal_request r ON r.id = a.request_id
    UNION ALL SELECT 'campaign', c.id, 'campaign_opened', c.opened_by, NULL FROM content.campaign c
    UNION ALL SELECT 'campaign', c.id, 'campaign_closed', c.closed_by, NULL FROM content.campaign c WHERE c.closed_by IS NOT NULL
    UNION ALL SELECT 'annotation', n.id, 'annotation_recorded', n.author_id, NULL FROM content.annotation n
    UNION ALL SELECT 'span_reading', r.id, 'reading_recorded', r.author_id, NULL FROM content.span_reading r
    UNION ALL SELECT 'divergence', d.id, 'divergence_opened', NULL, NULL FROM content.divergence d
    UNION ALL SELECT 'divergence', s.divergence_id, 'divergence_resolved', s.arbitrated_by, NULL FROM content.resolution s
    UNION ALL SELECT 'measurement', m.id, 'measurement_recorded', m.measured_by, NULL FROM content.measurement m
    UNION ALL SELECT 'readiness_opinion', o.id, 'opinion_issued', o.issued_by, NULL FROM content.readiness_opinion o
    UNION ALL SELECT 'domain', w.domain_id, 'example_withheld', NULL, 'exemplo/' || w.id FROM content.example_withheld w
    UNION ALL SELECT 'configuration_change', c.id, 'configuration_submitted', c.submitted_by, NULL FROM public.configuration_change c WHERE public.declared_domain() IS NULL
    UNION ALL SELECT 'ingestion_batch', b.id, 'batch_opened', b.opened_by, NULL FROM content.ingestion_batch b
    UNION ALL SELECT 'ingestion_batch', b.id, 'batch_reviewed', b.reviewed_by, NULL FROM content.ingestion_batch b WHERE b.reviewed_by IS NOT NULL
    UNION ALL SELECT e.item_kind, b.id, 'batch_closed', e.actor_person_id, b.motive
        FROM content.ingestion_batch b LEFT JOIN public.custody_event e ON e.item_kind = 'ingestion_batch' AND e.item_id = b.id AND e.step = 'batch_closed' AND e.reason = 'batch_' || b.state
            AND e.reference IS NOT DISTINCT FROM b.motive
        WHERE b.state <> 'open'
    UNION ALL SELECT 'report', p.id, 'report_recorded', p.reported_by, 'item/' || p.item_id FROM content.personal_data_report p
    UNION ALL SELECT 'report', p.id, 'report_' || p.state, p.decided_by, 'item/' || p.item_id FROM content.personal_data_report p WHERE p.state <> 'open'
    UNION ALL SELECT 'domain', s.domain_id, 'date_shift_drawn', NULL, NULL FROM content.date_shift s
    UNION ALL SELECT e.item_kind, i.id, 'item_emptied', e.actor_person_id, NULL
        FROM content.item_text i LEFT JOIN public.custody_event e ON e.item_kind = 'item_text' AND e.item_id = i.id AND e.step = 'item_emptied'
        WHERE i.emptied_at IS NOT NULL
    UNION ALL (
        WITH act AS (
            SELECT a.domain_id, a.campaign_id, a.item_id, a.person_id, 'assignment_made' AS step, a.made_by AS person FROM content.assignment a
            UNION SELECT a.domain_id, a.campaign_id, a.item_id, a.person_id, 'assignment_removed', a.removed_by FROM content.assignment a WHERE a.removed_at IS NOT NULL
        )
        SELECT DISTINCT e.item_kind, e.item_id, act.step, act.person, 'pessoa/' || act.person_id
        FROM act LEFT JOIN public.custody_event e ON e.step = act.step AND e.reference = 'pessoa/' || act.person_id AND e.actor_person_id IS NOT DISTINCT FROM act.person AND CASE e.item_kind
            WHEN 'campaign' THEN e.item_id = act.campaign_id
            WHEN 'item_text' THEN e.item_id = act.item_id
            WHEN 'ingestion_batch' THEN EXISTS (SELECT 1 FROM content.item_listing l WHERE l.item_id = act.item_id AND l.batch_id = e.item_id)
            WHEN 'domain_grant' THEN EXISTS (SELECT 1 FROM public.domain_grant g WHERE g.id = e.item_id AND g.person_id = act.person_id AND g.domain_id = act.domain_id)
        END
        WHERE e.sequence IS NOT NULL OR act.campaign_id IS NOT NULL OR act.person IS NOT NULL
    )
    UNION ALL (
        WITH kept AS (
            SELECT 'criterion_decision' AS kind, c.id, 'criterion_decided' AS step, c.decided_by AS person FROM content.criterion_decision c
            UNION ALL SELECT 'glossary_entry', g.id, 'glossary_entry_written', g.written_by FROM content.glossary_entry g
            UNION ALL SELECT 'glossary_doubt', q.id, 'glossary_doubt_raised', q.raised_by FROM content.glossary_doubt q
        ), counted AS (
            SELECT replace(e.step, '_counted', '') AS kind, e.item_id, e.step, split_part(e.reference, '/', 2)::bigint AS highest FROM public.custody_event e
            WHERE e.item_kind = 'domain' AND e.item_id = public.declared_domain() AND e.step IN ('criterion_decision_counted', 'glossary_entry_counted', 'glossary_doubt_counted')
        )
        SELECT k.kind, k.id, k.step, k.person, NULL::text FROM kept k LEFT JOIN counted c ON c.kind = k.kind WHERE k.id > coalesce(c.highest, 0)
        UNION ALL SELECT 'domain', c.item_id, c.step, NULL::bigint, count(k.id) || '/' || coalesce(max(k.id), 0)
            FROM counted c LEFT JOIN kept k ON k.kind = c.kind AND k.id <= c.highest GROUP BY c.item_id, c.step
    )
$told$;

-- The load of a restore, as the 202612291700 had it, with the readings among the tables it puts back.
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
                              'content.glossary_entry', 'content.personal_data_report', 'content.glossary_doubt',
                              'content.campaign', 'content.campaign_person', 'content.campaign_item', 'content.divergence', 'content.resolution', 'content.measurement', 'content.published_count', 'content.example_withheld', 'content.readiness_opinion', 'content.export_request', 'content.export_decision', 'content.export_run', 'content.export_finding', 'content.export_delivery', 'content.span_reading') THEN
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
