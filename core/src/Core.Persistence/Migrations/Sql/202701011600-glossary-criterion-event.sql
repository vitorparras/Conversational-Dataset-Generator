-- An entry of the glossary, a doubt about a term and a decision of criterion are written only with an event of the person who wrote them, which names the row by its number and says nothing of its text.
-- The rows of before have no event: one event for each domain and table says how many there were and up to which number, and a restore confers from there on.

CREATE FUNCTION public.refuse_row_without_its_event() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF public.restore_window_is_open() THEN
        RETURN NULL;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM public.custody_event e
        WHERE e.item_kind = TG_TABLE_NAME AND e.item_id = NEW.id AND e.step = TG_ARGV[0] AND e.actor_person_id = (pg_catalog.to_jsonb(NEW) ->> TG_ARGV[1])::bigint
            AND e.xmin = pg_catalog.pg_current_xact_id()::pg_catalog.xid AND e.occurred_at >= pg_catalog.transaction_timestamp()) THEN
        RAISE EXCEPTION 'the row is written only with its event, by its author, in the same transaction'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NULL;
END
$refuse$;

-- Checked at the commit, since the event names the row the insert numbered. From here to the end of the step nobody else writes in the three tables, so no row escapes the counting below.
CREATE CONSTRAINT TRIGGER glossary_entry_needs_event AFTER INSERT ON content.glossary_entry DEFERRABLE INITIALLY DEFERRED
    FOR EACH ROW EXECUTE FUNCTION public.refuse_row_without_its_event('glossary_entry_written', 'written_by');
CREATE CONSTRAINT TRIGGER glossary_doubt_needs_event AFTER INSERT ON content.glossary_doubt DEFERRABLE INITIALLY DEFERRED
    FOR EACH ROW EXECUTE FUNCTION public.refuse_row_without_its_event('glossary_doubt_raised', 'raised_by');
CREATE CONSTRAINT TRIGGER criterion_decision_needs_event AFTER INSERT ON content.criterion_decision DEFERRABLE INITIALLY DEFERRED
    FOR EACH ROW EXECUTE FUNCTION public.refuse_row_without_its_event('criterion_decided', 'decided_by');
ALTER TABLE content.glossary_entry ENABLE ALWAYS TRIGGER glossary_entry_needs_event;
ALTER TABLE content.glossary_doubt ENABLE ALWAYS TRIGGER glossary_doubt_needs_event;
ALTER TABLE content.criterion_decision ENABLE ALWAYS TRIGGER criterion_decision_needs_event;

-- Who raises a doubt does not read it back, and its event names it: the number comes from the sequence.
GRANT SELECT ON SEQUENCE content.glossary_doubt_id_seq TO app;

