namespace Core.Persistence.Domains;

/// <summary>
/// The statements of the grants. A grant is valid when not revoked and before it expires; it expires when the day after the one given begins, in UTC, whatever zone the session of the database holds. Each writing statement
/// answers in one row the person, the domain, the grant it wrote or revoked, null when none, whether the person holds a function without domain, whether the person is the
/// one who acts, and the grant a renewal wrote with its term, so that a refusal is told apart without a second reading. Each first takes the lock of the pair, so two writings of the same pair run one after the other; the one that waited and no longer sees what it read meets the other in the serializing of the transaction.
/// </summary>
internal static class DomainGrantStatements
{
    private const string PairLock = "SELECT pg_advisory_xact_lock(hashtext(@person), hashtext(@domain));";

    internal const string Grant = PairLock + """
        WITH p AS (SELECT id, function_name FROM public.person WHERE name = @person AND active),
             d AS (SELECT id FROM public.domain WHERE name = @domain),
             f AS (SELECT ((@until + 1)::timestamp AT TIME ZONE 'UTC') AS expires_at WHERE ((@until + 1)::timestamp AT TIME ZONE 'UTC') > now()),
             made AS (INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name, granted_by_person)
                      SELECT p.id, d.id, f.expires_at, @purpose, @term, @function, @by FROM p, d, f
                      WHERE p.function_name NOT IN (@administration, @audit) AND p.id IS DISTINCT FROM @by AND NOT EXISTS (SELECT 1 FROM public.domain_grant g
                                        WHERE g.person_id = p.id AND g.domain_id = d.id AND g.revoked_at IS NULL AND g.expires_at > now())
                      RETURNING id)
        SELECT EXISTS (SELECT 1 FROM p), EXISTS (SELECT 1 FROM d), EXISTS (SELECT 1 FROM f), (SELECT min(id) FROM made),
               EXISTS (SELECT 1 FROM p WHERE p.function_name IN (@administration, @audit)), EXISTS (SELECT 1 FROM p WHERE p.id = @by), NULL::bigint
        """;

    /// <summary>The revocation of the valid grant of the pair; by the screen, of the one grant the person saw, so a grant a renewal wrote meanwhile is not the one revoked.</summary>
    internal const string Revoke = PairLock + """
        WITH p AS (SELECT id FROM public.person WHERE name = @person),
             d AS (SELECT id FROM public.domain WHERE name = @domain),
             gone AS (UPDATE public.domain_grant g SET revoked_by_person = @by FROM p, d
                      WHERE g.person_id = p.id AND g.domain_id = d.id AND g.revoked_at IS NULL AND g.expires_at > now() AND p.id IS DISTINCT FROM @by
                        AND g.id = COALESCE(@grant, g.id)
                      RETURNING g.id)
        SELECT EXISTS (SELECT 1 FROM p), EXISTS (SELECT 1 FROM d), true, (SELECT min(id) FROM gone), false, EXISTS (SELECT 1 FROM p WHERE p.id = @by), NULL::bigint
        """;

    /// <summary>
    /// The renewal: the valid grant is revoked and a new one, with its purpose, term and function, is granted until the day given, in the one statement, so both carry the same instant
    /// and the revocation is told apart from one that cut the access. A grant from before the purpose has no terms to carry and is not renewed.
    /// </summary>
    internal const string Renew = PairLock + """
        WITH p AS (SELECT id, function_name FROM public.person WHERE name = @person AND active),
             d AS (SELECT id FROM public.domain WHERE name = @domain),
             f AS (SELECT ((@until + 1)::timestamp AT TIME ZONE 'UTC') AS expires_at WHERE ((@until + 1)::timestamp AT TIME ZONE 'UTC') > now()),
             gone AS (UPDATE public.domain_grant g SET revoked_by_person = @by FROM p, d, f
                      WHERE g.person_id = p.id AND g.domain_id = d.id AND g.revoked_at IS NULL AND g.expires_at > now() AND p.id IS DISTINCT FROM @by
                        AND g.purpose IS NOT NULL AND g.term_reference IS NOT NULL
                      RETURNING g.id, g.person_id, g.domain_id, g.purpose, g.term_reference, COALESCE(g.function_name, p.function_name) AS function_name),
             made AS (INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name, granted_by_person)
                      SELECT gone.person_id, gone.domain_id, f.expires_at, gone.purpose, gone.term_reference, gone.function_name, @by FROM gone, f
                      RETURNING id)
        SELECT EXISTS (SELECT 1 FROM p), EXISTS (SELECT 1 FROM d), EXISTS (SELECT 1 FROM f), (SELECT min(id) FROM gone), false, EXISTS (SELECT 1 FROM p WHERE p.id = @by),
               (SELECT min(id) FROM made), (SELECT min(term_reference) FROM gone)
        """;

