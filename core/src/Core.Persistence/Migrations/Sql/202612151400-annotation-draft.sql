-- The draft of an annotation: what a person marked on an item and has not recorded yet, one for each person and item, replaced at each change. It is no annotation: it has no event in
-- the chain, no version, and no place in any count nor in the copy of the data. Identifiers of a closed form only, never free text: the table holds no word of the material.
SELECT public.create_content_table('annotation_draft',
    $columns$person_id bigint NOT NULL REFERENCES public.person (id),
     item_id bigint NOT NULL,
     undecided boolean NOT NULL,
     undecided_reason text,
     categories text,
     principal text,
     principal_tied boolean NOT NULL,
     axis_values text,
     saved_at timestamp with time zone NOT NULL DEFAULT pg_catalog.now(),
     CONSTRAINT annotation_draft_one_for_each UNIQUE (item_id, person_id),
     CONSTRAINT annotation_draft_of_item FOREIGN KEY (item_id, domain_id) REFERENCES content.item_text (id, domain_id),
     CONSTRAINT annotation_draft_reason_form CHECK (undecided_reason ~ '^[a-z0-9][a-z0-9._-]{0,63}$'),
     CONSTRAINT annotation_draft_categories_form CHECK (categories ~ '^[a-z0-9][a-z0-9._-]{0,63}(\n[a-z0-9][a-z0-9._-]{0,63})*$'),
     CONSTRAINT annotation_draft_principal_form CHECK (principal IS NULL OR (principal ~ '^[a-z0-9][a-z0-9._-]{0,63}$' AND NOT principal_tied)),
     CONSTRAINT annotation_draft_axis_values_form CHECK (axis_values ~ '^[a-z0-9][a-z0-9._-]{0,63}/[a-z0-9][a-z0-9._-]{0,63}(\n[a-z0-9][a-z0-9._-]{0,63}/[a-z0-9][a-z0-9._-]{0,63})*$')$columns$);

GRANT SELECT, DELETE ON content.annotation_draft TO app;
GRANT INSERT (domain_id, person_id, item_id, undecided, undecided_reason, categories, principal, principal_tied, axis_values) ON content.annotation_draft TO app;
GRANT UPDATE (undecided, undecided_reason, categories, principal, principal_tied, axis_values, saved_at) ON content.annotation_draft TO app;

-- Only who marked reaches the draft: not another who annotates, nor who curates, nor a work of the system other than the discard, which writes none.
CREATE POLICY annotation_draft_of_another_unreachable ON content.annotation_draft AS RESTRICTIVE
    USING (person_id = (SELECT public.declared_person()) OR (SELECT pg_catalog.current_setting('app.actor', true)) = 'system:draft_discard')
    WITH CHECK (person_id = (SELECT public.declared_person()));

-- What was recorded is no longer a draft: the annotation of the item takes the draft of its author with it, in the same transaction.
CREATE FUNCTION public.remove_recorded_draft() RETURNS trigger
LANGUAGE plpgsql
AS $remove$
BEGIN
    DELETE FROM content.annotation_draft d WHERE d.person_id = NEW.author_id AND d.item_id = NEW.item_id;
    RETURN NULL;
END
$remove$;

CREATE TRIGGER annotation_removes_its_draft AFTER INSERT ON content.annotation FOR EACH ROW WHEN (NEW.target_kind = 'item') EXECUTE FUNCTION public.remove_recorded_draft();

-- The domain a transaction declared, as the 202612151000 had it, with one more work of the system: the discard of the drafts past their term.
CREATE OR REPLACE FUNCTION public.declared_domain() RETURNS integer
LANGUAGE sql STABLE PARALLEL SAFE
RETURN (
    SELECT declared.domain_id
    FROM (SELECT nullif(pg_catalog.current_setting('app.domain', true), '')::integer AS domain_id,
                 coalesce(pg_catalog.current_setting('app.actor', true), '') AS actor) declared
    WHERE declared.actor IN ('system:sanitization_rerun', 'system:rotation', 'system:rewrap', 'system:copy', 'system:recovery_rehearsal', 'system:guarantee_check',
                             'system:submission_cleanup', 'system:taxonomy', 'system:assignment', 'system:draft_discard')
        OR (declared.actor = 'system:event_domain' AND public.event_domain_probing())
        OR EXISTS (SELECT 1 FROM public.domain_grant g JOIN public.person p ON p.id = g.person_id AND p.active
                   WHERE g.person_id = CASE WHEN declared.actor ~ '^person:[1-9][0-9]{0,17}$' THEN substr(declared.actor, 8)::bigint END
                       AND g.domain_id = declared.domain_id AND g.revoked_at IS NULL AND g.expires_at > now()));
