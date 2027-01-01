-- A restore confers also the changes of configuration, the batches, the reports of personal data, the shift of the dates and the emptying of the items. The steps, the rows and the conference of before
-- stay as they were; the functions keep their owner and who may run them.

CREATE OR REPLACE FUNCTION public.restore_conferred_steps() RETURNS TABLE (place integer, step text, relation text) LANGUAGE sql IMMUTABLE SET search_path = pg_catalog AS $steps$
    VALUES (1, 'reversal_requested', 'content.reversal_request'), (2, 'reversal_authorized', 'content.reversal_authorization'), (3, 'reversal_revealed', 'content.reversal_revelation'),
        (4, 'campaign_opened', 'content.campaign'), (5, 'campaign_closed', 'content.campaign'),
        (6, 'assignment_made', 'content.assignment'), (7, 'assignment_removed', 'content.assignment'),
        (8, 'annotation_recorded', 'content.annotation'), (9, 'divergence_opened', 'content.divergence'), (10, 'divergence_resolved', 'content.resolution'),
        (11, 'measurement_recorded', 'content.measurement'), (12, 'opinion_issued', 'content.readiness_opinion'), (13, 'example_withheld', 'content.example_withheld'),
        (14, 'configuration_submitted', 'public.configuration_change'),
        (15, 'batch_opened', 'content.ingestion_batch'), (16, 'batch_reviewed', 'content.ingestion_batch'), (17, 'batch_closed', 'content.ingestion_batch'),
        (18, 'report_recorded', 'content.personal_data_report'), (19, 'report_confirmed', 'content.personal_data_report'), (20, 'report_rejected', 'content.personal_data_report'),
        (21, 'date_shift_drawn', 'content.date_shift'), (22, 'item_emptied', 'content.item_text')
$steps$;

-- The event each row of the domain declared asks for. A null reference is one the row cannot tell, and is not conferred; a null person is the system.
-- An assignment has no event of its own: one event tells every assignment made, or removed, in one act for one person, and it is about the campaign, the batch, the grant or the item. The act asks for one
-- of these, and answers without a kind, which no event has, when there is none. The assignments of before the campaigns were made and ended by the migrations, with no event, and ask for none.
-- The row of a batch does not say who closed it, nor the one of an item who emptied it: each answers with the person of its event, or without a kind when there is none.
-- A change of configuration has no domain, and is told once, when none is declared.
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
$told$;

-- The last round, with no domain declared, is the one of the rows that have none, and comes also in an installation without domains. The scope of the system shows the items of every batch.
CREATE OR REPLACE FUNCTION public.restore_rows_unconferred() RETURNS text LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $confer$
DECLARE
    declared integer;
    told bigint[] := '{}';
    refused text;
    previous_actor text := pg_catalog.current_setting('app.actor', true);
    previous_domain text := pg_catalog.current_setting('app.domain', true);
    previous_scope text := pg_catalog.current_setting('app.content_scope', true);
BEGIN
    PERFORM public.restore_require_open();
    PERFORM pg_catalog.set_config('app.actor', 'system:copy', true);
    PERFORM pg_catalog.set_config('app.content_scope', 'system', true);
    FOR declared IN SELECT d.id FROM public.domain d UNION ALL SELECT NULL ORDER BY 1 LOOP
        PERFORM pg_catalog.set_config('app.domain', coalesce(declared::text, ''), true);
        SELECT (array_agg(s.relation ORDER BY s.place) FILTER (WHERE e.sequence IS NULL))[1], told || coalesce(array_agg(e.sequence) FILTER (WHERE e.sequence IS NOT NULL), '{}')
        INTO refused, told
        FROM public.restore_told_rows() k JOIN public.restore_conferred_steps() s ON s.step = k.step
            LEFT JOIN public.custody_event e ON e.item_kind = k.item_kind AND e.item_id = k.item_id AND e.step = k.step
                AND e.actor_person_id IS NOT DISTINCT FROM k.person AND (k.reference IS NULL OR e.reference = k.reference);
        EXIT WHEN refused IS NOT NULL;
    END LOOP;
    IF refused IS NULL THEN
        SELECT s.relation INTO refused FROM public.custody_event e JOIN public.restore_conferred_steps() s ON s.step = e.step
        WHERE e.sequence <> ALL (told) ORDER BY e.sequence LIMIT 1;
    END IF;
    PERFORM pg_catalog.set_config('app.actor', coalesce(previous_actor, ''), true);
    PERFORM pg_catalog.set_config('app.domain', coalesce(previous_domain, ''), true);
    PERFORM pg_catalog.set_config('app.content_scope', coalesce(previous_scope, ''), true);
    RETURN refused;
END
$confer$;