    /// <summary>
    /// The domains granted with the function of each, the one of the registry for a grant written before grants declared one, and in every row how long ago the last revocation of a grant
    /// of the person that cut the access was: a renewal, whose new grant, another one, begins at the instant the old one was revoked, is not one. A person with no grant gives one row with no domain.
    /// </summary>
    internal const string GrantedTo = """
        SELECT granted.name, granted.function_name, now() - cut.at FROM
            (SELECT max(r.revoked_at) AS at FROM public.domain_grant r WHERE r.person_id = @person AND r.revoked_at IS NOT NULL
                AND NOT EXISTS (SELECT 1 FROM public.domain_grant n WHERE n.person_id = r.person_id AND n.domain_id = r.domain_id AND n.granted_at = r.revoked_at AND n.id <> r.id)) cut
            LEFT JOIN LATERAL (
                SELECT d.name, (pg_catalog.array_agg(COALESCE(g.function_name, p.function_name) ORDER BY g.id))[1] AS function_name, min(g.id) AS first
                FROM public.domain_grant g JOIN public.domain d ON d.id = g.domain_id JOIN public.person p ON p.id = g.person_id AND p.active
                WHERE g.person_id = @person AND g.revoked_at IS NULL AND g.expires_at > now()
                GROUP BY d.id, d.name) granted ON true
        ORDER BY granted.first
        """;

    /// <summary>
    /// Every grant of the domain but those of the person given, valid, expired and revoked: the valid first, then the rest, each part by the end of its term; a revocation is a renewal when
    /// a new grant of the person in the domain begins at its instant, the rule of <see cref="GrantedTo"/>.
    /// </summary>
    internal const string History = """
        SELECT g.id, p.name, COALESCE(g.function_name, p.function_name), g.granted_at, g.expires_at, g.revoked_at, g.purpose, g.term_reference,
               EXISTS (SELECT 1 FROM public.domain_grant n WHERE n.person_id = g.person_id AND n.domain_id = g.domain_id AND n.granted_at = g.revoked_at AND n.id <> g.id)
        FROM public.domain_grant g JOIN public.domain d ON d.id = g.domain_id AND d.name = @domain JOIN public.person p ON p.id = g.person_id
        WHERE g.person_id <> @except
        ORDER BY (g.revoked_at IS NULL AND g.expires_at > now()) DESC, g.expires_at, g.id
        """;

    /// <summary>Every person who holds the function in the domain by a grant in force there.</summary>
    internal const string HoldersOfFunction = """
        SELECT DISTINCT g.person_id FROM public.domain_grant g
        WHERE g.domain_id = @domain AND public.function_in(g.person_id, g.domain_id) = @function
        ORDER BY g.person_id
        """;

    // shortcut: every grant that ever ended is looked at in each round, keep the rounds done when they are thousands.
    /// <summary>The last grant past its end of each person in each domain where they do not annotate any more.</summary>
    internal const string EndedGrants = """
        SELECT max(g.id) FROM public.domain_grant g
        WHERE g.expires_at <= now() AND g.revoked_at IS NULL AND public.function_in(g.person_id, g.domain_id) IS DISTINCT FROM @annotation
        GROUP BY g.person_id, g.domain_id
        """;

    /// <summary>Who the grant is of, where, and whether they hold the function there now, by this grant or by another.</summary>
    internal const string HolderNow = """
        SELECT g.person_id, g.domain_id, public.function_in(g.person_id, g.domain_id) IS NOT DISTINCT FROM @function FROM public.domain_grant g WHERE g.id = @grant
        """;

    /// <summary>The grant of the person valid in the domain now, and the reference of its term, whether the person is active or not, which the server judges apart; no row without one.</summary>
    internal const string InForce = """
        SELECT g.id, g.term_reference FROM public.domain_grant g
        WHERE g.person_id = @person AND g.domain_id = @domain AND g.revoked_at IS NULL AND g.expires_at > now()
        ORDER BY g.id
        LIMIT 1
        """;

    /// <summary>Every grant of the person, those in force first, the one that ends first at the top, then the expired and the revoked; never another person's.</summary>
    internal const string OfPerson = """
        SELECT d.name, COALESCE(g.function_name, p.function_name), g.expires_at, g.revoked_at, g.purpose, g.term_reference, g.expires_at <= now()
        FROM public.domain_grant g JOIN public.domain d ON d.id = g.domain_id JOIN public.person p ON p.id = g.person_id
        WHERE g.person_id = @person
        ORDER BY (g.revoked_at IS NULL AND g.expires_at > now()) DESC, g.expires_at, g.id
        """;

    /// <summary>
    /// The function the person holds in the domain by the grant valid there; no row without one, nor for a person whose registry moved to the administration or the audit, which hold no
    /// domain whatever grant is still in force.
    /// </summary>
    internal const string FunctionIn = """
        SELECT COALESCE(g.function_name, p.function_name) FROM public.domain_grant g
            JOIN public.person p ON p.id = g.person_id AND p.active AND p.function_name NOT IN (@administration, @audit)
        WHERE g.person_id = @person AND g.domain_id = @domain AND g.revoked_at IS NULL AND g.expires_at > now()
        ORDER BY g.id
        LIMIT 1
        """;
}
