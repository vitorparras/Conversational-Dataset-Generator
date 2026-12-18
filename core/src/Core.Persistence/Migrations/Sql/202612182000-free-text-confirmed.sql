-- The chain learns the confirmation that a text of the curation is not personal data: by a person, about the domain, with no reference, so that the event says neither which text nor
-- what was found in it. Only the lists grow, from the 202612181200 (steps and events about a domain) and the 202612152200 (the shape the refusal of an example already has).
ALTER TABLE public.custody_event
    DROP CONSTRAINT custody_event_step_listed,
    DROP CONSTRAINT custody_event_domain_shape,
    DROP CONSTRAINT custody_event_glossary_shape,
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
         'report_recorded', 'report_confirmed', 'report_rejected', 'taxonomy_change_declared', 'free_text_confirmed')),
    ADD CONSTRAINT custody_event_domain_shape CHECK (
        (step IN ('domain_created', 'domain_label_rotated', 'domain_label_revoked', 'domain_rewrapped', 'taxonomy_change_declared'))
            = (item_kind = 'domain' AND step NOT IN ('reversal_request_refused', 'metrics_read', 'glossary_example_refused', 'free_text_confirmed'))
        AND (step NOT IN ('domain_created', 'domain_label_rotated', 'domain_label_revoked', 'domain_rewrapped', 'taxonomy_change_declared')
            OR (actor_system AND reason = 'administrative_act' AND corrects IS NULL))
        AND (step NOT IN ('domain_created', 'domain_rewrapped') OR reference IS NULL)
        AND (step <> 'domain_label_rotated' OR coalesce(reference ~ '^v[1-9][0-9]*$', false))
        AND (step <> 'domain_label_revoked' OR coalesce(reference ~ '^(texto-bruto|mapa-reversao|deslocamento-datas)/[1-9][0-9]*/v[1-9][0-9]*$', false))
        AND (step <> 'domain_label_revoked' OR split_part(reference, '/', 2) = item_id::text)
        AND (step <> 'taxonomy_change_declared' OR coalesce(reference ~ '^(clarified|redefined|removed|split)/[a-z0-9][a-z0-9._-]{0,63}$', false))),
    ADD CONSTRAINT custody_event_glossary_shape CHECK (
        step NOT IN ('glossary_example_refused', 'free_text_confirmed')
            OR (item_kind = 'domain' AND actor_person_id IS NOT NULL AND reason = 'administrative_act' AND corrects IS NULL
                AND (step <> 'free_text_confirmed' OR reference IS NULL)));
