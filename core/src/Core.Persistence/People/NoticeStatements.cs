namespace Core.Persistence.People;

/// <summary>The statements over the notices of a person; the codes are the ones the table lists, and nothing free is bound.</summary>
internal static class NoticeStatements
{
    internal const string PasswordReset = "password_reset";
    internal const string DomainReadOnly = "domain_read_only";
    internal const string GrantEnding = "grant_ending";
    internal const string Unread = """
        SELECT n.id, n.code, n.sessions_ended, n.created_at, d.name, gp.name, COALESCE(g.function_name, gp.function_name), g.granted_at, g.expires_at, g.purpose
        FROM public.person_notice n LEFT JOIN public.domain_grant g ON g.id = n.grant_id LEFT JOIN public.domain d ON d.id = g.domain_id LEFT JOIN public.person gp ON gp.id = g.person_id
        WHERE n.person_id = @person AND n.read_at IS NULL ORDER BY n.id DESC
        """;

    /// <summary>
    /// The notice of each grant in force that ends within the lead, to who granted it through the screen while that person is active and curates the domain by a grant in force or,
    /// for a grant of the command or of a person who no longer does, to each active person who curates the domain by a grant in force, the grantee aside; a notice already written
    /// for the grant and the person is not written again, read or not. Answers how many of those grants had nobody to tell.
    /// </summary>
    internal const string NotifyEnding = """
        WITH curating AS (SELECT cg.person_id, cg.domain_id FROM public.domain_grant cg JOIN public.person cp ON cp.id = cg.person_id AND cp.active
                          WHERE cg.revoked_at IS NULL AND cg.expires_at > now() AND COALESCE(cg.function_name, cp.function_name) = @curation),
             ending AS (SELECT g.id, g.person_id, g.domain_id, k.person_id AS grantor FROM public.domain_grant g
                            LEFT JOIN curating k ON k.person_id = g.granted_by_person AND k.domain_id = g.domain_id
                        WHERE g.revoked_at IS NULL AND g.expires_at > now() AND g.expires_at <= now() + make_interval(days => @lead) AND NOT public.restore_window_is_open()),
             told AS (SELECT e.id, COALESCE(e.grantor, c.person_id) AS person_id FROM ending e
                          LEFT JOIN curating c ON e.grantor IS NULL AND c.domain_id = e.domain_id AND c.person_id <> e.person_id),
             made AS (INSERT INTO public.person_notice (person_id, code, grant_id)
                      SELECT DISTINCT person_id, 'grant_ending', id FROM told WHERE person_id IS NOT NULL
                      ON CONFLICT DO NOTHING RETURNING 1)
        SELECT count(*)::integer FROM told WHERE person_id IS NULL
        """;
    internal const string UnreadCount = "SELECT count(*) FROM public.person_notice WHERE person_id = @person AND read_at IS NULL";
    internal const string MarkRead =
        "WITH marked AS (UPDATE public.person_notice SET read_at = clock_timestamp() WHERE id = @id AND person_id = @person AND read_at IS NULL RETURNING id) " +
        "SELECT EXISTS (SELECT 1 FROM public.person_notice WHERE id = @id AND person_id = @person)";
}
