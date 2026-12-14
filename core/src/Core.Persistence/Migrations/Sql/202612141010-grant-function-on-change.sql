-- The function of a grant is required on a change of the row too, not only when it is written: a change that takes the function away is refused as a grant without it.
-- The guard of the grant refuses every change that is not the revocation, by its own reason; this trigger goes before it by the order of the names, so the missing function is said.
DROP TRIGGER domain_grant_function_required ON public.domain_grant;
CREATE TRIGGER domain_grant_function_required BEFORE INSERT OR UPDATE ON public.domain_grant FOR EACH ROW EXECUTE FUNCTION public.domain_grant_function_required();
ALTER TABLE public.domain_grant ENABLE ALWAYS TRIGGER domain_grant_function_required;
