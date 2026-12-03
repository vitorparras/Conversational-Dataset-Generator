-- The clearance of an item reads it (202611261606-item-cleared): the trigger that takes the clearance looks for the item written in the same transaction, not emptied and of the
-- version cleared. That access gets an event of its own, item_cleared, written by the system in the transaction of the clearance: about the item, read as the reason and with no
-- reference. The chain refuses every event of the step with another shape. The database does not refuse a clearance without its event; the audit sees it after.

ALTER TABLE public.custody_event
    DROP CONSTRAINT custody_event_step_listed,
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
         'reversal_revealed', 'reversal_denied', 'pseudonymized_text_read', 'item_cleared')),
    ADD CONSTRAINT custody_event_clearance_shape CHECK (step <> 'item_cleared'
        OR (item_kind = 'item_text' AND actor_system AND actor_person_id IS NULL AND reason = 'content_read' AND reference IS NULL));
