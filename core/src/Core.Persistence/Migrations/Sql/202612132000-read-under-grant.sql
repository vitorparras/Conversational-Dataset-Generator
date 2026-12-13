-- A reading of a text by a person is tied to the grant that allowed it: the event of the reading carries concessao/<id> in its reference, and the grant row never changes, so the purpose of a
-- reading is the one of the day it happened even after a renewal. The reading by the system carries no reference. The shape below is the one of 202612101400 with the readings let through to it.
ALTER TABLE public.custody_event
    DROP CONSTRAINT custody_event_emptying_shape,
    ADD CONSTRAINT custody_event_emptying_shape CHECK (
        (step IN ('recovery_tested', 'verify_chain')
            OR step IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read')
            OR (reference IS NOT NULL)
                = (step IN ('item_emptied', 'item_emptying_refused', 'domain_label_rotated', 'key_loss_declared', 'owner_window_opened', 'owner_window_closed', 'restored',
                            'restore_rehearsed', 'domain_label_revoked', 'password_changed', 'configuration_approved', 'configuration_refused', 'configuration_in_force',
                            'configuration_not_applied', 'batch_sanitized', 'sanitization_rerun', 'item_resanitized',
                            'reversal_requested', 'reversal_request_refused', 'reversal_authorized', 'reversal_revealed', 'domain_granted')
                    OR reason = 'batch_rejected'))
        AND (step NOT IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read')
            OR reference IS NULL OR (actor_person_id IS NOT NULL AND reference ~ '^concessao/[1-9][0-9]{0,17}$'))
        AND (step <> 'verify_chain' OR reference IS NULL OR reference ~ '^requested-by/[1-9][0-9]{0,17}$'
            OR (reference ~ '^(requested-by/[1-9][0-9]{0,17}/)?seal/(count-below|digest-differs)$' AND reason = 'verification_failed' AND corrects IS NULL))
        AND (reference IS NULL OR step IN ('owner_window_opened', 'owner_window_closed', 'restored') OR reference ~ '^[A-Za-z0-9._/-]{1,64}$')
        AND (step NOT IN ('owner_window_opened', 'owner_window_closed', 'restored') OR reference ~ '^[a-z0-9=;]{1,160}$')
        AND (step <> 'restore_rehearsed' OR reference ~ '^[a-z]+(\.[a-z]+)*$')
        AND (step NOT IN ('item_emptied', 'item_emptying_refused') OR item_kind = 'item_text')
        AND (step = 'item_emptied') = (reason IN ('removal_requested_by_subject', 'contract_requirement'))
        AND (step = 'item_emptying_refused') = (reason IN ('author_without_function', 'item_already_emptied'))
        AND (step <> 'item_emptied' OR actor_person_id IS NOT NULL));

-- The reading of a person names a grant of that same person, not revoked and not expired at the instant of the reading; any other is refused, and so is the reading with none. The events a
-- restore puts back are the ones the copy holds, read under grants that may have ended since, so the window of a restore lets them through as they were.
CREATE FUNCTION public.custody_event_read_under_grant() RETURNS trigger
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog
AS $grant$
BEGIN
    IF NEW.actor_person_id IS NOT NULL
        AND NEW.step IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read')
        AND NOT public.restore_window_is_open()
        AND NOT EXISTS (SELECT 1 FROM public.domain_grant g
                        WHERE NEW.reference = 'concessao/' || g.id AND g.person_id = NEW.actor_person_id AND g.revoked_at IS NULL AND g.expires_at > now()) THEN
        RAISE EXCEPTION 'the reading of a person names no grant of that person in force'
            USING ERRCODE = 'check_violation', CONSTRAINT = 'custody_event_read_under_grant', SCHEMA = 'public', TABLE = 'custody_event';
    END IF;

    RETURN NEW;
END
$grant$;

REVOKE ALL ON FUNCTION public.custody_event_read_under_grant() FROM PUBLIC;

CREATE TRIGGER custody_event_read_under_grant BEFORE INSERT ON public.custody_event FOR EACH ROW EXECUTE FUNCTION public.custody_event_read_under_grant();
ALTER TABLE public.custody_event ENABLE ALWAYS TRIGGER custody_event_read_under_grant;
