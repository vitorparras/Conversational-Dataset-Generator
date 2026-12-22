-- Which counts of a campaign the progress told, with the state of the campaign then, and before that the last time: the decided, the waiting, the read twice, the items and the counts told, five whole
-- numbers for each. Kept, so that what is told does not change between two publications, and so that a measurement knows what it sits beside. A row of a batch, or of before, has none.
ALTER TABLE content.published_count ADD COLUMN told integer[]
    CONSTRAINT published_count_told CHECK (pg_catalog.cardinality(told) IN (5, 10) AND 0 <= ALL (told) AND pg_catalog.array_position(told, NULL) IS NULL);
GRANT INSERT (told), UPDATE (told) ON content.published_count TO app;

-- How many of the items measured diverged, then the state of the campaign when it was measured, then what the progress was telling, in the same five numbers. A measurement of before has none.
ALTER TABLE content.measurement ADD COLUMN beside integer[]
    CONSTRAINT measurement_beside CHECK (pg_catalog.cardinality(beside) IN (6, 11, 16) AND 0 <= ALL (beside) AND pg_catalog.array_position(beside, NULL) IS NULL);
GRANT INSERT (beside) ON content.measurement TO app;

-- As the 202612221000 had it, save that the moment is of the counts: saying what was told of the same ones does not move it.
CREATE OR REPLACE FUNCTION public.stamp_published_count() RETURNS trigger
LANGUAGE plpgsql
AS $stamp$
BEGIN
    -- A restore puts the moment back as it was copied.
    IF NOT public.restore_window_is_open() THEN
        NEW.published_at := CASE WHEN TG_OP = 'UPDATE' AND NEW.parts = OLD.parts THEN OLD.published_at ELSE pg_catalog.clock_timestamp() END;
    END IF;

    RETURN NEW;
END
$stamp$;
