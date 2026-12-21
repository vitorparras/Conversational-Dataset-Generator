namespace Core.Persistence.Tests.Fixtures;

/// <summary>
/// The assignments behind the tests that are not about them: every accepted item of the domain goes to everyone who annotates there, in the order of the items and in the campaign open,
/// written by the owner outside the system (no event of the chain). The draw and the guards of the table are proven by the tests of the campaign and of the assignment.
/// </summary>
internal static class SeededAssignments
{
    /// <summary>Assigns every accepted item the domain holds now, the ones already assigned left alone, to every person who annotates in it; a domain without a version of the taxonomy gets the
    /// one of <see cref="SeededAnnotations.VersionAsync"/>, since no campaign opens without one.</summary>
    /// <param name="database">The migrated database, with the grants and the items already in it.</param>
    /// <param name="domain">The domain.</param>
    public static async Task EveryoneAsync(ScratchDatabase database, int domain)
    {
        ArgumentNullException.ThrowIfNull(database);
        await database.RunAsOwnerAsync(
            $"SELECT set_config('app.actor', 'system:copy', false), set_config('app.domain', '{domain}', false)",
            "INSERT INTO content.taxonomy_version (domain_id, version, digest, categories, axis_values, undecided_reasons) "
            + $"SELECT {domain}, '{SeededAnnotations.Version}', repeat('a', 64), E'zqx-cat-a\\nzqx-cat-b', E'zqx-eixo/baixo\\nzqx-eixo/alto', E'contexto-insuficiente\\nfora-da-taxonomia' "
            + "WHERE NOT EXISTS (SELECT 1 FROM content.taxonomy_version)",
            "SELECT set_config('app.domain', '', false)");
        await SeededCampaigns.CoverAsync(database.AppConnectionString, domain);
        await database.RunAsOwnerAsync(
            "ALTER TABLE content.assignment DISABLE TRIGGER assignment_needs_event",
            $"SELECT set_config('app.actor', 'system:copy', false), set_config('app.domain', '{domain}', false)",
            "INSERT INTO content.assignment (domain_id, person_id, item_id, campaign_id, position, passage, seed) SELECT c.domain_id, g.person_id, l.item_id, c.id, "
            + "row_number() OVER (PARTITION BY g.person_id ORDER BY l.item_id) + coalesce((SELECT max(p.position) FROM content.assignment p WHERE p.campaign_id = c.id AND p.person_id = g.person_id), 0), 1, c.seed "
            + "FROM content.campaign c JOIN content.campaign_item l ON l.campaign_id = c.id JOIN content.item_listing i ON i.item_id = l.item_id "
            + "JOIN content.ingestion_batch b ON b.id = i.batch_id AND b.state = 'accepted' JOIN (SELECT DISTINCT person_id, domain_id FROM public.domain_grant) g ON g.domain_id = c.domain_id "
            + "WHERE c.closed_at IS NULL AND public.function_in(g.person_id, g.domain_id) = 'Anotação' AND NOT EXISTS "
            + "(SELECT 1 FROM content.assignment a WHERE a.campaign_id = c.id AND a.item_id = l.item_id AND a.person_id = g.person_id AND a.removed_at IS NULL) ORDER BY l.item_id, g.person_id",
            "SELECT set_config('app.domain', '', false)",
            "ALTER TABLE content.assignment ENABLE ALWAYS TRIGGER assignment_needs_event");
    }
}
