namespace Core.Persistence.Domains;

/// <summary>
/// The statements of the grants. A grant is valid when not revoked and before it expires; it expires when the day after the one given begins, in the server's zone. Each writing statement
/// answers in one row the person, the domain, the grant it wrote or revoked, null when none, and whether the person holds a function without domain, so that a refusal is told
/// apart without a second reading. Each first takes the lock of the pair, so two writings of the same pair run one after the other; the one that waited and no longer sees what it read meets the other in the serializing of the transaction.
/// </summary>
internal static class DomainGrantStatements
{
    private const string PairLock = "SELECT pg_advisory_xact_lock(hashtext(@person), hashtext(@domain));";

    internal const string Grant = PairLock + """
        WITH p AS (SELECT id, function_name FROM public.person WHERE name = @person AND active),
             d AS (SELECT id FROM public.domain WHERE name = @domain),
             f AS (SELECT (@until + 1)::timestamptz AS expires_at WHERE (@until + 1)::timestamptz > now()),
             made AS (INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name)
                      SELECT p.id, d.id, f.expires_at, @purpose, @term, @function FROM p, d, f
                      WHERE p.function_name NOT IN (@administration, @audit) AND NOT EXISTS (SELECT 1 FROM public.domain_grant g
                                        WHERE g.person_id = p.id AND g.domain_id = d.id AND g.revoked_at IS NULL AND g.expires_at > now())
                      RETURNING id)
        SELECT EXISTS (SELECT 1 FROM p), EXISTS (SELECT 1 FROM d), EXISTS (SELECT 1 FROM f), (SELECT min(id) FROM made),
               EXISTS (SELECT 1 FROM p WHERE p.function_name IN (@administration, @audit))
        """;

    internal const string Revoke = PairLock + """
        WITH p AS (SELECT id FROM public.person WHERE name = @person),
             d AS (SELECT id FROM public.domain WHERE name = @domain),
             gone AS (UPDATE public.domain_grant g SET revoked_at = now() FROM p, d
                      WHERE g.person_id = p.id AND g.domain_id = d.id AND g.revoked_at IS NULL AND g.expires_at > now()
                      RETURNING g.id)
        SELECT EXISTS (SELECT 1 FROM p), EXISTS (SELECT 1 FROM d), true, (SELECT min(id) FROM gone), false
        """;

    /// <summary>The function of a grant written before grants declared one is the one of the registry.</summary>
    internal const string GrantedTo = """
        SELECT d.name, (pg_catalog.array_agg(COALESCE(g.function_name, p.function_name) ORDER BY g.id))[1] FROM public.domain_grant g JOIN public.domain d ON d.id = g.domain_id JOIN public.person p ON p.id = g.person_id AND p.active
        WHERE g.person_id = @person AND g.revoked_at IS NULL AND g.expires_at > now()
        GROUP BY d.id, d.name
        ORDER BY min(g.id)
        """;

    /// <summary>The grant of the person valid in the domain now, whether the person is active or not, which the server judges apart; no row without one.</summary>
    internal const string InForce = """
        SELECT g.id FROM public.domain_grant g
        WHERE g.person_id = @person AND g.domain_id = @domain AND g.revoked_at IS NULL AND g.expires_at > now()
        ORDER BY g.id
        LIMIT 1
        """;

    /// <summary>The function the person holds in the domain by the grant valid there; no row without one.</summary>
    internal const string FunctionIn = """
        SELECT COALESCE(g.function_name, p.function_name) FROM public.domain_grant g JOIN public.person p ON p.id = g.person_id AND p.active
        WHERE g.person_id = @person AND g.domain_id = @domain AND g.revoked_at IS NULL AND g.expires_at > now()
        ORDER BY g.id
        LIMIT 1
        """;
}
