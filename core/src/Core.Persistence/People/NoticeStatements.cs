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
    /// The notice of each grant in force that ends within the lead, to who granted it through the screen or, for a grant of the command, to each active person who curates the domain by
    /// a grant in force, the grantee aside; a notice already written for the grant and the person is not written again, read or not.
    /// </summary>
    internal const string NotifyEnding = """
        INSERT INTO public.person_notice (person_id, code, grant_id)
        SELECT DISTINCT COALESCE(g.granted_by_person, c.person_id), 'grant_ending', g.id FROM public.domain_grant g
            LEFT JOIN LATERAL (SELECT cg.person_id FROM public.domain_grant cg JOIN public.person cp ON cp.id = cg.person_id AND cp.active
                               WHERE g.granted_by_person IS NULL AND cg.domain_id = g.domain_id AND cg.person_id <> g.person_id AND cg.revoked_at IS NULL AND cg.expires_at > now()
                                 AND COALESCE(cg.function_name, cp.function_name) = @curation) c ON true
        WHERE g.revoked_at IS NULL AND g.expires_at > now() AND g.expires_at <= now() + make_interval(days => @lead)
          AND COALESCE(g.granted_by_person, c.person_id) IS NOT NULL AND NOT public.restore_window_is_open()
        ON CONFLICT DO NOTHING
        """;
    internal const string UnreadCount = "SELECT count(*) FROM public.person_notice WHERE person_id = @person AND read_at IS NULL";
    internal const string MarkRead =
        "WITH marked AS (UPDATE public.person_notice SET read_at = clock_timestamp() WHERE id = @id AND person_id = @person AND read_at IS NULL RETURNING id) " +
        "SELECT EXISTS (SELECT 1 FROM public.person_notice WHERE id = @id AND person_id = @person)";
}
