-- Who sees every assignment of the domain, besides who curates it: a work of the system, named by the actor it declares. An actor absent or written in another form is nobody and sees
-- none, whatever the policy of the domain answers.
ALTER POLICY assignment_of_another_unreachable ON content.assignment
    USING (person_id = (SELECT public.declared_person())
        OR (SELECT pg_catalog.current_setting('app.actor', true) LIKE 'system:_%'
            OR public.function_in(public.declared_person(), public.declared_domain()) IS NOT DISTINCT FROM 'Curadoria do acervo'));
