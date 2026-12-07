namespace Core.Persistence.Domains;

/// <summary>
/// The statements of the grants. A grant is valid when not revoked and before it expires; it expires when the day after the one given begins, in the server's zone. Each writing statement
/// answers in one row the person, the domain and what it did, so that a refusal is told apart without a second reading. Each first takes the lock of the pair, in the implicit transaction
/// of the two statements, so two writings of the same pair run one after the other and the second sees the grant of the first.
/// </summary>
internal static class DomainGrantStatements
{
    private const string PairLock = "SELECT pg_advisory_xact_lock(hashtext(@person), hashtext(@domain));";

    internal const string Grant = PairLock + """
        WITH p AS (SELECT id FROM public.person WHERE name = @person AND active),
             d AS (SELECT id FROM public.domain WHERE name = @domain),
             f AS (SELECT (@until + 1)::timestamptz AS expires_at WHERE (@until + 1)::timestamptz > now()),
             made AS (INSERT INTO public.domain_grant (person_id, domain_id, expires_at)
                      SELECT p.id, d.id, f.expires_at FROM p, d, f
                      WHERE NOT EXISTS (SELECT 1 FROM public.domain_grant g
                                        WHERE g.person_id = p.id AND g.domain_id = d.id AND g.revoked_at IS NULL AND g.expires_at > now())
                      RETURNING id)
        SELECT EXISTS (SELECT 1 FROM p), EXISTS (SELECT 1 FROM d), EXISTS (SELECT 1 FROM f), (SELECT count(*) FROM made)
        """;

    internal const string Revoke = PairLock + """
        WITH p AS (SELECT id FROM public.person WHERE name = @person),
             d AS (SELECT id FROM public.domain WHERE name = @domain),
             gone AS (UPDATE public.domain_grant g SET revoked_at = now() FROM p, d
                      WHERE g.person_id = p.id AND g.domain_id = d.id AND g.revoked_at IS NULL AND g.expires_at > now()
                      RETURNING g.id)
        SELECT EXISTS (SELECT 1 FROM p), EXISTS (SELECT 1 FROM d), true, (SELECT count(*) FROM gone)
        """;

    internal const string GrantedTo = """
        SELECT d.name FROM public.domain_grant g JOIN public.domain d ON d.id = g.domain_id JOIN public.person p ON p.id = g.person_id AND p.active
        WHERE g.person_id = @person AND g.revoked_at IS NULL AND g.expires_at > now()
        GROUP BY d.id, d.name
        ORDER BY min(g.id)
        """;
}
