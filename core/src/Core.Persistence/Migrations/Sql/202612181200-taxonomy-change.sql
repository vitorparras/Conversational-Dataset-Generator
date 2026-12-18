-- What a new version of the taxonomy changed (issue 146): the version keeps a digest of the text of each category, so that the next one is compared with it and no definition comes to
-- the table, and the changes its file declared, each as its kind and the category. Both are identifiers and digests, one per line. A version recorded before this has neither.
ALTER TABLE content.taxonomy_version
    ADD COLUMN category_digests text,
    ADD COLUMN declared_changes text,
    ADD CONSTRAINT taxonomy_version_category_digests CHECK (category_digests ~ '^[a-z0-9][a-z0-9._-]{0,63}=[0-9a-f]{64}(\n[a-z0-9][a-z0-9._-]{0,63}=[0-9a-f]{64})*$'),
    ADD CONSTRAINT taxonomy_version_declared_changes CHECK (declared_changes ~ '^(clarified|redefined|removed|split)/[a-z0-9][a-z0-9._-]{0,63}(\n(clarified|redefined|removed|split)/[a-z0-9][a-z0-9._-]{0,63})*$');

GRANT INSERT (category_digests, declared_changes), UPDATE (category_digests) ON content.taxonomy_version TO app;

-- As the 202612141500 had it, with the one change a version takes: the digests of a version recorded without them, once, which its own file gives at a start.
CREATE OR REPLACE FUNCTION public.refuse_taxonomy_version_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF TG_OP = 'UPDATE' THEN
        IF OLD.category_digests IS NULL AND NEW.category_digests IS NOT NULL
            AND pg_catalog.to_jsonb(NEW) - 'category_digests' = pg_catalog.to_jsonb(OLD) - 'category_digests' THEN
            RETURN NEW;
        END IF;
    END IF;

    RAISE EXCEPTION 'a version of the taxonomy is written once and never changes'
        USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
END
$refuse$;

-- The chain learns the change declared: by the system, about the domain, one event for each category, with the kind of the change and the category as the reference, which is longer than
-- the number of a protocol when the identifier takes its 64 characters. Only the lists grow, from the 202612152300 (steps and references) and the 202612152200 (events about a domain);
-- every step and clause they fix stays.
ALTER TABLE public.custody_event
    DROP CONSTRAINT custody_event_step_listed,
    DROP CONSTRAINT custody_event_emptying_shape,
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
         'report_recorded', 'report_confirmed', 'report_rejected', 'taxonomy_change_declared')),
    ADD CONSTRAINT custody_event_emptying_shape CHECK (
        (step IN ('recovery_tested', 'verify_chain')
            OR step IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read')
            OR (reference IS NOT NULL)
                = (step IN ('item_emptied', 'item_emptying_refused', 'domain_label_rotated', 'key_loss_declared', 'owner_window_opened', 'owner_window_closed', 'restored',
                            'restore_rehearsed', 'domain_label_revoked', 'password_changed', 'configuration_approved', 'configuration_refused', 'configuration_in_force',
                            'configuration_not_applied', 'batch_sanitized', 'sanitization_rerun', 'item_resanitized',
                            'reversal_requested', 'reversal_request_refused', 'reversal_authorized', 'reversal_revealed', 'domain_granted', 'password_reset_issued',
                            'access_refused', 'custodian_declared', 'metrics_read', 'assignment_made', 'assignment_removed', 'assignment_refused',
                            'report_recorded', 'report_confirmed', 'report_rejected', 'taxonomy_change_declared')
                    OR reason = 'batch_rejected'))
        AND (step NOT IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read')
            OR reference IS NULL OR (actor_person_id IS NOT NULL AND reference ~ '^concessao/[1-9][0-9]{0,17}$'))
        AND (step <> 'verify_chain' OR reference IS NULL OR reference ~ '^requested-by/[1-9][0-9]{0,17}$'
            OR (reference ~ '^(requested-by/[1-9][0-9]{0,17}/)?seal/(count-below|digest-differs)$' AND reason = 'verification_failed' AND corrects IS NULL))
        AND (reference IS NULL OR step IN ('owner_window_opened', 'owner_window_closed', 'restored', 'taxonomy_change_declared') OR reference ~ '^[A-Za-z0-9._/-]{1,64}$')
        AND (step NOT IN ('owner_window_opened', 'owner_window_closed', 'restored') OR reference ~ '^[a-z0-9=;]{1,160}$')
        AND (step <> 'restore_rehearsed' OR reference ~ '^[a-z]+(\.[a-z]+)*$')
        AND (step NOT IN ('item_emptied', 'item_emptying_refused') OR item_kind = 'item_text')
        AND (step = 'item_emptied') = (reason IN ('removal_requested_by_subject', 'contract_requirement'))
        AND (step = 'item_emptying_refused') = (reason IN ('author_without_function', 'item_already_emptied'))
        AND (step <> 'item_emptied' OR actor_person_id IS NOT NULL)),
    ADD CONSTRAINT custody_event_domain_shape CHECK (
        (step IN ('domain_created', 'domain_label_rotated', 'domain_label_revoked', 'domain_rewrapped', 'taxonomy_change_declared'))
            = (item_kind = 'domain' AND step NOT IN ('reversal_request_refused', 'metrics_read', 'glossary_example_refused'))
        AND (step NOT IN ('domain_created', 'domain_label_rotated', 'domain_label_revoked', 'domain_rewrapped', 'taxonomy_change_declared')
            OR (actor_system AND reason = 'administrative_act' AND corrects IS NULL))
        AND (step NOT IN ('domain_created', 'domain_rewrapped') OR reference IS NULL)
        AND (step <> 'domain_label_rotated' OR coalesce(reference ~ '^v[1-9][0-9]*$', false))
        AND (step <> 'domain_label_revoked' OR coalesce(reference ~ '^(texto-bruto|mapa-reversao|deslocamento-datas)/[1-9][0-9]*/v[1-9][0-9]*$', false))
        AND (step <> 'domain_label_revoked' OR split_part(reference, '/', 2) = item_id::text)
        AND (step <> 'taxonomy_change_declared' OR coalesce(reference ~ '^(clarified|redefined|removed|split)/[a-z0-9][a-z0-9._-]{0,63}$', false)));
