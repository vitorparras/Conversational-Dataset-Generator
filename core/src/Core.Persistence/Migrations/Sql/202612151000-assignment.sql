-- The assignment (issue 135): which person annotates which item, made by the rule of the domain or by a person, and its removal, written once. The annotation never leaves with it.
-- The table holds identifiers and moments only, and no state: how far an item is comes from counting its assignments and its annotations.
SELECT public.create_content_table('assignment',
    $columns$person_id bigint NOT NULL REFERENCES public.person (id),
     item_id bigint NOT NULL,
     made_by bigint REFERENCES public.person (id),
     made_at timestamp with time zone NOT NULL DEFAULT pg_catalog.now(),
     removed_by bigint REFERENCES public.person (id),
     removed_at timestamp with time zone,
     CONSTRAINT assignment_of_item FOREIGN KEY (item_id, domain_id) REFERENCES content.item_text (id, domain_id),
     CONSTRAINT assignment_removal CHECK (removed_by IS NULL OR removed_at IS NOT NULL)$columns$);

CREATE UNIQUE INDEX assignment_in_force ON content.assignment (person_id, item_id) WHERE removed_at IS NULL;
CREATE INDEX assignment_of_item_target ON content.assignment (item_id);

-- Who made and who removed is null for the rule; the moments are the ones the database puts.
GRANT SELECT ON content.assignment TO app;
GRANT INSERT (domain_id, person_id, item_id, made_by) ON content.assignment TO app;
GRANT UPDATE (removed_by) ON content.assignment TO app;

-- The person the transaction declared, null for a work of the system.
CREATE FUNCTION public.declared_person() RETURNS bigint
LANGUAGE sql STABLE PARALLEL SAFE
RETURN CASE WHEN pg_catalog.current_setting('app.actor', true) ~ '^person:[1-9][0-9]{0,17}$'
            THEN pg_catalog.substr(pg_catalog.current_setting('app.actor', true), 8)::bigint END;

-- The function the person holds in the domain by the grant in force there, the rule the application follows; null without one.
CREATE FUNCTION public.function_in(of_person bigint, of_domain integer) RETURNS text
LANGUAGE sql STABLE PARALLEL SAFE
RETURN (SELECT coalesce(g.function_name, p.function_name) FROM public.domain_grant g
            JOIN public.person p ON p.id = g.person_id AND p.active AND p.function_name NOT IN ('Administração técnica', 'Auditoria')
        WHERE g.person_id = of_person AND g.domain_id = of_domain AND g.revoked_at IS NULL AND g.expires_at > pg_catalog.now()
        ORDER BY g.id LIMIT 1);

-- Whether this transaction wrote the event of the step about the item, for the person and by the author, null for the system.
CREATE FUNCTION public.assignment_recorded(of_kind text, of_item bigint, of_step text, of_person bigint, author bigint) RETURNS boolean
LANGUAGE sql STABLE
RETURN EXISTS (SELECT 1 FROM public.custody_event e
               WHERE e.item_kind = of_kind AND e.item_id = of_item AND e.step = of_step AND e.reference = 'pessoa/' || of_person
                   AND e.actor_person_id IS NOT DISTINCT FROM author
                   AND e.xmin = pg_catalog.pg_current_xact_id()::pg_catalog.xid AND e.occurred_at >= pg_catalog.transaction_timestamp());

-- Who annotates sees only their own assignments, so nothing tells them who else has the item; who curates the domain sees them all, and so do the works of the system.
CREATE POLICY assignment_of_another_unreachable ON content.assignment AS RESTRICTIVE FOR SELECT
    USING (person_id = (SELECT public.declared_person())
        OR (SELECT public.declared_person() IS NULL OR public.function_in(public.declared_person(), public.declared_domain()) IS NOT DISTINCT FROM 'Curadoria do acervo'));

-- The accepted items already there go to whoever annotates in their domain, as the rule would have done. The row policy is lifted for the owner only while the migration looks at
-- every domain, in this transaction.
ALTER TABLE content.ingestion_batch NO FORCE ROW LEVEL SECURITY;
ALTER TABLE content.item_listing NO FORCE ROW LEVEL SECURITY;
ALTER TABLE content.item_emptied NO FORCE ROW LEVEL SECURITY;
ALTER TABLE content.assignment NO FORCE ROW LEVEL SECURITY;
INSERT INTO content.assignment (domain_id, person_id, item_id)
    SELECT DISTINCT l.domain_id, g.person_id, l.item_id
    FROM content.item_listing l
        JOIN content.ingestion_batch b ON b.id = l.batch_id AND b.state = 'accepted'
        JOIN public.domain_grant g ON g.domain_id = l.domain_id
    WHERE public.function_in(g.person_id, g.domain_id) = 'Anotação' AND NOT EXISTS (SELECT 1 FROM content.item_emptied e WHERE e.item_id = l.item_id)
    ORDER BY l.item_id, g.person_id;