-- The chain learns the three rows and the counting of the ones of before. The lists and the shapes only grow: the steps and the reference from the 202612291700, the kinds of item from the 202612270100
-- and the shape of the domain from the 202612282000.
ALTER TABLE public.custody_event
    DROP CONSTRAINT custody_event_item_kind_listed,
    DROP CONSTRAINT custody_event_step_listed,
    DROP CONSTRAINT custody_event_emptying_shape,
    DROP CONSTRAINT custody_event_domain_shape,
    ADD CONSTRAINT custody_event_item_kind_listed CHECK (item_kind IN
        ('person', 'item_text', 'reversal_map', 'custody_chain', 'content_epoch', 'domain', 'sign_in_attempt', 'master_key', 'ingestion_batch', 'configuration_change',
         'sanitization_rerun', 'reversal_request', 'reversal_authorization', 'reversal_revelation', 'domain_grant', 'custodian', 'annotation', 'report', 'campaign', 'divergence', 'measurement', 'readiness_opinion',
         'language_service', 'export_request', 'glossary_entry', 'glossary_doubt', 'criterion_decision')),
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
         'glossary_entry_written', 'glossary_doubt_raised', 'criterion_decided', 'glossary_entry_counted', 'glossary_doubt_counted', 'criterion_decision_counted')),
    ADD CONSTRAINT custody_event_emptying_shape CHECK (
        (step IN ('recovery_tested', 'verify_chain', 'seal_recorded')
            OR step IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read')
            OR (reference IS NOT NULL)
                = (step IN ('item_emptied', 'item_emptying_refused', 'domain_label_rotated', 'key_loss_declared', 'owner_window_opened', 'owner_window_closed', 'restored',
                            'restore_rehearsed', 'domain_label_revoked', 'password_changed', 'configuration_approved', 'configuration_refused', 'configuration_in_force',
                            'configuration_not_applied', 'batch_sanitized', 'sanitization_rerun', 'item_resanitized',
                            'reversal_requested', 'reversal_request_refused', 'reversal_authorized', 'reversal_revealed', 'domain_granted', 'password_reset_issued',
                            'access_refused', 'custodian_declared', 'metrics_read', 'assignment_made', 'assignment_removed', 'assignment_refused',
                            'report_recorded', 'report_confirmed', 'report_rejected', 'taxonomy_change_declared', 'campaign_label_read', 'measurement_recorded', 'example_withheld',
                            'taxonomy_examples_checked', 'opinion_issued', 'export_requested', 'export_approved', 'export_refused', 'export_produced', 'export_blocked', 'export_released',
                            'tampering_recorded', 'tampering_decided', 'export_delivered', 'glossary_entry_counted', 'glossary_doubt_counted', 'criterion_decision_counted')
                    OR reason = 'batch_rejected'))
        AND (step NOT IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read')
            OR reference IS NULL OR (actor_person_id IS NOT NULL AND reference ~ '^concessao/[1-9][0-9]{0,17}$'))
        AND (step <> 'verify_chain' OR reference IS NULL OR reference ~ '^requested-by/[1-9][0-9]{0,17}$'
            OR (reference ~ '^(requested-by/[1-9][0-9]{0,17}/)?seal/(count-below|digest-differs)$' AND reason = 'verification_failed' AND corrects IS NULL))
        AND (reference IS NULL OR step IN ('owner_window_opened', 'owner_window_closed', 'restored', 'taxonomy_change_declared', 'export_requested', 'export_approved', 'export_refused',
                'export_produced', 'export_blocked', 'export_released', 'export_delivered') OR reference ~ '^[A-Za-z0-9._/-]{1,64}$')
        AND (step NOT IN ('owner_window_opened', 'owner_window_closed', 'restored') OR reference ~ '^[a-z0-9=;]{1,160}$')
        AND (step <> 'restore_rehearsed' OR reference ~ '^[a-z]+(\.[a-z]+)*$')
        AND (step NOT IN ('item_emptied', 'item_emptying_refused') OR item_kind = 'item_text')
        AND (step = 'item_emptied') = (reason IN ('removal_requested_by_subject', 'contract_requirement'))
        AND (step = 'item_emptying_refused') = (reason IN ('author_without_function', 'item_already_emptied'))
        AND (step <> 'item_emptied' OR actor_person_id IS NOT NULL)),
    ADD CONSTRAINT custody_event_domain_shape CHECK (
        (step IN ('domain_created', 'domain_label_rotated', 'domain_label_revoked', 'domain_rewrapped', 'taxonomy_change_declared', 'example_withheld', 'taxonomy_examples_checked', 'date_shift_drawn',
                'glossary_entry_counted', 'glossary_doubt_counted', 'criterion_decision_counted'))
            = (item_kind = 'domain' AND step NOT IN ('reversal_request_refused', 'metrics_read', 'glossary_example_refused', 'free_text_confirmed', 'tampering_decided'))
        AND (step NOT IN ('domain_created', 'domain_label_rotated', 'domain_label_revoked', 'domain_rewrapped', 'taxonomy_change_declared', 'example_withheld', 'taxonomy_examples_checked', 'date_shift_drawn',
                'glossary_entry_counted', 'glossary_doubt_counted', 'criterion_decision_counted')
            OR (actor_system AND reason = 'administrative_act' AND corrects IS NULL))
        AND (step NOT IN ('domain_created', 'domain_rewrapped', 'date_shift_drawn') OR reference IS NULL)
        AND (step <> 'domain_label_rotated' OR coalesce(reference ~ '^v[1-9][0-9]*$', false))
        AND (step <> 'domain_label_revoked' OR coalesce(reference ~ '^(texto-bruto|mapa-reversao|deslocamento-datas)/[1-9][0-9]*/v[1-9][0-9]*$', false))
        AND (step <> 'domain_label_revoked' OR split_part(reference, '/', 2) = item_id::text)
        AND (step <> 'taxonomy_change_declared' OR coalesce(reference ~ '^(clarified|redefined|removed|split)/[a-z0-9][a-z0-9._-]{0,63}$', false))
        AND (step <> 'example_withheld' OR coalesce(reference ~ '^exemplo/[1-9][0-9]{0,17}$', false))
        AND (step <> 'taxonomy_examples_checked' OR coalesce(reference ~ '^versao/[1-9][0-9]{0,17}/item/(0|[1-9][0-9]{0,17})$', false))
        AND (step NOT IN ('glossary_entry_counted', 'glossary_doubt_counted', 'criterion_decision_counted') OR coalesce(reference ~ '^[1-9][0-9]{0,17}/[1-9][0-9]{0,17}$', false))),
    ADD CONSTRAINT custody_event_curated_row_shape CHECK (
        (step IN ('glossary_entry_written', 'glossary_doubt_raised', 'criterion_decided')) = (item_kind IN ('glossary_entry', 'glossary_doubt', 'criterion_decision'))
        AND (step NOT IN ('glossary_entry_written', 'glossary_doubt_raised', 'criterion_decided')
            OR (actor_person_id IS NOT NULL AND reason = 'administrative_act' AND corrects IS NULL
                AND item_kind = CASE step WHEN 'glossary_entry_written' THEN 'glossary_entry' WHEN 'glossary_doubt_raised' THEN 'glossary_doubt' ELSE 'criterion_decision' END)));

