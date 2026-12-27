-- The draw of the shift of the dates of a domain is an event of the chain: by the system, about the domain, with no reference, so that nothing of the shift is told. The list of steps only
-- grows, from the 202612261600, and the shape of the events about a domain is the one of the 202612221200 with the draw in it.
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
         'assignment_made', 'assignment_removed', 'assignment_refused', 'glossary_example_refused',
         'report_recorded', 'report_confirmed', 'report_rejected', 'taxonomy_change_declared',
         'campaign_opened', 'campaign_closed', 'free_text_confirmed', 'divergence_opened', 'divergence_resolved',
         'campaign_redistributed', 'campaign_label_read', 'measurement_recorded', 'example_withheld', 'taxonomy_examples_checked', 'opinion_issued',
         'language_service_restarted', 'language_service_not_restarted', 'date_shift_drawn')),
    ADD CONSTRAINT custody_event_domain_shape CHECK (
        (step IN ('domain_created', 'domain_label_rotated', 'domain_label_revoked', 'domain_rewrapped', 'taxonomy_change_declared', 'example_withheld', 'taxonomy_examples_checked', 'date_shift_drawn'))
            = (item_kind = 'domain' AND step NOT IN ('reversal_request_refused', 'metrics_read', 'glossary_example_refused', 'free_text_confirmed'))
        AND (step NOT IN ('domain_created', 'domain_label_rotated', 'domain_label_revoked', 'domain_rewrapped', 'taxonomy_change_declared', 'example_withheld', 'taxonomy_examples_checked', 'date_shift_drawn')
            OR (actor_system AND reason = 'administrative_act' AND corrects IS NULL))
        AND (step NOT IN ('domain_created', 'domain_rewrapped', 'date_shift_drawn') OR reference IS NULL)
        AND (step <> 'domain_label_rotated' OR coalesce(reference ~ '^v[1-9][0-9]*$', false))
        AND (step <> 'domain_label_revoked' OR coalesce(reference ~ '^(texto-bruto|mapa-reversao|deslocamento-datas)/[1-9][0-9]*/v[1-9][0-9]*$', false))
        AND (step <> 'domain_label_revoked' OR split_part(reference, '/', 2) = item_id::text)
        AND (step <> 'taxonomy_change_declared' OR coalesce(reference ~ '^(clarified|redefined|removed|split)/[a-z0-9][a-z0-9._-]{0,63}$', false))
        AND (step <> 'example_withheld' OR coalesce(reference ~ '^exemplo/[1-9][0-9]{0,17}$', false))
        AND (step <> 'taxonomy_examples_checked' OR coalesce(reference ~ '^versao/[1-9][0-9]{0,17}/item/(0|[1-9][0-9]{0,17})$', false)));