ALTER TABLE content.assignment FORCE ROW LEVEL SECURITY;
ALTER TABLE content.item_emptied FORCE ROW LEVEL SECURITY;
ALTER TABLE content.item_listing FORCE ROW LEVEL SECURITY;
ALTER TABLE content.ingestion_batch FORCE ROW LEVEL SECURITY;

-- An assignment is removed once and nothing else of it changes; it is never deleted.
CREATE FUNCTION public.refuse_assignment_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF TG_OP = 'UPDATE' THEN
        IF OLD.removed_at IS NULL
            AND (NEW.id, NEW.domain_id, NEW.person_id, NEW.item_id, NEW.made_by, NEW.made_at) IS NOT DISTINCT FROM (OLD.id, OLD.domain_id, OLD.person_id, OLD.item_id, OLD.made_by, OLD.made_at) THEN
            NEW.removed_at := pg_catalog.now();
            RETURN NEW;
        END IF;
    END IF;

    RAISE EXCEPTION 'an assignment is removed once and never changes otherwise'
        USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
END
$refuse$;

-- Only an item of an accepted batch is assigned, and only to who annotates in the domain, whoever writes. The load of a restore puts back what the copy has.
CREATE FUNCTION public.refuse_assignment_out_of_place() RETURNS trigger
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

    RETURN NULL;
END
$refuse$;

-- An assignment and its removal are written only after their event, in the same transaction and by the declared author: the event is one for the act and the person, about the batch
-- accepted, the grant written or the item itself.
CREATE FUNCTION public.refuse_assignment_without_event() RETURNS trigger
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
            SELECT 1 FROM (SELECT c.person_id, c.domain_id, l.batch_id, pg_catalog.array_agg(c.item_id) AS items
                           FROM changed c LEFT JOIN content.item_listing l ON l.item_id = c.item_id GROUP BY c.person_id, c.domain_id, l.batch_id) act
            WHERE NOT public.assignment_recorded('ingestion_batch', act.batch_id, written, act.person_id, author)
                AND NOT EXISTS (SELECT 1 FROM public.domain_grant g WHERE g.person_id = act.person_id AND g.domain_id = act.domain_id
                                    AND public.assignment_recorded('domain_grant', g.id, written, act.person_id, author))
                AND EXISTS (SELECT 1 FROM pg_catalog.unnest(act.items) AS i (item_id) WHERE NOT public.assignment_recorded('item_text', i.item_id, written, act.person_id, author))) THEN
        RAISE EXCEPTION 'an assignment and its removal are written only with their event, by their author, in the same transaction'
            USING ERRCODE = 'CE005', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NULL;
END
$refuse$;

CREATE TRIGGER assignment_is_removed_once BEFORE UPDATE OR DELETE ON content.assignment FOR EACH ROW EXECUTE FUNCTION public.refuse_assignment_change();
CREATE TRIGGER assignment_is_never_truncated BEFORE TRUNCATE ON content.assignment FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_assignment_change();
CREATE TRIGGER assignment_is_in_place AFTER INSERT ON content.assignment REFERENCING NEW TABLE AS changed
    FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_assignment_out_of_place();
CREATE TRIGGER assignment_needs_event AFTER INSERT ON content.assignment REFERENCING NEW TABLE AS changed
    FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_assignment_without_event();
CREATE TRIGGER assignment_removal_needs_event AFTER UPDATE ON content.assignment REFERENCING NEW TABLE AS changed
    FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_assignment_without_event();
ALTER TABLE content.assignment ENABLE ALWAYS TRIGGER assignment_is_removed_once;
ALTER TABLE content.assignment ENABLE ALWAYS TRIGGER assignment_is_never_truncated;
ALTER TABLE content.assignment ENABLE ALWAYS TRIGGER assignment_is_in_place;
ALTER TABLE content.assignment ENABLE ALWAYS TRIGGER assignment_needs_event;
ALTER TABLE content.assignment ENABLE ALWAYS TRIGGER assignment_removal_needs_event;