-- Where the item of an event lives, as the 202612270100 had it, with the three rows.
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
           ('criterion_decision', 'content.criterion_decision', 'id', 'domain_id', true)
$sources$;

-- A domain without a row of a table has no counting of it, and every row it gets later asks for its event.
DO $count$
DECLARE
    of_domain integer;
    of_before record;
BEGIN
    PERFORM pg_catalog.set_config('app.actor', 'system:copy', true);
    FOR of_domain IN SELECT d.id FROM public.domain d ORDER BY d.id LOOP
        PERFORM pg_catalog.set_config('app.domain', of_domain::text, true);
        FOR of_before IN
            SELECT 'criterion_decision_counted' AS step, count(*) || '/' || max(c.id) AS reference FROM content.criterion_decision c HAVING count(*) > 0
            UNION ALL SELECT 'glossary_entry_counted', count(*) || '/' || max(g.id) FROM content.glossary_entry g HAVING count(*) > 0
            UNION ALL SELECT 'glossary_doubt_counted', count(*) || '/' || max(q.id) FROM content.glossary_doubt q HAVING count(*) > 0
        LOOP
            INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason, reference) VALUES (true, 'domain', of_domain, of_before.step, 'administrative_act', of_before.reference);
        END LOOP;
    END LOOP;
    PERFORM pg_catalog.set_config('app.domain', '', true);
    PERFORM pg_catalog.set_config('app.actor', '', true);
END
$count$;

-- A restore confers the three tables too. The rest of the two functions is as the 202701011400 had it, and they keep their owner and who may run them.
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
        (27, 'glossary_doubt_raised', 'content.glossary_doubt'), (28, 'glossary_doubt_counted', 'content.glossary_doubt')
$steps$;

-- A row up to the number counted is told only by the counting, which asks for as many rows as there were and for the same last one; a row after it asks for its own event.
CREATE OR REPLACE FUNCTION public.restore_told_rows() RETURNS TABLE (item_kind text, item_id bigint, step text, person bigint, reference text) LANGUAGE sql STABLE SET search_path = pg_catalog AS $told$
    SELECT 'reversal_request', r.id, 'reversal_requested', r.requested_by, r.marker FROM content.reversal_request r
    UNION ALL SELECT 'reversal_authorization', a.id, 'reversal_authorized', a.authorized_by, a.request_id::text FROM content.reversal_authorization a
    UNION ALL SELECT 'reversal_revelation', v.id, 'reversal_revealed', r.requested_by, v.authorization_id::text
        FROM content.reversal_revelation v JOIN content.reversal_authorization a ON a.id = v.authorization_id JOIN content.reversal_request r ON r.id = a.request_id
    UNION ALL SELECT 'campaign', c.id, 'campaign_opened', c.opened_by, NULL FROM content.campaign c
    UNION ALL SELECT 'campaign', c.id, 'campaign_closed', c.closed_by, NULL FROM content.campaign c WHERE c.closed_by IS NOT NULL
    UNION ALL SELECT 'annotation', n.id, 'annotation_recorded', n.author_id, NULL FROM content.annotation n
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
