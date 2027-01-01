namespace Core.Persistence.Tests.Fixtures;

/// <summary>
/// The events of what <see cref="SeededBatches" />, <see cref="SeededCampaigns" /> and <see cref="SeededAssignments.EveryoneAsync" /> write without any, which a copy needs to be whole: the restore
/// confers the rows with the chain. Only the rows of these seeds, told by the seed of zeros, by no person and by a batch accepted with no review, get one, so that an event the flows of the system forgot
/// is still missing.
/// </summary>
internal static class SeededEvents
{
    private const string Seeded = "c.seed = repeat('0', 64)";
    private const string SeededBatch = "b.state = 'accepted' AND b.reviewed_by IS NULL";

    private static readonly string[] Missing =
    [
        "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason) SELECT b.opened_by, 'ingestion_batch', b.id, 'batch_opened', 'administrative_act' FROM content.ingestion_batch b "
        + $"WHERE {SeededBatch} AND NOT EXISTS (SELECT 1 FROM public.custody_event e WHERE e.item_kind = 'ingestion_batch' AND e.item_id = b.id AND e.step = 'batch_opened')",
        "INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason) SELECT true, 'ingestion_batch', b.id, 'batch_closed', 'batch_accepted' FROM content.ingestion_batch b "
        + $"WHERE {SeededBatch} AND NOT EXISTS (SELECT 1 FROM public.custody_event e WHERE e.item_kind = 'ingestion_batch' AND e.item_id = b.id AND e.step = 'batch_closed')",
        "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason) SELECT c.opened_by, 'campaign', c.id, 'campaign_opened', 'administrative_act' FROM content.campaign c "
        + $"WHERE {Seeded} AND NOT EXISTS (SELECT 1 FROM public.custody_event e WHERE e.item_kind = 'campaign' AND e.item_id = c.id AND e.step = 'campaign_opened')",
        "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason) SELECT c.closed_by, 'campaign', c.id, 'campaign_closed', 'administrative_act' FROM content.campaign c "
        + $"WHERE {Seeded} AND c.closed_by IS NOT NULL AND NOT EXISTS (SELECT 1 FROM public.custody_event e WHERE e.item_kind = 'campaign' AND e.item_id = c.id AND e.step = 'campaign_closed')",
        "INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason, reference) "
        + "SELECT DISTINCT true, 'ingestion_batch', l.batch_id, 'assignment_made', 'administrative_act', 'pessoa/' || a.person_id "
        + "FROM content.assignment a JOIN content.campaign c ON c.id = a.campaign_id JOIN content.item_listing l ON l.item_id = a.item_id "
        + $"WHERE {Seeded} AND a.made_by IS NULL AND NOT EXISTS (SELECT 1 FROM public.custody_event e "
        + "WHERE e.item_kind = 'ingestion_batch' AND e.item_id = l.batch_id AND e.step = 'assignment_made' AND e.reference = 'pessoa/' || a.person_id)",
    ];

    /// <summary>Writes, as the owner, the events the rows seeded in the two domains still lack; with nothing lacking, writes nothing.</summary>
    /// <param name="world">The world about to be copied.</param>
    public static Task TellAsync(FidelityWorld world) => world.RunAsOwnerAsync(
        [.. new[] { 1, 2 }.SelectMany(domain => (string[])[$"SELECT set_config('app.actor', 'system:copy', false), set_config('app.domain', '{domain}', false)", .. Missing])]);
}
