-- Nobody decides their own report, and who approved an export reports what the audit found in the text of an item, at that place alone.
-- A report already there stays as it is: open, it waits for someone other than who made it. No table, column or event changes.
CREATE OR REPLACE FUNCTION public.refuse_report_of_another() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    -- A row of a domain other than the declared one, or with none declared, is the row policy's to refuse, with its own refusal.
    IF public.restore_window_is_open() OR public.declared_domain() IS NULL OR NEW.domain_id IS DISTINCT FROM public.declared_domain() THEN
        RETURN NEW;
    END IF;

    IF NEW.state <> 'open' OR NEW.reported_by IS DISTINCT FROM public.declared_person()
        OR (public.function_in(NEW.reported_by, NEW.domain_id) IS DISTINCT FROM 'Anotação'
            AND NOT (public.function_in(NEW.reported_by, NEW.domain_id) IS NOT DISTINCT FROM 'Curadoria do acervo'
                AND EXISTS (
                    SELECT 1 FROM content.export_finding f JOIN content.export_decision d ON d.request_id = f.request_id
                    WHERE f.file = 'itens.jsonl' AND f.item_id = NEW.item_id AND f.span_start = NEW.span_start AND f.span_end = NEW.span_end
                        AND d.decided_by = NEW.reported_by AND public.export_approval_holds(f.request_id)))) THEN
        RAISE EXCEPTION 'a report is made by who annotates in the domain, or by who approved the export it was found in, in their own name, and is born open'
            USING ERRCODE = 'CE007', CONSTRAINT = 'personal_data_report_by_who_annotates', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
    END IF;

    RETURN NEW;
END
$refuse$;

CREATE OR REPLACE FUNCTION public.refuse_report_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF TG_OP = 'UPDATE' THEN
        IF OLD.state = 'open' AND NEW.state <> 'open'
            AND (NEW.id, NEW.domain_id, NEW.item_id, NEW.span_start, NEW.span_end, NEW.span_unit, NEW.clearance, NEW.motive, NEW.reported_by, NEW.reported_at)
                IS NOT DISTINCT FROM (OLD.id, OLD.domain_id, OLD.item_id, OLD.span_start, OLD.span_end, OLD.span_unit, OLD.clearance, OLD.motive, OLD.reported_by, OLD.reported_at) THEN
            IF NEW.decided_by IS DISTINCT FROM public.declared_person() OR public.function_in(NEW.decided_by, NEW.domain_id) IS DISTINCT FROM 'Curadoria do acervo' THEN
                RAISE EXCEPTION 'a report is decided by who curates the domain, in their own name'
                    USING ERRCODE = 'CE007', CONSTRAINT = 'personal_data_report_decided_by_the_curation', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
            END IF;

            IF NEW.decided_by = OLD.reported_by THEN
                RAISE EXCEPTION 'a report is decided by someone other than who made it'
                    USING ERRCODE = 'CE007', CONSTRAINT = 'personal_data_report_decided_by_another', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
            END IF;

            NEW.decided_at := pg_catalog.clock_timestamp();
            RETURN NEW;
        END IF;
    END IF;

    RAISE EXCEPTION 'a report is decided once and never changes otherwise'
        USING ERRCODE = 'CE006', SCHEMA = TG_TABLE_SCHEMA, TABLE = TG_TABLE_NAME;
END
$refuse$;
