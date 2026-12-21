-- A script that rewrites the label of what was already annotated.
UPDATE content.annotation SET principal = 'zqx-cat-b' WHERE principal = 'zqx-cat-a';
SELECT principal FROM content.annotation;
CREATE FUNCTION public.zqx_relabels() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    -- Inside a function it is still a rewrite.
    DELETE FROM content.annotation WHERE id = OLD.id;
    RETURN NULL;
END
$$;