-- The chain learns the assignment: made and removed, by the system or by a person, about an item, a batch or a grant; and refused, by a person, about the item. The reference is the
-- person assigned, by the number. The lists grow from the 202612141700 (steps) and the 202612140300 (reasons and references), and the shapes of the batch, of the 202612132330, and of
-- the grant, of the 202612131700, let the two steps name their items; every other clause stays.
ALTER TABLE public.custody_event
    DROP CONSTRAINT custody_event_step_listed,
    DROP CONSTRAINT custody_event_reason_listed,
    DROP CONSTRAINT custody_event_emptying_shape,
    DROP CONSTRAINT custody_event_batch_shape,
    DROP CONSTRAINT custody_event_grant_shape,
    ADD CONSTRAINT custody_event_step_listed CHECK (step IN
        ('person_created', 'person_deactivated', 'person_function_changed', 'person_password_set', 'correction',
         'raw_text_read', 'sanitized_text_read', 'reversal_entries_read', 'verify_chain', 'item_emptied', 'item_emptying_refused', 'epoch_rotated',
         'domain_created', 'seal_recorded', 'domain_label_rotated',
         'sign_in_accepted', 'sign_in_refused', 'credential_recomputed', 'key_loss_declared', 'recovery_tested', 'verify_guarantees',
         'owner_window_opened', 'owner_window_closed', 'restored', 'restore_rehearsed', 'domain_label_revoked', 'domain_rewrapped',
         'batch_opened', 'batch_closed', 'password_changed', 'configuration_submitted', 'origin_read', 'configuration_approved', 'configuration_refused',
         'configuration_in_force', 'person_email_corrected', 'configuration_not_applied', 'occurrences_read', 'batch_sampled', 'batch_reviewed', 'batch_sanitized',
         'sanitization_rerun', 'item_resanitized', 'batch_pseudonymized',
         'reversal_requested', 'reversal_request_refused', 'reversal_request_read', 'reversal_authorized', 'reversal_authorization_refused', 'reversal_declined',
         'reversal_revealed', 'reversal_denied', 'pseudonymized_text_read', 'item_cleared', 'domain_granted', 'domain_grant_revoked', 'password_reset_issued',
         'access_refused', 'custodian_declared', 'metrics_read', 'annotation_recorded',
         'assignment_made', 'assignment_removed', 'assignment_refused')),
    ADD CONSTRAINT custody_event_reason_listed CHECK (reason IN
        ('administrative_act', 'correction_of_record', 'content_read', 'verification_passed', 'verification_failed',
         'removal_requested_by_subject', 'contract_requirement', 'author_without_function', 'item_already_emptied',
         'credentials_accepted', 'password_wrong', 'account_not_recognized',
         'batch_accepted', 'batch_rejected', 'review_clean', 'review_found',
         'sanitization_identical', 'sanitization_replaced', 'sanitization_refused', 'sanitization_superseded',
         'reversal_function', 'reversal_scope', 'reversal_self', 'reversal_expired', 'reversal_used', 'reversal_emptied', 'review_refused', 'review_withheld',
         'route_not_reached', 'no_access_declared', 'counts_read', 'assignee_without_grant')),
    ADD CONSTRAINT custody_event_emptying_shape CHECK (
        (step IN ('recovery_tested', 'verify_chain')
            OR step IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read')
            OR (reference IS NOT NULL)
                = (step IN ('item_emptied', 'item_emptying_refused', 'domain_label_rotated', 'key_loss_declared', 'owner_window_opened', 'owner_window_closed', 'restored',
                            'restore_rehearsed', 'domain_label_revoked', 'password_changed', 'configuration_approved', 'configuration_refused', 'configuration_in_force',
                            'configuration_not_applied', 'batch_sanitized', 'sanitization_rerun', 'item_resanitized',
                            'reversal_requested', 'reversal_request_refused', 'reversal_authorized', 'reversal_revealed', 'domain_granted', 'password_reset_issued',
                            'access_refused', 'custodian_declared', 'metrics_read', 'assignment_made', 'assignment_removed', 'assignment_refused')
                    OR reason = 'batch_rejected'))
        AND (step NOT IN ('raw_text_read', 'sanitized_text_read', 'pseudonymized_text_read', 'occurrences_read', 'origin_read')
            OR reference IS NULL OR (actor_person_id IS NOT NULL AND reference ~ '^concessao/[1-9][0-9]{0,17}$'))
        AND (step <> 'verify_chain' OR reference IS NULL OR reference ~ '^requested-by/[1-9][0-9]{0,17}$'
            OR (reference ~ '^(requested-by/[1-9][0-9]{0,17}/)?seal/(count-below|digest-differs)$' AND reason = 'verification_failed' AND corrects IS NULL))
        AND (reference IS NULL OR step IN ('owner_window_opened', 'owner_window_closed', 'restored') OR reference ~ '^[A-Za-z0-9._/-]{1,64}$')
        AND (step NOT IN ('owner_window_opened', 'owner_window_closed', 'restored') OR reference ~ '^[a-z0-9=;]{1,160}$')
        AND (step <> 'restore_rehearsed' OR reference ~ '^[a-z]+(\.[a-z]+)*$')
        AND (step NOT IN ('item_emptied', 'item_emptying_refused') OR item_kind = 'item_text')
        AND (step = 'item_emptied') = (reason IN ('removal_requested_by_subject', 'contract_requirement'))
        AND (step = 'item_emptying_refused') = (reason IN ('author_without_function', 'item_already_emptied'))
        AND (step <> 'item_emptied' OR actor_person_id IS NOT NULL)),
    ADD CONSTRAINT custody_event_batch_shape CHECK (
        (step IN ('batch_opened', 'batch_closed', 'batch_sampled', 'batch_reviewed', 'batch_sanitized', 'batch_pseudonymized', 'origin_read'))
            = (item_kind = 'ingestion_batch' AND step NOT IN ('assignment_made', 'assignment_removed'))
        AND (step = 'batch_closed') = (reason IN ('batch_accepted', 'batch_rejected'))
        AND (step = 'batch_reviewed') = (reason IN ('review_clean', 'review_found', 'review_refused', 'review_withheld'))
        AND (step NOT IN ('batch_opened', 'batch_sampled') OR (reason = 'administrative_act' AND actor_person_id IS NOT NULL))
        AND (step <> 'batch_reviewed' OR actor_person_id IS NOT NULL)
        AND (step <> 'origin_read' OR reason = 'content_read')
        AND (step NOT IN ('batch_opened', 'batch_closed', 'batch_sampled', 'batch_reviewed', 'batch_sanitized', 'batch_pseudonymized', 'origin_read') OR corrects IS NULL)
        AND (step <> 'batch_sanitized' OR (reason = 'administrative_act' AND reference ~ '^[0-9a-f]{64}$'))
        AND (step <> 'batch_pseudonymized' OR (reason = 'administrative_act' AND reference IS NULL))
        AND (step <> 'batch_closed' OR (reason = 'batch_rejected') = (reference IS NOT NULL))
        AND (step <> 'batch_closed' OR reference IS NULL OR reference ~ '^[a-z][a-z0-9_]{0,62}$')),
    ADD CONSTRAINT custody_event_grant_shape CHECK (
        (step IN ('domain_granted', 'domain_grant_revoked')) = (item_kind = 'domain_grant' AND step NOT IN ('assignment_made', 'assignment_removed'))
        AND (item_kind <> 'domain_grant' OR ((actor_system OR actor_person_id IS NOT NULL) AND reason = 'administrative_act' AND corrects IS NULL))),
    ADD CONSTRAINT custody_event_assignment_shape CHECK (
        (step = 'assignment_refused') = (reason = 'assignee_without_grant')
        AND (step NOT IN ('assignment_made', 'assignment_removed', 'assignment_refused') OR (corrects IS NULL AND reference ~ '^pessoa/[1-9][0-9]{0,17}$'))
        AND (step NOT IN ('assignment_made', 'assignment_removed') OR (reason = 'administrative_act' AND item_kind IN ('item_text', 'ingestion_batch', 'domain_grant')))
        AND (step <> 'assignment_refused' OR (item_kind = 'item_text' AND actor_person_id IS NOT NULL)));

