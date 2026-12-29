-- A break of the chain is recorded as tampering by the technical administration, for the whole installation, with the document that concluded it, and each domain goes back to exporting when who
-- curates it records the decision, with its own document. Nobody recorded, nothing waits. The lists are the ones of the 202612281500, and the shapes the ones of the 0029 and of the 202612262300.
ALTER TABLE public.custody_event
    DROP CONSTRAINT custody_event_step_listed,
    DROP CONSTRAINT custody_event_emptying_shape,
    DROP CONSTRAINT custody_event_verification_shape,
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
         'assignment_made', 'assignment_removed', 'assignment_refused', 'glossary_example_refused',
         'report_recorded', 'report_confirmed', 'report_rejected', 'taxonomy_change_declared',
         'campaign_opened', 'campaign_closed', 'free_text_confirmed', 'divergence_opened', 'divergence_resolved',
         'campaign_redistributed', 'campaign_label_read', 'measurement_recorded', 'example_withheld', 'taxonomy_examples_checked', 'opinion_issued',
         'language_service_restarted', 'language_service_not_restarted', 'date_shift_drawn', 'export_requested', 'export_approved', 'export_refused', 'export_request_read',
         'export_produced', 'export_blocked', 'export_released', 'tampering_recorded', 'tampering_decided')),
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
                            'tampering_recorded', 'tampering_decided')
                    OR reason = 'batch_rejected'))
        AND (step NOT IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read')
            OR reference IS NULL OR (actor_person_id IS NOT NULL AND reference ~ '^concessao/[1-9][0-9]{0,17}$'))
        AND (step <> 'verify_chain' OR reference IS NULL OR reference ~ '^requested-by/[1-9][0-9]{0,17}$'
            OR (reference ~ '^(requested-by/[1-9][0-9]{0,17}/)?seal/(count-below|digest-differs)$' AND reason = 'verification_failed' AND corrects IS NULL))
        AND (reference IS NULL OR step IN ('owner_window_opened', 'owner_window_closed', 'restored', 'taxonomy_change_declared', 'export_requested', 'export_approved', 'export_refused',
                'export_produced', 'export_blocked', 'export_released') OR reference ~ '^[A-Za-z0-9._/-]{1,64}$')
        AND (step NOT IN ('owner_window_opened', 'owner_window_closed', 'restored') OR reference ~ '^[a-z0-9=;]{1,160}$')
        AND (step <> 'restore_rehearsed' OR reference ~ '^[a-z]+(\.[a-z]+)*$')
        AND (step NOT IN ('item_emptied', 'item_emptying_refused') OR item_kind = 'item_text')
        AND (step = 'item_emptied') = (reason IN ('removal_requested_by_subject', 'contract_requirement'))
        AND (step = 'item_emptying_refused') = (reason IN ('author_without_function', 'item_already_emptied'))
        AND (step <> 'item_emptied' OR actor_person_id IS NOT NULL)),
    ADD CONSTRAINT custody_event_verification_shape CHECK (
        (step IN ('verify_chain', 'verify_guarantees', 'seal_recorded', 'owner_window_opened', 'owner_window_closed', 'restored', 'restore_rehearsed', 'tampering_recorded'))
            = (item_kind = 'custody_chain')
        AND (step IN ('verify_chain', 'verify_guarantees', 'owner_window_closed', 'restored', 'restore_rehearsed')) = (reason IN ('verification_passed', 'verification_failed'))
        AND (step NOT IN ('verify_chain', 'verify_guarantees', 'owner_window_opened', 'owner_window_closed', 'restored', 'restore_rehearsed') OR actor_system)
        AND (step NOT IN ('verify_guarantees', 'owner_window_closed') OR (corrects IS NULL AND item_id BETWEEN 0 AND 63 AND (reason = 'verification_passed') = (item_id = 0)))
        AND (step <> 'owner_window_opened' OR (corrects IS NULL AND reason = 'administrative_act' AND item_id >= 0))
        AND (step <> 'restored' OR (corrects IS NULL AND item_id >= 0))
        AND (step <> 'restore_rehearsed' OR (corrects IS NULL AND item_id BETWEEN 0 AND 255 AND (reason = 'verification_passed') = (item_id = 0)))),
    ADD CONSTRAINT custody_event_domain_shape CHECK (
        (step IN ('domain_created', 'domain_label_rotated', 'domain_label_revoked', 'domain_rewrapped', 'taxonomy_change_declared', 'example_withheld', 'taxonomy_examples_checked', 'date_shift_drawn'))
            = (item_kind = 'domain' AND step NOT IN ('reversal_request_refused', 'metrics_read', 'glossary_example_refused', 'free_text_confirmed', 'tampering_decided'))
        AND (step NOT IN ('domain_created', 'domain_label_rotated', 'domain_label_revoked', 'domain_rewrapped', 'taxonomy_change_declared', 'example_withheld', 'taxonomy_examples_checked', 'date_shift_drawn')
            OR (actor_system AND reason = 'administrative_act' AND corrects IS NULL))
        AND (step NOT IN ('domain_created', 'domain_rewrapped', 'date_shift_drawn') OR reference IS NULL)
        AND (step <> 'domain_label_rotated' OR coalesce(reference ~ '^v[1-9][0-9]*$', false))
        AND (step <> 'domain_label_revoked' OR coalesce(reference ~ '^(texto-bruto|mapa-reversao|deslocamento-datas)/[1-9][0-9]*/v[1-9][0-9]*$', false))
        AND (step <> 'domain_label_revoked' OR split_part(reference, '/', 2) = item_id::text)
        AND (step <> 'taxonomy_change_declared' OR coalesce(reference ~ '^(clarified|redefined|removed|split)/[a-z0-9][a-z0-9._-]{0,63}$', false))
        AND (step <> 'example_withheld' OR coalesce(reference ~ '^exemplo/[1-9][0-9]{0,17}$', false))
        AND (step <> 'taxonomy_examples_checked' OR coalesce(reference ~ '^versao/[1-9][0-9]{0,17}/item/(0|[1-9][0-9]{0,17})$', false))),
    ADD CONSTRAINT custody_event_tampering_shape CHECK (
        step NOT IN ('tampering_recorded', 'tampering_decided')
        OR (actor_person_id IS NOT NULL AND reason = 'administrative_act' AND corrects IS NULL
            AND CASE step WHEN 'tampering_recorded' THEN item_kind = 'custody_chain' AND item_id = 0 ELSE item_kind = 'domain' END));

