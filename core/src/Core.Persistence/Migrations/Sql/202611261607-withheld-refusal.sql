-- The review that reaches a withheld item rejects the batch at it: the review neither reads nor passes an item not cleared for the version it holds, so the person who reviews
-- rejects the whole batch there, with a reason of the chain of its own, review_withheld, that tells neither personal data found nor an item without the text, and a motive of its own.
ALTER TABLE public.custody_event
    DROP CONSTRAINT custody_event_reason_listed,
    DROP CONSTRAINT custody_event_batch_shape,
    ADD CONSTRAINT custody_event_reason_listed CHECK (reason IN
        ('administrative_act', 'correction_of_record', 'content_read', 'verification_passed', 'verification_failed',
         'removal_requested_by_subject', 'contract_requirement', 'author_without_function', 'item_already_emptied',
         'credentials_accepted', 'password_wrong', 'account_not_recognized',
         'batch_accepted', 'batch_rejected', 'review_clean', 'review_found',
         'sanitization_identical', 'sanitization_replaced', 'sanitization_refused', 'sanitization_superseded',
         'reversal_function', 'reversal_scope', 'reversal_self', 'reversal_expired', 'reversal_used', 'reversal_emptied', 'review_refused', 'review_withheld')),
    ADD CONSTRAINT custody_event_batch_shape CHECK (
        (step IN ('batch_opened', 'batch_closed', 'batch_sampled', 'batch_reviewed', 'batch_sanitized', 'batch_pseudonymized', 'origin_read')) = (item_kind = 'ingestion_batch')
        AND (step = 'batch_closed') = (reason IN ('batch_accepted', 'batch_rejected'))
        AND (step = 'batch_reviewed') = (reason IN ('review_clean', 'review_found', 'review_refused', 'review_withheld'))
        AND (step NOT IN ('batch_opened', 'batch_sampled') OR (reason = 'administrative_act' AND actor_person_id IS NOT NULL))
        AND (step <> 'batch_reviewed' OR actor_person_id IS NOT NULL)
        AND (step <> 'origin_read' OR (reason = 'content_read' AND reference IS NULL))
        AND (step NOT IN ('batch_opened', 'batch_closed', 'batch_sampled', 'batch_reviewed', 'batch_sanitized', 'batch_pseudonymized', 'origin_read') OR corrects IS NULL)
        AND (step <> 'batch_sanitized' OR (reason = 'administrative_act' AND reference ~ '^[0-9a-f]{64}$'))
        AND (step <> 'batch_pseudonymized' OR (reason = 'administrative_act' AND reference IS NULL))
        AND (step <> 'batch_closed' OR (reason = 'batch_rejected') = (reference IS NOT NULL))
        AND (step <> 'batch_closed' OR reference IS NULL OR reference ~ '^[a-z][a-z0-9_]{0,62}$'));

-- The function of the 202611261605 with everything it refused still refused, and the review that stops at a withheld item told apart by its reason.
CREATE OR REPLACE FUNCTION public.refuse_batch_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
DECLARE
    sampling boolean := OLD.review_sample IS NULL AND NEW.review_sample IS NOT NULL;
    reviewing boolean := OLD.reviewed_by IS NULL AND NEW.reviewed_by IS NOT NULL;
    marking boolean := NEW.reviewed_position IS DISTINCT FROM OLD.reviewed_position;
    places integer := COALESCE(pg_catalog.cardinality(pg_catalog.string_to_array(OLD.review_sample, ',')), 0);