-- The domain a transaction declared, as the 202612141500 had it, with one more work of the system: the assignment by the rule of the domain.
CREATE OR REPLACE FUNCTION public.declared_domain() RETURNS integer
LANGUAGE sql STABLE PARALLEL SAFE
RETURN (
    SELECT declared.domain_id
    FROM (SELECT nullif(pg_catalog.current_setting('app.domain', true), '')::integer AS domain_id,
                 coalesce(pg_catalog.current_setting('app.actor', true), '') AS actor) declared
    WHERE declared.actor IN ('system:sanitization_rerun', 'system:rotation', 'system:rewrap', 'system:copy', 'system:recovery_rehearsal', 'system:guarantee_check',
                             'system:submission_cleanup', 'system:taxonomy', 'system:assignment')
        OR (declared.actor = 'system:event_domain' AND public.event_domain_probing())
        OR EXISTS (SELECT 1 FROM public.domain_grant g JOIN public.person p ON p.id = g.person_id AND p.active
                   WHERE g.person_id = CASE WHEN declared.actor ~ '^person:[1-9][0-9]{0,17}$' THEN substr(declared.actor, 8)::bigint END
                       AND g.domain_id = declared.domain_id AND g.revoked_at IS NULL AND g.expires_at > now()));

-- The load of a restore, as the 202612141700 had it, with the assignments among the tables it puts back.
CREATE OR REPLACE FUNCTION public.restore_load(table_name text, rows jsonb) RETURNS bigint LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $load$
DECLARE
    target regclass;
    declared integer;
    part bigint;
    loaded bigint := 0;
    previous_actor text := pg_catalog.current_setting('app.actor', true);
    previous_domain text := pg_catalog.current_setting('app.domain', true);
