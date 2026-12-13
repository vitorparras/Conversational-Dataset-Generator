-- The link that resets the password of a person (decision 0079): the administration issues it and never chooses nor sees the password, which the person defines through it. The row keeps
-- the digest of the secret alone, never the secret nor the address it went to; it is used once, until its term, and only the newest of the person counts. Like the address of e-mail, it has
-- no history worth keeping, so the copy of the data and a restoration leave it out: a person restored with a link pending asks for another.
CREATE TABLE public.password_reset_link (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    person_id bigint NOT NULL REFERENCES public.person (id),
    digest bytea NOT NULL CONSTRAINT password_reset_link_digest_unique UNIQUE CONSTRAINT password_reset_link_digest_shape CHECK (octet_length(digest) = 32),
    issued_at timestamptz NOT NULL,
    issued_by bigint NOT NULL REFERENCES public.person (id),
    expires_at timestamptz NOT NULL,
    via text NOT NULL CONSTRAINT password_reset_link_via_listed CHECK (via IN ('email', 'manual')),
    used_at timestamptz,
    CONSTRAINT password_reset_link_expires_after_issued CHECK (expires_at > issued_at)
);

CREATE INDEX password_reset_link_of_person ON public.password_reset_link (person_id, id);

-- The application issues a link and marks it used; nobody deletes nor empties the table, the owner included.
GRANT SELECT ON public.password_reset_link TO app;
GRANT INSERT (person_id, digest, issued_at, issued_by, expires_at, via) ON public.password_reset_link TO app;
GRANT UPDATE (used_at) ON public.password_reset_link TO app;
REVOKE ALL ON public.password_reset_link FROM PUBLIC;
REVOKE DELETE, TRUNCATE ON public.password_reset_link FROM CURRENT_USER;

CREATE FUNCTION public.password_reset_link_used_once() RETURNS trigger
LANGUAGE plpgsql
AS $used$
BEGIN
    IF OLD.used_at IS NULL AND NEW.used_at IS NOT NULL THEN
        RETURN NEW;
    END IF;

    RAISE EXCEPTION 'a link is used once and never changed after' USING ERRCODE = 'restrict_violation';
END
$used$;

CREATE TRIGGER password_reset_link_used_once BEFORE UPDATE ON public.password_reset_link FOR EACH ROW EXECUTE FUNCTION public.password_reset_link_used_once();
ALTER TABLE public.password_reset_link ENABLE ALWAYS TRIGGER password_reset_link_used_once;

-- The issue is a step of the chain, by the person of the administration about the person whose password stops, with how many sessions ended and the way the link goes in the reference,
-- never the secret nor the address. The definition through the link is the person_password_set of today, by the person. Only the lists grow, from the 202612101400: every step and
-- clause they fix stays, and the new step comes in beside them with a check of its own shape.
ALTER TABLE public.custody_event
    DROP CONSTRAINT custody_event_step_listed,
    DROP CONSTRAINT custody_event_emptying_shape,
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
         'reversal_revealed', 'reversal_denied', 'pseudonymized_text_read', 'item_cleared', 'domain_granted', 'domain_grant_revoked', 'password_reset_issued')),
    ADD CONSTRAINT custody_event_emptying_shape CHECK (
        (step IN ('recovery_tested', 'verify_chain')
            OR (reference IS NOT NULL)
                = (step IN ('item_emptied', 'item_emptying_refused', 'domain_label_rotated', 'key_loss_declared', 'owner_window_opened', 'owner_window_closed', 'restored',
                            'restore_rehearsed', 'domain_label_revoked', 'password_changed', 'configuration_approved', 'configuration_refused', 'configuration_in_force',
                            'configuration_not_applied', 'batch_sanitized', 'sanitization_rerun', 'item_resanitized',
                            'reversal_requested', 'reversal_request_refused', 'reversal_authorized', 'reversal_revealed', 'domain_granted', 'password_reset_issued')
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
    ADD CONSTRAINT custody_event_reset_issued_shape CHECK (
        step <> 'password_reset_issued'
        OR (item_kind = 'person' AND actor_person_id IS NOT NULL AND reason = 'administrative_act' AND corrects IS NULL
            AND reference ~ '^sessions/(0|[1-9][0-9]{0,8})/via/(email|manual)$'));
