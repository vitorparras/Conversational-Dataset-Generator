namespace Core.Persistence.Tests.Fixtures;

/// <summary>
/// The grants behind the tests that are not about grants: each active person holds, in every domain of the database, the function of the registry, written by the owner outside
/// the system (no event of the chain). Run again after a change of function, it revokes the grants that no longer hold the function of the registry and writes new ones.
/// </summary>
internal static class SeededGrants
{
    private const string Revoke =
        "UPDATE public.domain_grant g SET revoked_at = now() FROM public.person p "
        + "WHERE p.id = g.person_id AND g.revoked_at IS NULL AND g.function_name IS DISTINCT FROM p.function_name";

    private const string Grant = """
        INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name)
        SELECT p.id, d.id, now() + interval '30 days', 'zqx-finalidade: os testes', 'zqx-termo/1', p.function_name FROM public.person p CROSS JOIN public.domain d
        WHERE p.active AND p.function_name IN ('Anotação', 'Arbitragem', 'Curadoria do acervo', 'Avaliação')
          AND NOT EXISTS (SELECT 1 FROM public.domain_grant g WHERE g.person_id = p.id AND g.domain_id = d.id AND g.revoked_at IS NULL AND g.expires_at > now())
        """;

    /// <summary>The statement, to run as the owner, that grants the domain to the person with the function given.</summary>
    internal static string Granting(long personId, int domainId, string function) =>
        "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) "
        + $"VALUES ({personId}, {domainId}, now() + interval '30 days', 'zqx-finalidade: os testes', 'zqx-termo/1', '{function}')";

    /// <summary>The statements, to run as the owner, that leave each active person granted every domain with the function of the registry.</summary>
    internal static string[] FollowingTheRegistry => [Revoke, Grant];
}