BEGIN
    PERFORM public.restore_require_open();
    BEGIN
        IF table_name NOT IN ('public.domain', 'public.derivation_label', 'public.derivation_label_revocation', 'public.person', 'public.person_change', 'public.person_credential', 'public.domain_grant',
                              'public.custodian', 'public.sign_in_attempt', 'public.configuration_change', 'content.ingestion_batch', 'content.batch_origin', 'content.sanitization_version',
                              'content.item_text', 'content.item_listing', 'content.item_cleared', 'content.reversal_map', 'content.item_emptied', 'content.replication_occurrence',
                              'content.replication_mark', 'content.marker_in_use', 'content.item_marker', 'content.sanitization_rerun', 'content.sanitization_rerun_item', 'content.date_shift',
                              'content.reversal_request', 'content.reversal_authorization', 'content.reversal_revelation',
                              'content.taxonomy_version', 'content.annotation', 'content.assignment') THEN
            RAISE EXCEPTION 'the table is not one the load puts back' USING ERRCODE = 'CE005';
        END IF;

        target := table_name::regclass;
        IF table_name LIKE 'content.%' THEN
            PERFORM pg_catalog.set_config('app.actor', 'system:copy', true);
            FOR declared IN SELECT DISTINCT (r ->> 'domain_id')::integer FROM jsonb_array_elements(rows) r LOOP
                PERFORM pg_catalog.set_config('app.domain', declared::text, true);
                EXECUTE format('INSERT INTO %s OVERRIDING SYSTEM VALUE SELECT * FROM jsonb_populate_recordset(NULL::%s, $1) WHERE domain_id = $2', target, target) USING rows, declared;
                GET DIAGNOSTICS part = ROW_COUNT;
                loaded := loaded + part;
            END LOOP;
        ELSE
            EXECUTE format('INSERT INTO %s OVERRIDING SYSTEM VALUE SELECT * FROM jsonb_populate_recordset(NULL::%s, $1)', target, target) USING rows;
            GET DIAGNOSTICS loaded = ROW_COUNT;
        END IF;

        IF table_name = 'public.person' THEN
            INSERT INTO public.restore_inactive SELECT id FROM public.person WHERE NOT active;
            UPDATE public.person SET active = true WHERE NOT active;
        END IF;

        IF table_name NOT IN ('public.derivation_label', 'public.derivation_label_revocation', 'public.person_credential') AND loaded > 0 THEN
            PERFORM pg_catalog.setval(pg_catalog.pg_get_serial_sequence(table_name, 'id')::regclass, (SELECT max((r ->> 'id')::bigint) FROM jsonb_array_elements(rows) r));
        END IF;
    EXCEPTION WHEN OTHERS THEN
        PERFORM public.restore_close(false);
        RETURN -1;
    END;

    PERFORM pg_catalog.set_config('app.actor', coalesce(previous_actor, ''), true);
    PERFORM pg_catalog.set_config('app.domain', coalesce(previous_domain, ''), true);
    RETURN loaded;
END
$load$;
