namespace Core.Persistence.Custody;

internal static class AccessStatements
{
    // The filter by domain lists the items of the domain once, before the page is cut; the domain of a line is asked only for the lines of the page, in the lateral, and the number
    // of the grant is cast only after the reference is known to be one.
    internal const string Page = """
        WITH page AS (
            SELECT e.sequence, e.occurred_at, e.actor_person_id, e.item_kind, e.item_id, e.step, e.reason, e.reference
            FROM public.custody_event e
            WHERE e.step = ANY(@steps) AND e.occurred_at >= @start AND e.occurred_at < @end
              AND (@person::text IS NULL OR e.actor_person_id = (SELECT p.id FROM public.person p WHERE p.name = @person))
              AND (@domain::text IS NULL OR (e.item_kind, e.item_id) IN (
                  SELECT i.item_kind, i.item_id FROM public.domain_event_items((SELECT d.id FROM public.domain d WHERE d.name = @domain)) i))
            ORDER BY e.sequence DESC
            LIMIT @take OFFSET @skip)
        SELECT page.occurred_at, actor.name, d.name, page.step, page.reason, page.item_kind, page.item_id,
               CASE WHEN page.step = 'access_refused' THEN page.reference END, granted.term_reference, grantee.name,
               CASE WHEN page.item_kind = 'report' THEN substr(page.reference, 6)::bigint END,
               CASE WHEN page.step = 'campaign_label_read' THEN public.label_looked_up(page.sequence) END
        FROM page
        CROSS JOIN LATERAL (SELECT public.event_domain(page.item_kind, page.item_id) AS id) of_item
        LEFT JOIN public.domain d ON d.id = of_item.id
        LEFT JOIN public.person actor ON actor.id = page.actor_person_id
        LEFT JOIN public.domain_grant granted ON granted.id = CASE WHEN page.reference ~ '^concessao/[1-9][0-9]{0,17}$' THEN substr(page.reference, 11)::bigint END
        LEFT JOIN public.domain_grant g ON page.item_kind = 'domain_grant' AND g.id = page.item_id
        LEFT JOIN public.person grantee ON grantee.id = g.person_id
        ORDER BY page.sequence DESC
        """;
}
