-- Who arbitrates reads the two readings of a divergence without knowing whose they are, and the database is what holds it: the arbitration loses the direct reading of the annotations and
-- gets one function, which answers the two readings of one divergence with no author, no moment and no number of an annotation.

-- Whether the person of the session reaches the annotation: a person reaches only what they wrote. Any actor that is not a person is a work of the system or the probe of the owner, the only
-- others the domain policy gives a domain to.
CREATE OR REPLACE FUNCTION public.annotation_reachable(author bigint, of_item bigint, of_batch bigint, of_domain integer) RETURNS boolean
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog
AS $reach$
DECLARE
    declared text := coalesce(pg_catalog.current_setting('app.actor', true), '');
BEGIN
    RETURN declared !~ '^person:[1-9][0-9]{0,17}$' OR author = pg_catalog.substr(declared, 8)::bigint;
END
$reach$;

-- Whether the reading with the lower number is shown first. The order comes from the seed of the campaign, so that it is the same at every visit and tells nothing of who read first.
CREATE FUNCTION public.divergence_lower_first(of_divergence bigint) RETURNS boolean
LANGUAGE sql STABLE
RETURN (
    SELECT pg_catalog.get_byte(pg_catalog.sha256(pg_catalog.convert_to(c.seed || ':arbitration:' || d.id::text, 'UTF8')), 0) % 2 = 0
    FROM content.divergence d JOIN content.campaign c ON c.id = d.campaign_id
    WHERE d.id = of_divergence);

REVOKE ALL ON FUNCTION public.divergence_lower_first(bigint) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.divergence_lower_first(bigint) TO app;

-- The two readings of a divergence still open, by the place each is shown in, with the spans that support each. No row to who does not arbitrate in the domain declared, to who annotated
-- the item, of an item that lost its text or of a divergence resolved. It reads past the policy of the annotations by the probe of the owner, and gives back the actor it was declared with.
CREATE FUNCTION public.arbitration_readings(of_divergence bigint)
RETURNS TABLE (place integer, outcome text, undecided_reason text, categories text, principal text, principal_derived boolean, axis_values text, support_whole boolean,
    support_starts integer[], support_ends integer[], support_stale boolean[])
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog
AS $readings$
DECLARE
    declared text := pg_catalog.current_setting('app.actor', true);
    person bigint := public.declared_person();
    of_domain integer := public.declared_domain();
BEGIN
    IF person IS NULL OR of_domain IS NULL OR public.function_in(person, of_domain) IS DISTINCT FROM 'Arbitragem' THEN
        RETURN;
    END IF;

    PERFORM pg_catalog.set_config('app.event_domain_probe', t.token::text, true) FROM public.event_domain_probe t;
    PERFORM pg_catalog.set_config('app.actor', 'system:event_domain', true);
    RETURN QUERY
        SELECT CASE WHEN (n.id = d.first_annotation_id) = public.divergence_lower_first(d.id) THEN 1 ELSE 2 END,
            n.outcome, n.undecided_reason, n.categories, n.principal, n.principal_derived, n.axis_values, n.support_whole,
            ARRAY(SELECT s.span_start FROM content.annotation_support s WHERE s.annotation_id = n.id ORDER BY s.span_start, s.span_end),
            ARRAY(SELECT s.span_end FROM content.annotation_support s WHERE s.annotation_id = n.id ORDER BY s.span_start, s.span_end),
            ARRAY(SELECT s.stale_at IS NOT NULL FROM content.annotation_support s WHERE s.annotation_id = n.id ORDER BY s.span_start, s.span_end)
        FROM content.divergence d JOIN content.annotation n ON n.id IN (d.first_annotation_id, d.second_annotation_id)
        WHERE d.id = of_divergence AND d.domain_id = of_domain
            AND NOT EXISTS (SELECT 1 FROM content.resolution r WHERE r.divergence_id = d.id)
            AND NOT EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = d.item_id)
            AND NOT EXISTS (SELECT 1 FROM content.annotation o WHERE o.item_id = d.item_id AND o.author_id = person)
        ORDER BY 1;
    PERFORM pg_catalog.set_config('app.event_domain_probe', '', true);
    PERFORM pg_catalog.set_config('app.actor', declared, true);
END
$readings$;

REVOKE ALL ON FUNCTION public.arbitration_readings(bigint) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.arbitration_readings(bigint) TO app;

-- The resolution as the 202612211400 had it, refused also of an item that lost its text and by who annotated anything of the item, and not only one of the two readings.
CREATE OR REPLACE FUNCTION public.refuse_resolution_by_an_author() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
DECLARE
    declared text := pg_catalog.current_setting('app.actor', true);
    held record;
BEGIN
    -- A row of a domain other than the declared one, or with none declared, is the row policy's to refuse, with its own refusal.
    IF public.restore_window_is_open() OR public.declared_domain() IS NULL OR NEW.domain_id IS DISTINCT FROM public.declared_domain() THEN
        RETURN NEW;
    END IF;

    IF NEW.arbitrated_by IS DISTINCT FROM public.declared_person() OR public.function_in(NEW.arbitrated_by, NEW.domain_id) IS DISTINCT FROM 'Arbitragem' THEN
        RAISE EXCEPTION 'a divergence is resolved by who arbitrates in the domain, in their own name'
            USING ERRCODE = 'CE007', CONSTRAINT = 'resolution_by_the_arbitration', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    PERFORM pg_catalog.set_config('app.actor', 'system:assignment', true);
    SELECT ARRAY[f.id, s.id] AS readings, ARRAY(SELECT n.author_id FROM content.annotation n WHERE n.item_id = d.item_id) AS authors, v.undecided_reasons AS reasons,
        EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = d.item_id) AS emptied INTO held
    FROM content.divergence d
        JOIN content.annotation f ON f.id = d.first_annotation_id
        JOIN content.annotation s ON s.id = d.second_annotation_id
        JOIN content.campaign c ON c.id = d.campaign_id
        JOIN content.taxonomy_version v ON v.domain_id = c.domain_id AND v.version = c.taxonomy_version
    WHERE d.id = NEW.divergence_id;
    PERFORM pg_catalog.set_config('app.actor', declared, true);
    IF held.readings IS NULL THEN
        -- The key to the divergence refuses it, with its own refusal.
        RETURN NEW;
    END IF;

    IF held.emptied THEN
        RAISE EXCEPTION 'a divergence of an item that lost its text is not resolved any more'
            USING ERRCODE = 'CE007', CONSTRAINT = 'resolution_of_item_with_text', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF NEW.arbitrated_by = ANY (held.authors) THEN
        RAISE EXCEPTION 'a divergence is resolved by a person who annotated nothing of its item'
            USING ERRCODE = 'CE007', CONSTRAINT = 'resolution_not_by_an_author', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF NEW.chosen_annotation_id IS NOT NULL
        AND NOT (NEW.chosen_annotation_id = ANY (held.readings) AND NEW.refused_annotation_id = ANY (held.readings) AND NEW.chosen_annotation_id <> NEW.refused_annotation_id) THEN
        RAISE EXCEPTION 'a resolution chooses one of the two readings of its divergence and refuses the other'
            USING ERRCODE = 'CE007', CONSTRAINT = 'resolution_of_the_two_readings', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    IF NEW.undecided_reason IS NOT NULL AND NOT NEW.undecided_reason = ANY (pg_catalog.string_to_array(held.reasons, E'\n')) THEN
        RAISE EXCEPTION 'the reason for not deciding is not one of the version of the taxonomy'
            USING ERRCODE = 'CE007', CONSTRAINT = 'resolution_reason_of_the_version', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;
