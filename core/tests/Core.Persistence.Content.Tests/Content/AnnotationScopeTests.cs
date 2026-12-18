using Core.Persistence.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The scope of an annotation in its table: required from the instant of the migration on, missing only in what was recorded before it, whole for the level it is of, and the one the
/// core derived.
/// </summary>
[Trait("Category", "Database")]
public sealed class AnnotationScopeTests
{
    private const string Scopes =
        "SELECT string_agg(concat_ws('|', target_kind, coalesce(scope_first_item::text, '-'), coalesce(scope_last_item::text, '-'), coalesce(scope_neighbour_read::text, '-'), "
        + "scope_items_read), ',' ORDER BY id) FROM content.annotation";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ScopeIsRequiredFromTheMigrationInstant()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await world.ItemAsync();

        await InsertAsync(world, item, "'item'", "NULL, NULL, NULL, NULL", "'2026-12-01T00:00:00Z'");
        var refused = await RefusalAsync(world, item, "'item'", "NULL, NULL, NULL, NULL");

        Assert.Equal($"{PostgresErrorCodes.CheckViolation}:annotation_scope_required", refused);
        Assert.Equal(1L, await world.Content.AsSuperuserInDomainAsync(1, "SELECT count(*) FROM content.annotation WHERE scope_items_read IS NULL"));
    }

    [DatabaseTheory]
    [InlineData("'item'", "{0}, NULL, false, 1", "form")]
    [InlineData("'item'", "{0}, {0}, NULL, 1", "form")]
    [InlineData("'item'", "NULL, NULL, NULL, 1", "form")]
    [InlineData("'item'", "{0}, {0}, false, -1", "form")]
    [InlineData("'item'", "{0}, {0}, false, NULL", "form")]
    [InlineData("'batch'", "{0}, {0}, false, 1", "form")]
    [InlineData("'item'", "{0}, {0}, true, 0", "neighbour_is_read")]
    public async Task ScopeOfAnotherLevelOrWithoutAPartIsRefused(string kind, string scope, string constraint)
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await world.ItemAsync();

        var refused = await RefusalAsync(world, item, kind, string.Format(System.Globalization.CultureInfo.InvariantCulture, scope, item));

        Assert.Equal($"{PostgresErrorCodes.CheckViolation}:annotation_scope_{constraint}", refused);
    }

    [DatabaseFact]
    public async Task ScopeIsStoredAsDerivedForEachLevel()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (batch, items) = await world.MaterialAsync("conversation", 5);
        foreach (var item in items)
        {
            _ = await world.AssignAsync(item, world.First);
        }

        var ofItem = SeededAnnotations.Row(1, world.First, items[1]) with { Scope = new AnnotationScope(items[0], items[3], NeighbourRead: true, ItemsRead: 5) };
        var ofWhole = SeededAnnotations.Row(1, world.First, item: null) with { BatchId = batch, Scope = new AnnotationScope(null, null, null, ItemsRead: 0) };

        foreach (var row in new[] { ofItem, ofWhole })
        {
            Assert.Equal(AnnotationOutcome.Recorded, (await new Annotations(world.Content.DataSource, TimeProvider.System).RecordAsync(row, Token)).Outcome);
        }

        Assert.Equal($"item|{items[0]}|{items[3]}|true|5,batch|-|-|-|0", await world.AsAsync(ContentActor.Person(world.First), Scopes));
    }

    private static async Task<string> RefusalAsync(AssignmentWorld world, long item, string kind, string scope)
    {
        var refused = await Assert.ThrowsAsync<PostgresException>(() => InsertAsync(world, item, kind, scope, "now()"));
        return $"{refused.SqlState}:{refused.ConstraintName}";
    }

    // The superuser writes without the triggers, so that only the table judges the scope, and at the moment given, which no session of the application may say.
    private static async Task InsertAsync(AssignmentWorld world, long item, string kind, string scope, string recordedAt) => _ = await world.Content.AsSuperuserAsync(
        "ALTER TABLE content.annotation DISABLE TRIGGER USER; "
        + "INSERT INTO content.annotation (domain_id, author_id, taxonomy_version, target_kind, item_id, batch_id, outcome, undecided_reason, provenance, recorded_at, scope_first_item, "
        + $"scope_last_item, scope_neighbour_read, scope_items_read, campaign_id) SELECT 1, {world.First}, '{SeededAnnotations.Version}', k.kind, CASE WHEN k.kind = 'item' THEN {item} END, "
        + $"CASE WHEN k.kind = 'batch' THEN 1 END, 'undecided', 'contexto-insuficiente', 'created', {recordedAt}, {scope}, {SeededAnnotations.OpenCampaign} FROM (SELECT {kind} AS kind) k; "
        + "ALTER TABLE content.annotation ENABLE TRIGGER USER");
}
