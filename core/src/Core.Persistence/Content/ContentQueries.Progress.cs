namespace Core.Persistence.Content;

/// <summary>The statements of the progress: the counts last published, of each batch and of each campaign, and how far the campaign went.</summary>
public static partial class ContentQueries
{
    /// <summary>The counts last published of each batch and of each campaign of the domain declared, with the moment; a row names a batch or a campaign, never both.</summary>
    internal const string ReadPublishedCounts = "SELECT batch_id, campaign_id, parts, published_at FROM content.published_count";

    /// <summary>Publishes the counts of a batch or of a campaign in place of the last ones; the moment is the database's.</summary>
    internal const string InsertPublishedCount =
        "INSERT INTO content.published_count (domain_id, batch_id, campaign_id, parts) VALUES (@domain, @batch, @campaign, @parts) "
        + "ON CONFLICT (batch_id, campaign_id) DO UPDATE SET parts = EXCLUDED.parts RETURNING published_at";

    /// <summary>
    /// Of the items of the campaign that still have their text, how many everyone read with no divergence left, how many someone read and someone did not yet, how many more than one
    /// person read, and how many there are; no row when none has, so that a domain not declared gives nothing.
    /// </summary>
    internal const string ReadCampaignAdvance =
        "SELECT (pg_catalog.count(*) FILTER (WHERE t.read AND NOT (t.divergence IS NOT NULL AND t.chose IS NULL)))::integer, "
        + "(pg_catalog.count(*) FILTER (WHERE NOT t.read AND t.item_id IN (SELECT n.item_id FROM content.annotation n WHERE n.campaign_id = @campaign AND n.target_kind = 'item')))::integer, "
        + "(pg_catalog.count(*) FILTER (WHERE t.item_id IN (SELECT n.item_id FROM content.annotation n WHERE n.campaign_id = @campaign AND n.target_kind = 'item' "
        + "GROUP BY n.item_id HAVING pg_catalog.count(DISTINCT n.author_id) > 1)))::integer, pg_catalog.count(*)::integer FROM (" + ReadCampaignStandings + ") t HAVING pg_catalog.count(*) > 0";

    /// <summary>How many items each measurement kept of the campaign measured, counting the replicated messages once and every time, each count once; no row before the first.</summary>
    internal const string ReadMeasuredItems =
        "SELECT DISTINCT measured FROM content.measurement m, unnest(ARRAY[m.parts[1], m.parts[4]]) measured WHERE m.campaign_id = @campaign ORDER BY measured";

    /// <summary>The items read more than once and the items of the campaign, as last published; no row before the first.</summary>
    internal const string ReadPublishedReadTwice = "SELECT p.parts[4], p.parts[6] FROM content.published_count p WHERE p.campaign_id = @campaign";

    /// <summary>The counts published, for the copy of the data.</summary>
    internal const string ReadCopyPublishedCount = "SELECT pg_catalog.to_jsonb(t)::text FROM content.published_count t ORDER BY id";
}
