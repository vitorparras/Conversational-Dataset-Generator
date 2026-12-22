-- How many items read more than once the progress was telling when the measurement was kept, none when it told no such count: the two screens together would give back the difference, and the progress
-- replaces its count later. A measurement kept before this migration has none, since nothing kept what the progress had told.
ALTER TABLE content.measurement ADD COLUMN read_twice integer CONSTRAINT measurement_read_twice CHECK (read_twice >= 0);
GRANT INSERT (read_twice) ON content.measurement TO app;