-- What was recorded as tampering and the domain has not decided on yet.
CREATE FUNCTION public.undecided_tampering(of_domain integer) RETURNS TABLE (sequence bigint, recorded_by_person bigint, document text, recorded_at timestamptz)
LANGUAGE sql STABLE
AS $undecided$
    SELECT r.sequence, r.actor_person_id, r.reference, r.occurred_at FROM public.custody_event r
    WHERE r.item_kind = 'custody_chain' AND r.item_id = 0 AND r.step = 'tampering_recorded'
        AND r.sequence > coalesce((SELECT max(d.sequence) FROM public.custody_event d WHERE d.item_kind = 'domain' AND d.item_id = of_domain AND d.step = 'tampering_decided'), 0)
$undecided$;

-- Whether nothing of the domain may leave: the production asks it, and so does whatever hands an export over.
CREATE FUNCTION public.export_tampering_pending(of_domain integer) RETURNS boolean
LANGUAGE sql STABLE
RETURN EXISTS (SELECT 1 FROM public.undecided_tampering(of_domain));

-- Why the person may not write the event now; null when they may. Who recorded the tampering is told by their number, so that leaving the administration for the curation changes nothing.
CREATE FUNCTION public.tampering_refusal(of_step text, of_domain integer, of_person bigint) RETURNS text
LANGUAGE sql STABLE
RETURN CASE
    WHEN of_step = 'tampering_recorded' THEN
        CASE WHEN NOT EXISTS (SELECT 1 FROM public.person p WHERE p.id = of_person AND p.active AND p.function_name = 'Administração técnica') THEN 'tampering_function' END
    WHEN public.function_in(of_person, of_domain) IS DISTINCT FROM 'Curadoria do acervo' THEN 'tampering_function'
    WHEN NOT public.export_tampering_pending(of_domain) THEN 'tampering_pending'
    WHEN EXISTS (SELECT 1 FROM public.undecided_tampering(of_domain) u WHERE u.recorded_by_person = of_person) THEN 'tampering_by_another'
END;

CREATE FUNCTION public.refuse_tampering_out_of_turn() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
DECLARE
    refusal text := public.tampering_refusal(NEW.step, NEW.item_id::integer, NEW.actor_person_id);
BEGIN
    IF refusal IS NOT NULL AND NOT public.restore_window_is_open() THEN
        RAISE EXCEPTION 'tampering is recorded by the technical administration, and decided on once by who curates the domain and did not record it'
            USING ERRCODE = 'CE007', CONSTRAINT = refusal, SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

-- Refused as while the chain is broken, so that the production is put off and made again whole after the decision, with nothing closed.
CREATE FUNCTION public.refuse_export_run_while_tampered() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF NEW.domain_id IS NOT DISTINCT FROM public.declared_domain() AND NOT public.restore_window_is_open() AND public.export_tampering_pending(NEW.domain_id) THEN
        RAISE EXCEPTION 'tampering was recorded and the domain has not decided to export again'
            USING ERRCODE = 'CE002', CONSTRAINT = 'export_run_tampering_decided', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

CREATE TRIGGER custody_event_tampering BEFORE INSERT ON public.custody_event FOR EACH ROW
    WHEN (NEW.step IN ('tampering_recorded', 'tampering_decided')) EXECUTE FUNCTION public.refuse_tampering_out_of_turn();
CREATE TRIGGER export_run_waits_for_the_decision BEFORE INSERT OR UPDATE ON content.export_run FOR EACH ROW EXECUTE FUNCTION public.refuse_export_run_while_tampered();
ALTER TABLE public.custody_event ENABLE ALWAYS TRIGGER custody_event_tampering;
ALTER TABLE content.export_run ENABLE ALWAYS TRIGGER export_run_waits_for_the_decision;
