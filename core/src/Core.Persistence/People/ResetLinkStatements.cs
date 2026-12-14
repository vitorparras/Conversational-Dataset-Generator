namespace Core.Persistence.People;

/// <summary>
/// Issuing a link stops the password in force, keeps the digest of the secret and tells the person, in one command; defining the password through it marks it used and writes the
/// derivation and the record of the act as the person's, in one command. None holds the secret.
/// </summary>
internal static class ResetLinkStatements
{
    /// <summary>The algorithm of a password stopped: no derivation knows it, so no password is accepted until the person defines one.</summary>
    internal const string StoppedAlgorithm = "stopped-by-reset";

    internal const string Issue = $"""
        WITH target AS (SELECT id FROM public.person WHERE id = @id AND active AND {PersonStatements.ActorActive}),
        stopped AS (
            INSERT INTO public.person_credential (person_id, algorithm, work_factor, salt, derived)
            SELECT id, '{StoppedAlgorithm}', 1, @salt, @derived FROM target
            ON CONFLICT (person_id) DO UPDATE SET algorithm = EXCLUDED.algorithm, work_factor = EXCLUDED.work_factor,
                salt = EXCLUDED.salt, derived = EXCLUDED.derived, derived_at = now()
            RETURNING person_id),
        issued AS (
            INSERT INTO public.password_reset_link (person_id, digest, issued_at, issued_by, expires_at, via)
            SELECT person_id, @digest, @now, @actor, @expires, @via FROM stopped
            RETURNING person_id),
        told AS (
            INSERT INTO public.person_notice (person_id, code, sessions_ended)
            SELECT person_id, '{NoticeStatements.PasswordReset}', @sessions FROM issued)
        SELECT person_id FROM issued
        """;

    internal const string IssuedOf = "SELECT count(*) FROM public.password_reset_link WHERE person_id = @id";

    internal const string PersonOf = $"SELECT l.person_id FROM public.password_reset_link l WHERE l.digest = @digest AND {Counts}";

    internal const string Define = $"""
        WITH used AS (
            UPDATE public.password_reset_link l SET used_at = @now
            WHERE l.digest = @digest AND l.person_id = @id AND {Counts}
            RETURNING l.person_id),
        stored AS (
            UPDATE public.person_credential c SET algorithm = @algorithm, work_factor = @factor, salt = @salt, derived = @derived, derived_at = now()
            FROM used WHERE c.person_id = used.person_id
            RETURNING c.person_id)
        INSERT INTO public.person_change (person_id, kind, actor_id)
        SELECT person_id, 'password_set', person_id FROM stored
        RETURNING person_id
        """;

    // A link counts while unused, within its term, the newest of its person, and the person active.
    private const string Counts = """
        l.used_at IS NULL AND l.expires_at > @now
            AND NOT EXISTS (SELECT 1 FROM public.password_reset_link newer WHERE newer.person_id = l.person_id AND newer.id > l.id)
            AND EXISTS (SELECT 1 FROM public.person p WHERE p.id = l.person_id AND p.active)
        """;
}
