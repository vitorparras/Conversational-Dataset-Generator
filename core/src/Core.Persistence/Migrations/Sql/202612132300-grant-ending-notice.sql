-- The notice of a grant that ends (#113 CA-3): when the lead configured is reached, the one who granted through the screen is told, and for a grant of the command, which no person wrote,
-- the curation of the domain. The notice points at the grant, and the list reads from it the domain, the person, the period and the purpose; nothing free is written in the notice.
-- One notice per grant and person, read or not, so a grant is never told twice. The grant is not a foreign key: a grant is never deleted nor emptied, and a key
-- would answer the refused TRUNCATE of public.domain_grant before its own trigger does.
ALTER TABLE public.person_notice
    ADD COLUMN grant_id bigint,
    DROP CONSTRAINT person_notice_code_listed,
    ADD CONSTRAINT person_notice_code_listed CHECK (code IN ('password_reset', 'domain_read_only', 'grant_ending')),
    ADD CONSTRAINT person_notice_grant_shape CHECK ((code = 'grant_ending') = (grant_id IS NOT NULL));
CREATE UNIQUE INDEX person_notice_one_per_grant_idx ON public.person_notice (grant_id, person_id) WHERE code = 'grant_ending';
GRANT INSERT (grant_id) ON public.person_notice TO app;

-- Reading a notice is still the one change it takes, now with the grant among the columns that stay as they were.
CREATE OR REPLACE FUNCTION public.refuse_person_notice_change() RETURNS trigger
LANGUAGE plpgsql
AS $refuse$
BEGIN
    IF TG_OP = 'UPDATE' AND OLD.read_at IS NULL AND NEW.read_at IS NOT NULL
        AND (NEW.id, NEW.person_id, NEW.code, NEW.sessions_ended, NEW.grant_id, NEW.created_at)
            IS NOT DISTINCT FROM (OLD.id, OLD.person_id, OLD.code, OLD.sessions_ended, OLD.grant_id, OLD.created_at) THEN
        RETURN NEW;
    END IF;
    RAISE EXCEPTION 'public.person_notice: % refused', TG_OP USING ERRCODE = 'CE001', SCHEMA = 'public', TABLE = 'person_notice';
END
$refuse$;
