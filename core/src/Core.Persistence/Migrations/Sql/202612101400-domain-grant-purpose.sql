-- A grant declares its purpose in words and the reference to the term the person took before the first grant, and is an event of the chain (issue 1134, privacidade/006).
-- The purpose is free text and stays in the row, which takes no change but its revocation; the reference has the shape of a protocol number, where no name fits, and is also
-- the reference of the event. Every grant written from now on carries both: the grants that existed before this migration keep the two null, and only they, since what was
-- granted then is not rewritten; they stay valid until their term and are told apart by the null purpose. The moment of the migration is fixed in the check, so that the
-- grants of a copy taken before it are still put back by a restore.
ALTER TABLE public.domain_grant
    ADD COLUMN purpose text,
    ADD COLUMN term_reference text,
    ADD CONSTRAINT domain_grant_purpose_shape CHECK (purpose IS NULL OR (pg_catalog.char_length(purpose) <= 500 AND pg_catalog.btrim(purpose) <> '')),
    ADD CONSTRAINT domain_grant_term_shape CHECK (term_reference IS NULL OR term_reference ~ '^[A-Za-z0-9._/-]{1,64}$'),
    ADD CONSTRAINT domain_grant_purpose_with_term CHECK ((purpose IS NULL) = (term_reference IS NULL));

DO $required$
BEGIN
    EXECUTE pg_catalog.format(
        'ALTER TABLE public.domain_grant ADD CONSTRAINT domain_grant_purpose_required CHECK (purpose IS NOT NULL OR granted_at < %L::timestamptz)', pg_catalog.now());
END
$required$;

-- The one change a row takes is still its revocation: the purpose and the reference join the columns that must stay as they were.
CREATE OR REPLACE FUNCTION public.domain_grant_only_revoked() RETURNS trigger
LANGUAGE plpgsql
AS $revoke$
BEGIN
    -- Nested, because NEW and OLD are null in the statement trigger of TRUNCATE.
    IF TG_OP = 'UPDATE' THEN
        IF OLD.revoked_at IS NULL
            AND (NEW.id, NEW.person_id, NEW.domain_id, NEW.granted_at, NEW.granted_by, NEW.expires_at, NEW.purpose, NEW.term_reference)
            IS NOT DISTINCT FROM (OLD.id, OLD.person_id, OLD.domain_id, OLD.granted_at, OLD.granted_by, OLD.expires_at, OLD.purpose, OLD.term_reference) THEN
            NEW.revoked_at := now();
            NEW.revoked_by := session_user;
            RETURN NEW;
        END IF;
    END IF;

    RAISE EXCEPTION 'a grant is only revoked, once, and never changed nor dropped (% on %)', TG_OP, TG_TABLE_NAME
        USING ERRCODE = 'restrict_violation';
END
$revoke$;

-- Two steps of the chain about the grant, by its number, written by the system, since the owner credential that grants is no person of the registry (who did it stays in
-- granted_by and revoked_by): domain_granted carries the reference to the term, domain_grant_revoked carries none. The purpose never reaches the chain.
-- Only the lists grow, and the shape of the reference from the 202612051200 takes the new step: every step and clause they fix stays.
ALTER TABLE public.custody_event
    DROP CONSTRAINT custody_event_item_kind_listed,
    DROP CONSTRAINT custody_event_step_listed,
    DROP CONSTRAINT custody_event_emptying_shape,
    ADD CONSTRAINT custody_event_item_kind_listed CHECK (item_kind IN
        ('person', 'item_text', 'reversal_map', 'custody_chain', 'content_epoch', 'domain', 'sign_in_attempt', 'master_key', 'ingestion_batch', 'configuration_change',
         'sanitization_rerun', 'reversal_request', 'reversal_authorization', 'reversal_revelation', 'domain_grant')),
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
         'reversal_revealed', 'reversal_denied', 'pseudonymized_text_read', 'item_cleared', 'domain_granted', 'domain_grant_revoked')),
    ADD CONSTRAINT custody_event_emptying_shape CHECK (
        (step IN ('recovery_tested', 'verify_chain')
            OR (reference IS NOT NULL)
                = (step IN ('item_emptied', 'item_emptying_refused', 'domain_label_rotated', 'key_loss_declared', 'owner_window_opened', 'owner_window_closed', 'restored',
                            'restore_rehearsed', 'domain_label_revoked', 'password_changed', 'configuration_approved', 'configuration_refused', 'configuration_in_force',
                            'configuration_not_applied', 'batch_sanitized', 'sanitization_rerun', 'item_resanitized',
                            'reversal_requested', 'reversal_request_refused', 'reversal_authorized', 'reversal_revealed', 'domain_granted')
                    OR reason = 'batch_rejected'))
        AND (step <> 'verify_chain' OR reference IS NULL OR reference ~ '^requested-by/[1-9][0-9]{0,17}$'
            OR (reference ~ '^(requested-by/[1-9][0-9]{0,17}/)?seal/(count-below|digest-differs)$' AND reason = 'verification_failed' AND corrects IS NULL))
        AND (reference IS NULL OR step IN ('owner_window_opened', 'owner_window_closed', 'restored') OR reference ~ '^[A-Za-z0-9._/-]{1,64}$')
        AND (step NOT IN ('owner_window_opened', 'owner_window_closed', 'restored') OR reference ~ '^[a-z0-9=;]{1,160}$')
        AND (step <> 'restore_rehearsed' OR reference ~ '^[a-z]+(\.[a-z]+)*$')
        AND (step NOT IN ('item_emptied', 'item_emptying_refused') OR item_kind = 'item_text')
        AND (step = 'item_emptied') = (reason IN ('removal_requested_by_subject', 'contract_requirement'))
        AND (step = 'item_emptying_refused') = (reason IN ('author_without_function', 'item_already_emptied'))
        AND (step <> 'item_emptied' OR actor_person_id IS NOT NULL)),
    ADD CONSTRAINT custody_event_grant_shape CHECK (
        (step IN ('domain_granted', 'domain_grant_revoked')) = (item_kind = 'domain_grant')
        AND (item_kind <> 'domain_grant' OR (actor_system AND reason = 'administrative_act' AND corrects IS NULL)));
