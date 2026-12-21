-- The chain learns two acts of the curation on a campaign: what was left by who no longer annotates drawn again among the others, and the name behind one code opened. The lookup says of
-- whom by the identifier in the reference, never by the code nor by the name; the redistribution says nothing more than the campaign, since each person who received has the event of theirs.
-- Only the lists grow, from the 202612182000 (steps) and the 202612182100 (the shape of an event about a campaign).
ALTER TABLE public.custody_event
    DROP CONSTRAINT custody_event_step_listed,
    DROP CONSTRAINT custody_event_campaign_shape,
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
         'campaign_opened', 'campaign_closed', 'free_text_confirmed',
         'campaign_redistributed', 'campaign_label_read')),
    ADD CONSTRAINT custody_event_campaign_shape CHECK (
        (step NOT IN ('campaign_opened', 'campaign_closed', 'campaign_redistributed', 'campaign_label_read') OR item_kind = 'campaign')
        AND (item_kind <> 'campaign' OR (step IN ('campaign_opened', 'campaign_closed', 'campaign_redistributed', 'campaign_label_read', 'assignment_made')
            AND reason = 'administrative_act' AND actor_person_id IS NOT NULL AND corrects IS NULL
            AND (reference IS NULL) = (step NOT IN ('assignment_made', 'campaign_label_read'))))
        AND (step <> 'campaign_label_read' OR reference ~ '^pessoa/[1-9][0-9]{0,17}$'));
