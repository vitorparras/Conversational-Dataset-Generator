-- The function that curates a domain is 'Curadoria do acervo': the one named here is the one the grants hold.
ALTER POLICY readiness_opinion_only_for_who_answers_for_the_set ON content.readiness_opinion
    USING ((SELECT pg_catalog.current_setting('app.actor', true) LIKE 'system:_%'
        OR coalesce(public.function_in(public.declared_person(), public.declared_domain()) IN ('Avaliação', 'Curadoria do acervo'), false)));
