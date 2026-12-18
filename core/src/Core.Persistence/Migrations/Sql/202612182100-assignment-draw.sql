-- The draw of a campaign: who annotates what, in which order and under which code, refused or kept whole with the opening. The assignment becomes one of a campaign, with its place in the
-- order of the person and the seed that says so; the rule that gave every accepted item to everyone ends, and so do the assignments it made.

-- How many items the pairs could come from, the ones at least two people of the campaign had not read. Nothing was drawn in the campaigns opened before.
ALTER TABLE content.campaign ADD COLUMN pairable integer NOT NULL DEFAULT 0, ADD CONSTRAINT campaign_pairable CHECK (pairable >= 0);
ALTER TABLE content.campaign ALTER COLUMN pairable DROP DEFAULT;
GRANT INSERT (pairable) ON content.campaign TO app;

-- The code a person goes by in the campaign, drawn and fixed with it: nothing of the person is in it. The people of the campaigns opened before get theirs here. The row policy is lifted for
-- the owner only while the migration looks at every domain, in this transaction.
ALTER TABLE content.campaign_person ADD COLUMN label text;
ALTER TABLE content.campaign_person NO FORCE ROW LEVEL SECURITY;
ALTER TABLE content.campaign_person DISABLE TRIGGER campaign_person_never_changes;
WITH drawn AS MATERIALIZED (SELECT p.id, pg_catalog.uuid_send(pg_catalog.gen_random_uuid()) AS random FROM content.campaign_person p),
     code AS (SELECT d.id, pg_catalog.string_agg(pg_catalog.substr('ABCDEFGHJKLMNPQRSTUVWXYZ23456789', (pg_catalog.get_byte(d.random, n.place) & 31) + 1, 1), '' ORDER BY n.place) AS letters
              FROM drawn d CROSS JOIN pg_catalog.generate_series(0, 5) AS n (place) GROUP BY d.id)
UPDATE content.campaign_person p SET label = pg_catalog.left(c.letters, 3) || '-' || pg_catalog.right(c.letters, 3) FROM code c WHERE c.id = p.id;
ALTER TABLE content.campaign_person ENABLE ALWAYS TRIGGER campaign_person_never_changes;
ALTER TABLE content.campaign_person FORCE ROW LEVEL SECURITY;
ALTER TABLE content.campaign_person
    ALTER COLUMN label SET NOT NULL,
    ADD CONSTRAINT campaign_person_label_form CHECK (label ~ '^[A-HJ-NP-Z2-9]{3}-[A-HJ-NP-Z2-9]{3}$'),
    ADD CONSTRAINT campaign_person_label_once UNIQUE (campaign_id, label);
GRANT INSERT (label) ON content.campaign_person TO app;

-- The assignments of the old rule end here, by no person; the event that each removal needs is the one of an act, and this is none.
ALTER TABLE content.assignment NO FORCE ROW LEVEL SECURITY;
ALTER TABLE content.assignment DISABLE TRIGGER assignment_removal_needs_event;
UPDATE content.assignment SET removed_by = NULL WHERE removed_at IS NULL;
ALTER TABLE content.assignment ENABLE ALWAYS TRIGGER assignment_removal_needs_event;
ALTER TABLE content.assignment FORCE ROW LEVEL SECURITY;

-- From now on an assignment is of a person and an item of its campaign. The passage tells the first reading from the one that goes back to the same person.
ALTER TABLE content.assignment
    ADD COLUMN campaign_id bigint,
    ADD COLUMN position integer,
    ADD COLUMN passage integer,
    ADD COLUMN seed text,
    ADD CONSTRAINT assignment_of_campaign FOREIGN KEY (campaign_id, domain_id) REFERENCES content.campaign (id, domain_id),
    ADD CONSTRAINT assignment_of_campaign_person FOREIGN KEY (campaign_id, person_id) REFERENCES content.campaign_person (campaign_id, person_id),
    ADD CONSTRAINT assignment_of_campaign_item FOREIGN KEY (campaign_id, item_id) REFERENCES content.campaign_item (campaign_id, item_id),
    ADD CONSTRAINT assignment_drawn CHECK (
        pg_catalog.num_nulls(campaign_id, position, passage, seed) = 0 OR (pg_catalog.num_nulls(campaign_id, position, passage, seed) = 4 AND removed_at IS NOT NULL)),
    ADD CONSTRAINT assignment_position CHECK (position > 0),
    ADD CONSTRAINT assignment_passage CHECK (passage IN (1, 2)),
    ADD CONSTRAINT assignment_seed_form CHECK (seed ~ '^[0-9a-f]{64}$');
DROP INDEX content.assignment_in_force;
CREATE UNIQUE INDEX assignment_in_force ON content.assignment (campaign_id, person_id, item_id, passage) WHERE removed_at IS NULL;
CREATE INDEX assignment_of_person ON content.assignment (person_id, campaign_id, position) WHERE removed_at IS NULL;
GRANT INSERT (campaign_id, position, passage, seed) ON content.assignment TO app;

-- As the 202612151000 had it, over every column there is.
CREATE OR REPLACE FUNCTION public.refuse_assignment_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF TG_OP = 'UPDATE' THEN
        IF OLD.removed_at IS NULL AND NEW.removed_at IS NULL AND pg_catalog.to_jsonb(NEW) - 'removed_by' = pg_catalog.to_jsonb(OLD) - 'removed_by' THEN
            NEW.removed_at := pg_catalog.now();
            RETURN NEW;
        END IF;
    END IF;

    RAISE EXCEPTION 'an assignment is removed once and never changes otherwise'
        USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
END
$refuse$;