BEGIN
    IF OLD.state IS DISTINCT FROM 'open' OR NEW.state IS NULL OR NEW.state NOT IN ('open', 'accepted', 'rejected')
        OR NEW.id IS DISTINCT FROM OLD.id OR NEW.domain_id IS DISTINCT FROM OLD.domain_id
        OR NEW.opened_by IS DISTINCT FROM OLD.opened_by OR NEW.opened_at IS DISTINCT FROM OLD.opened_at
        OR NEW.declared_form IS DISTINCT FROM OLD.declared_form OR NEW.source_form IS DISTINCT FROM OLD.source_form
        OR (OLD.review_sample IS NOT NULL AND NEW.review_sample IS DISTINCT FROM OLD.review_sample)
        OR (OLD.reviewed_by IS NOT NULL AND NEW.reviewed_by IS DISTINCT FROM OLD.reviewed_by)
        OR NEW.sampled_at IS DISTINCT FROM OLD.sampled_at OR NEW.reviewed_at IS DISTINCT FROM OLD.reviewed_at
        OR (sampling AND (reviewing OR marking OR NEW.state <> 'open'))
        OR (reviewing AND (OLD.review_sample IS NULL OR marking))
        OR (marking AND (OLD.review_sample IS NULL OR OLD.reviewed_by IS NOT NULL OR NEW.state <> 'open' OR NEW.review_finding IS NOT NULL
            OR NEW.reviewed_position <> OLD.reviewed_position + 1 OR NEW.reviewed_position > places))
        OR (NEW.state = 'open' AND NOT (sampling OR reviewing OR marking))
        OR (NEW.state = 'open' AND NEW.review_finding IS NOT NULL)
        OR (reviewing AND NEW.state = 'accepted')
        OR (reviewing AND (NEW.state = 'rejected') <> (NEW.review_finding IS NOT NULL))
        OR (NEW.finding_position IS DISTINCT FROM OLD.finding_position AND NOT reviewing)
        OR (reviewing AND (NEW.finding_position IS NOT NULL) <> (NEW.review_finding IS NOT NULL))
        OR (reviewing AND NEW.finding_position IS NOT NULL AND (NEW.finding_position < 1 OR NEW.finding_position > OLD.reviewed_position + 1 OR NEW.finding_position > places)) THEN
        RAISE EXCEPTION 'a batch passes from open to accepted or to rejected, once, and its sample is drawn, marked place by place and reviewed once; nothing else of it changes'
            USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF NEW.state = 'accepted' AND (OLD.reviewed_by IS NULL OR OLD.review_finding IS NOT NULL) THEN
        RAISE EXCEPTION 'a batch is accepted only after the review of its sample, and the review found nothing'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF NEW.state = 'accepted' AND (OLD.reviewed_position <> places OR NOT public.batch_sample_pseudonymized(NEW.id, NEW.domain_id, places)) THEN
        RAISE EXCEPTION 'a batch is accepted only after every place of its sample was marked and with the pseudonymized text of every item of it'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF reviewing AND NEW.review_finding = 'sem_pseudonimizado' AND (NEW.motive IS DISTINCT FROM 'sample_item_not_pseudonymized'
        OR public.batch_sample_pseudonymized(NEW.id, NEW.domain_id, NEW.finding_position)
        OR NOT public.batch_sample_pseudonymized(NEW.id, NEW.domain_id, NEW.finding_position - 1)) THEN
        RAISE EXCEPTION 'a review stops at an item without the pseudonymized text only at the first such item of the sample, and rejects the batch with the motive of that'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF (sampling AND NOT public.batch_event_of_this_transaction(NEW.id, 'batch_sampled', 'administrative_act', NULL))
        OR (reviewing AND NOT public.batch_event_by(NEW.id, 'batch_reviewed',
            CASE WHEN NEW.review_finding IS NULL THEN 'review_clean' WHEN NEW.review_finding = 'sem_pseudonimizado' THEN 'review_refused'
                WHEN NEW.review_finding = 'item_retido' THEN 'review_withheld' ELSE 'review_found' END, NEW.reviewed_by))
        OR (NEW.state <> 'open' AND NOT public.batch_event_of_this_transaction(NEW.id, 'batch_closed', CASE NEW.state WHEN 'accepted' THEN 'batch_accepted' ELSE 'batch_rejected' END, NEW.motive)) THEN
        RAISE EXCEPTION 'a batch changes only with the event of the change, with the same outcome and motive, in the same transaction'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF sampling THEN
        NEW.sampled_at := pg_catalog.now();
    END IF;

    IF reviewing THEN
        NEW.reviewed_at := pg_catalog.now();
    END IF;

    IF NEW.state <> 'open' THEN
        NEW.closed_at := pg_catalog.now();
    END IF;

    RETURN NEW;
END
$refuse$;

-- The guard of the 202611261606 with everything it refused still refused, but the review that stops at a withheld item with its own finding: it holds only at the first withheld item of
-- the sample, at a place the review reached, and with its own motive; anywhere else, or with another motive, it is refused.
CREATE OR REPLACE FUNCTION public.refuse_batch_change_at_withheld() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
DECLARE
    withheld_review boolean := OLD.reviewed_by IS NULL AND NEW.reviewed_by IS NOT NULL AND NEW.review_finding = 'item_retido';
BEGIN
    IF withheld_review AND (NEW.motive IS DISTINCT FROM 'sample_item_withheld' OR NEW.finding_position IS NULL
        OR NOT public.batch_sample_item_withheld(NEW.id, NEW.domain_id, NEW.finding_position)
        OR public.batch_sample_withheld(NEW.id, NEW.domain_id, NEW.finding_position - 1)) THEN
        RAISE EXCEPTION 'a review stops at a withheld item only at the first withheld item of the sample, and rejects the batch with the motive of that'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF (NEW.state = 'accepted' AND public.batch_sample_withheld(NEW.id, NEW.domain_id, COALESCE(pg_catalog.cardinality(pg_catalog.string_to_array(OLD.review_sample, ',')), 0)))
        OR (NOT withheld_review AND OLD.reviewed_by IS NULL AND NEW.reviewed_by IS NOT NULL AND NEW.finding_position IS NOT NULL
            AND public.batch_sample_item_withheld(NEW.id, NEW.domain_id, NEW.finding_position)) THEN
        RAISE EXCEPTION 'a batch is accepted only with no item of its sample withheld, and a review stops at a withheld item neither with a finding nor with a refusal'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;
