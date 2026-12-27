-- A batch opened by a submission is whole only when the chain says its items were sanitized, the last write of a submission. Before that event no sample is drawn from it and it is not accepted;
-- it can still be rejected, which is the way out of a submission that was interrupted. A batch with no submission recorded has no such event to wait for. This step changes no row: a batch
-- accepted before it stays accepted, and an open one is held to the rule from now on. The event is found by custody_event_item_step_idx.
CREATE FUNCTION public.refuse_unfinished_submission() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF NEW.submission IS NOT NULL AND (NEW.state = 'accepted' OR (OLD.review_sample IS NULL AND NEW.review_sample IS NOT NULL))
        AND NOT EXISTS (SELECT 1 FROM public.custody_event e WHERE e.item_kind = 'ingestion_batch' AND e.item_id = NEW.id AND e.step = 'batch_sanitized') THEN
        RAISE EXCEPTION 'a batch is sampled and accepted only after its submission ended'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

CREATE TRIGGER batch_waits_for_its_submission BEFORE UPDATE ON content.ingestion_batch
    FOR EACH ROW WHEN (OLD.state = 'open') EXECUTE FUNCTION public.refuse_unfinished_submission();
ALTER TABLE content.ingestion_batch ENABLE ALWAYS TRIGGER batch_waits_for_its_submission;
