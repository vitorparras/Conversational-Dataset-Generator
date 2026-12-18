namespace Core.Persistence.Tests.Fixtures;

/// <summary>
/// The assignments behind the tests that are not about them: every accepted item of the domain goes to who annotates there, as the rule gives it when a batch is accepted, written by the
/// owner outside the system (no event of the chain), and the campaign of the domain covers them. The rule and the guards of the table are proven by the tests of the assignment.
/// </summary>
internal static class SeededAssignments
{
    /// <summary>Assigns every accepted item the domain holds now, the ones already assigned left alone, to every person who annotates in it.</summary>
    /// <param name="database">The migrated database, with the grants and the items already in it.</param>
    /// <param name="domain">The domain.</param>
    public static async Task EveryoneAsync(ScratchDatabase database, int domain)
    {
        ArgumentNullException.ThrowIfNull(database);
        await database.RunAsOwnerAsync(
            "ALTER TABLE content.assignment DISABLE TRIGGER assignment_needs_event",
            $"SELECT set_config('app.actor', 'system:copy', false), set_config('app.domain', '{domain}', false)",
            "INSERT INTO content.assignment (domain_id, person_id, item_id) SELECT DISTINCT l.domain_id, g.person_id, l.item_id FROM content.item_listing l "
            + "JOIN content.ingestion_batch b ON b.id = l.batch_id AND b.state = 'accepted' JOIN public.domain_grant g ON g.domain_id = l.domain_id "
            + "WHERE public.function_in(g.person_id, g.domain_id) = 'Anotação' AND NOT EXISTS "
            + "(SELECT 1 FROM content.assignment a WHERE a.item_id = l.item_id AND a.person_id = g.person_id AND a.removed_at IS NULL) ORDER BY l.item_id, g.person_id",
            "SELECT set_config('app.domain', '', false)",
            "ALTER TABLE content.assignment ENABLE ALWAYS TRIGGER assignment_needs_event");
        await SeededCampaigns.CoverAsync(database.AppConnectionString, domain);
    }
}
