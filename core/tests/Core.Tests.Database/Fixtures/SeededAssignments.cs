using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Npgsql;

namespace Core.Persistence.Tests.Fixtures;

/// <summary>
/// The assignments behind the tests that are not about them: every accepted item of the domain goes to everyone who annotates there, in the order of the items and in the campaign open,
/// written by the owner outside the system (no event of the chain). The draw and the guards of the table are proven by the tests of the campaign and of the assignment.
/// </summary>
internal static class SeededAssignments
{
    private const string Holds = "EXISTS (SELECT 1 FROM content.assignment a JOIN content.campaign o ON o.id = a.campaign_id AND o.closed_at IS NULL "
        + "WHERE a.item_id = @item AND a.person_id = @person AND a.removed_at IS NULL)";

    private const string Event = "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason, reference) SELECT @curator, 'item_text', @item, ";

    private const string Give =
        Event + "'assignment_made', 'administrative_act', 'pessoa/' || @person FROM content.campaign c WHERE c.closed_at IS NULL AND NOT " + Holds + "; "
        + "INSERT INTO content.assignment (domain_id, person_id, item_id, made_by, campaign_id, position, passage, seed) SELECT c.domain_id, @person, @item, @curator, c.id, "
        + "coalesce((SELECT max(p.position) FROM content.assignment p WHERE p.campaign_id = c.id AND p.person_id = @person), 0) + 1, 1, c.seed "
        + "FROM content.campaign c WHERE c.closed_at IS NULL AND NOT " + Holds + " RETURNING id";

    private const string Take =
        Event + "'assignment_removed', 'administrative_act', 'pessoa/' || @person WHERE " + Holds + "; "
        + "UPDATE content.assignment SET removed_by = @curator WHERE item_id = @item AND person_id = @person AND removed_at IS NULL RETURNING id";

    /// <summary>Gives one item of the campaign open to one person of it, in the name of the curator and with its event; answers the assignment, or zero when the person already has the item.</summary>
    /// <param name="source">The source with the credential of the application.</param>
    /// <param name="domain">The domain.</param>
    /// <param name="curator">Who acts.</param>
    /// <param name="person">Who gets the item.</param>
    /// <param name="item">The item.</param>
    public static Task<long> GiveAsync(NpgsqlDataSource source, int domain, long curator, long person, long item) => ActAsync(source, domain, Give, (curator, person, item));

    /// <summary>Takes the item from the person, as <see cref="GiveAsync"/> gives it; answers the assignment, or zero when the person did not have the item.</summary>
    /// <param name="source">The source with the credential of the application.</param>
    /// <param name="domain">The domain.</param>
    /// <param name="curator">Who acts.</param>
    /// <param name="person">Who loses the item.</param>
    /// <param name="item">The item.</param>
    public static Task<long> TakeAsync(NpgsqlDataSource source, int domain, long curator, long person, long item) => ActAsync(source, domain, Take, (curator, person, item));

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

    [SuppressMessage("Security", "CA2100", Justification = "The statements are the constants of this fixture.")]
    private static async Task<long> ActAsync(NpgsqlDataSource source, int domain, string statement, (long Curator, long Person, long Item) act)
    {
        ArgumentNullException.ThrowIfNull(source);
        var token = TestContext.Current.CancellationToken;
        await using var connection = await source.OpenConnectionAsync(token);
        await using var transaction = await connection.BeginTransactionAsync(token);
        await using var declaring = new NpgsqlCommand("SELECT set_config('app.actor', @actor, true), set_config('app.domain', @domain, true)", connection, transaction);
        _ = declaring.Parameters.AddWithValue("actor", "person:" + act.Curator.ToString(CultureInfo.InvariantCulture));
        _ = declaring.Parameters.AddWithValue("domain", domain.ToString(CultureInfo.InvariantCulture));
        _ = await declaring.ExecuteNonQueryAsync(token);
        await using var writing = new NpgsqlCommand(statement, connection, transaction);
        _ = writing.Parameters.AddWithValue("curator", act.Curator);
        _ = writing.Parameters.AddWithValue("person", act.Person);
        _ = writing.Parameters.AddWithValue("item", act.Item);
        var written = await writing.ExecuteScalarAsync(token);
        await transaction.CommitAsync(token);
        return written as long? ?? 0;
    }
}
