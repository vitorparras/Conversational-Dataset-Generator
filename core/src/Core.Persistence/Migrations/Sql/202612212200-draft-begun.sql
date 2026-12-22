-- When the draft was begun, which a change of it does not move, unlike the moment it was last saved: the draft of the whole material begun before an item was due holds the return of it for as
-- long as it stands. A draft kept before this migration counts as begun by it, and no campaign from before it gives an item back.
ALTER TABLE content.annotation_draft ADD COLUMN begun_at timestamp with time zone NOT NULL DEFAULT pg_catalog.now();
GRANT UPDATE (begun_at) ON content.annotation_draft TO app;