-- As the 202612151000 had it, and only while the campaign is open.
CREATE OR REPLACE FUNCTION public.refuse_assignment_out_of_place() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF public.restore_window_is_open() THEN
        RETURN NULL;
    END IF;

    IF EXISTS (SELECT 1 FROM (SELECT DISTINCT person_id, domain_id FROM changed) c WHERE public.function_in(c.person_id, c.domain_id) IS DISTINCT FROM 'Anotação') THEN
        RAISE EXCEPTION 'an item is assigned only to who annotates in its domain'
            USING ERRCODE = 'CE007', CONSTRAINT = 'assignment_to_who_annotates', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF EXISTS (SELECT 1 FROM changed c WHERE NOT EXISTS (
        SELECT 1 FROM content.item_listing l JOIN content.ingestion_batch b ON b.id = l.batch_id AND b.state = 'accepted' WHERE l.item_id = c.item_id)) THEN
        RAISE EXCEPTION 'only an item of an accepted batch is assigned'
            USING ERRCODE = 'CE007', CONSTRAINT = 'assignment_of_accepted_item', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF EXISTS (SELECT 1 FROM (SELECT DISTINCT campaign_id FROM changed) c WHERE NOT EXISTS (SELECT 1 FROM content.campaign o WHERE o.id = c.campaign_id AND o.closed_at IS NULL)) THEN
        RAISE EXCEPTION 'an item is assigned only while its campaign is open'
            USING ERRCODE = 'CE007', CONSTRAINT = 'assignment_of_open_campaign', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NULL;
END
$refuse$;

-- As the 202612151000 had it, with the event of the draw, which is about the campaign.
CREATE OR REPLACE FUNCTION public.refuse_assignment_without_event() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
DECLARE
    written text := CASE TG_OP WHEN 'INSERT' THEN 'assignment_made' ELSE 'assignment_removed' END;
    author bigint := public.declared_person();
BEGIN
    IF public.restore_window_is_open() THEN
        RETURN NULL;
    END IF;

    IF EXISTS (SELECT 1 FROM changed c WHERE (CASE TG_OP WHEN 'INSERT' THEN c.made_by ELSE c.removed_by END) IS DISTINCT FROM author)
        OR EXISTS (
            SELECT 1 FROM (SELECT c.person_id, c.domain_id, c.campaign_id, l.batch_id, pg_catalog.array_agg(c.item_id) AS items
                           FROM changed c LEFT JOIN content.item_listing l ON l.item_id = c.item_id GROUP BY c.person_id, c.domain_id, c.campaign_id, l.batch_id) act
            WHERE NOT public.assignment_recorded('campaign', act.campaign_id, written, act.person_id, author)
                AND NOT public.assignment_recorded('ingestion_batch', act.batch_id, written, act.person_id, author)
                AND NOT EXISTS (SELECT 1 FROM public.domain_grant g WHERE g.person_id = act.person_id AND g.domain_id = act.domain_id
                                    AND public.assignment_recorded('domain_grant', g.id, written, act.person_id, author))
                AND EXISTS (SELECT 1 FROM pg_catalog.unnest(act.items) AS i (item_id) WHERE NOT public.assignment_recorded('item_text', i.item_id, written, act.person_id, author))) THEN
        RAISE EXCEPTION 'an assignment and its removal are written only with their event, by their author, in the same transaction'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NULL;
END
$refuse$;

-- A correction stays in the campaign of what it corrects, so that a trial or a campaign that ended is never rewritten by the one open.
CREATE FUNCTION public.refuse_correction_of_another_campaign() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF NEW.corrects IS NOT NULL AND NOT public.restore_window_is_open()
        AND EXISTS (SELECT 1 FROM content.annotation a WHERE a.id = NEW.corrects AND a.campaign_id IS DISTINCT FROM NEW.campaign_id) THEN
        RAISE EXCEPTION 'a correction stays in the campaign of the annotation it corrects'
            USING ERRCODE = 'CE007', CONSTRAINT = 'annotation_correction_in_its_campaign', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

CREATE TRIGGER annotation_correction_is_of_its_campaign BEFORE INSERT ON content.annotation FOR EACH ROW EXECUTE FUNCTION public.refuse_correction_of_another_campaign();
ALTER TABLE content.annotation ENABLE ALWAYS TRIGGER annotation_correction_is_of_its_campaign;

-- The chain tells the draw: one event per person, about the campaign, with the person in the reference as in every assignment. The opening and the closing keep the shape they had.
ALTER TABLE public.custody_event
    DROP CONSTRAINT custody_event_assignment_shape,
    DROP CONSTRAINT custody_event_campaign_shape,
    ADD CONSTRAINT custody_event_assignment_shape CHECK (
        (step = 'assignment_refused') = (reason = 'assignee_without_grant')
        AND (step NOT IN ('assignment_made', 'assignment_removed', 'assignment_refused') OR (corrects IS NULL AND reference ~ '^pessoa/[1-9][0-9]{0,17}$'))
        AND (step NOT IN ('assignment_made', 'assignment_removed') OR (reason = 'administrative_act' AND item_kind IN ('item_text', 'ingestion_batch', 'domain_grant', 'campaign')))
        AND (step <> 'assignment_refused' OR (item_kind = 'item_text' AND actor_person_id IS NOT NULL))),
    ADD CONSTRAINT custody_event_campaign_shape CHECK (
        (step NOT IN ('campaign_opened', 'campaign_closed') OR item_kind = 'campaign')
        AND (item_kind <> 'campaign' OR (step IN ('campaign_opened', 'campaign_closed', 'assignment_made') AND reason = 'administrative_act' AND actor_person_id IS NOT NULL
            AND corrects IS NULL AND (reference IS NULL) = (step <> 'assignment_made'))));
