-- A batch is accepted only after the review marked every place of its sample and every item of it has the pseudonymized text (issue 946). The review that found nothing and the
-- acceptance apart let a batch whose sample had an item without the text, or places never marked, be accepted; the acceptance now asks both of the database, and an item emptied since
-- the draw is no text to show and does not hold it back (202611261604). The acceptance asks it of the domain the session declared, as every path of the product does.

-- No path of the product leaves a batch reviewed with nothing found and open: the approval reviews and accepts in one transaction. One written otherwise would be held open with no path
-- out, so it stops the step, which tells how many and which, nothing of their content. The row policy is lifted for the owner only while the step looks at every domain, in this
-- transaction.
ALTER TABLE content.ingestion_batch NO FORCE ROW LEVEL SECURITY;
DO $stuck$
DECLARE
    held bigint[];
BEGIN
    SELECT pg_catalog.array_agg(b.id ORDER BY b.id) INTO held FROM content.ingestion_batch b WHERE b.state = 'open' AND b.reviewed_by IS NOT NULL;
    IF held IS NOT NULL THEN
        RAISE EXCEPTION '% batches reviewed with nothing found and not accepted, which the acceptance guarded by this step would hold open with no path out: %',
            pg_catalog.cardinality(held), pg_catalog.array_to_string(held, ', ');
    END IF;
END
$stuck$;
ALTER TABLE content.ingestion_batch FORCE ROW LEVEL SECURITY;

-- The function of the 0058 with everything it refused still refused, and the acceptance guarded by the marks and the text of the sample.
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

    IF (sampling AND NOT public.batch_event_of_this_transaction(NEW.id, 'batch_sampled', 'administrative_act', NULL))
        OR (reviewing AND NOT public.batch_event_by(NEW.id, 'batch_reviewed', CASE WHEN NEW.review_finding IS NULL THEN 'review_clean' ELSE 'review_found' END, NEW.reviewed_by))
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
