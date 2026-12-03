-- The motive of a refusal of the review holds only with the finding of that refusal: a batch rejected for personal data, or without a review, says neither that an item had no pseudonymized
-- text nor that one was withheld. Not valid, since a batch already closed never changes: the rows there are not read, and every row written from now on is held.
ALTER TABLE content.ingestion_batch
    ADD CONSTRAINT ingestion_batch_refusal_motive CHECK (
        (motive IS DISTINCT FROM 'sample_item_not_pseudonymized' OR review_finding IS NOT DISTINCT FROM 'sem_pseudonimizado')
        AND (motive IS DISTINCT FROM 'sample_item_withheld' OR review_finding IS NOT DISTINCT FROM 'item_retido')) NOT VALID;
