using Core.Persistence.Content;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;
using Npgsql;
using static Core.Persistence.Tests.Content.SeededExportRequests;
using static Core.Persistence.Tests.Content.SeededExportRuns;

namespace Core.Persistence.Tests.Content;

/// <summary>The table refuses by itself what the application would not write: a finding kept by a person, a release by who did not approve or without its own event, and any change after it.</summary>
[Trait("Category", "Database")]
public sealed class ExportFindingTableTests
{
    private const string Table = "content.export_finding";

    private const string Insert =
        "INSERT INTO content.export_finding (domain_id, request_id, files_digest, file, record, part, span_start, span_end, kind) "
        + "SELECT 1, id, repeat('a', 64), 'campanha.json', 1, 0, 0, 4, 'document' FROM content.export_request";

    private const string Release = "UPDATE content.export_finding SET released_by = @person, reason = 'amount'";

    private const string Event =
        "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
        + "SELECT @person, false, 'export_request', request_id, 'export_released', 'administrative_act', 'achado=' || id + @away || ';motivo=' || @motive FROM content.export_finding";

    private static readonly ContentActor Conductor = ContentActor.Of(SystemWork.Assignment);

    [DatabaseFact]
    public async Task FindingIsKeptOnlyByTheSystem()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ApprovedAsync(world);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAsync(ContentActor.Person(Curator), 1, Insert));
        _ = await world.InDomainAsync(Conductor, 1, Insert);

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        Assert.Equal(1L, await world.AsSuperuserInDomainAsync(1, "SELECT count(*) FROM content.export_finding"));
    }

    [DatabaseFact]
    public async Task FindingIsSeenOnlyByTheSystemAndByWhoCuratesTheDomain()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await BlockedAsync(world, await ApprovedAsync(world), Digest, Outside);
        const string Rows = "SELECT count(*) FROM content.export_finding";

        object?[] seen =
        [
            await world.InDomainAsync(Conductor, 1, Rows), await world.InDomainAsync(ContentActor.Person(Curator), 1, Rows),
            await world.InDomainAsync(ContentActor.Person(1), 1, Rows), await world.InDomainAsync(Conductor, 2, Rows)
        ];

        Assert.Equal([1L, 1L, 0L, 0L], seen);
    }

    [DatabaseFact]
    public async Task OnlyWhoReleasesAndWhyAreTheApplicationsToWrite()
    {
        await using var world = await ContentWorld.CreateAsync();

        Assert.Equal(
            "released_at=false/false,released_by=false/true,reason=false/true,span_start=true/false,item_id=true/false,files_digest=true/false",
            await world.ScalarAsync(
                "SELECT string_agg(name || '=' || has_column_privilege('app', 'content.export_finding', name, 'INSERT') || '/' || has_column_privilege('app', 'content.export_finding', name, 'UPDATE'), ',') "
                + "FROM unnest(ARRAY['released_at', 'released_by', 'reason', 'span_start', 'item_id', 'files_digest']) name"));
    }

    [DatabaseFact]
    public async Task DatabaseTakesTheReleaseOnlyFromWhoApprovedInTheirOwnName()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await BlockedAsync(world, await ApprovedAsync(world), Digest, Outside);
        var approver = await world.PersonAsync("zqx-curator-2");
        var third = await ReversalAsks.SecondCuratorAsync(world, "zqx-curator-3");

        PostgresException[] refused =
        [
            await RefusedAsync(world, ContentActor.Person(Curator), Release, Curator),
            await RefusedAsync(world, ContentActor.Person(third), Release, third),
            await RefusedAsync(world, ContentActor.Person(Curator), Release, approver),
            await RefusedAsync(world, Conductor, Release, approver),
        ];
        await ExpireAsync(world);
        var late = await RefusedAsync(world, ContentActor.Person(approver), Release, approver);

        Assert.All([.. refused, late], one => Assert.Equal((CustodyStatements.ReversalSqlState, "export_finding_by_who_approved", Table), (one.SqlState, one.ConstraintName, TableOf(one))));
    }

    [DatabaseFact]
    public async Task ReleaseIsTakenOnlyWithItsOwnEventInTheSameTransaction()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await BlockedAsync(world, await ApprovedAsync(world), Digest, Outside);
        var approver = await world.PersonAsync("zqx-curator-2");
        var actor = ContentActor.Person(approver);
        _ = await WriteAsync(world, actor, Event, approver);

        PostgresException[] refused =
        [
            await RefusedAsync(world, actor, Release, approver),
            await RefusedAsync(world, actor, $"{Release}; {Event}", approver, away: 1),
            await RefusedAsync(world, actor, $"{Release}; {Event}", approver, motive: "other"),
            await RefusedAsync(world, actor, $"{Release}; {Event.Replace("@person", "@person - 1", StringComparison.Ordinal)}", approver),
        ];
        _ = await WriteAsync(world, actor, $"{Release}; {Event}", approver);

        Assert.All(refused, one => Assert.Equal(("CE005", Table), (one.SqlState, TableOf(one))));
        Assert.True(Assert.IsType<bool>(await world.AsSuperuserInDomainAsync(1, "SELECT released_at IS NOT NULL FROM content.export_finding")));
    }

    [DatabaseFact]
    public async Task FindingNeverChangesNorGoesButWithTheEmptyingOfItsItem()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await BlockedAsync(world, await ApprovedAsync(world), Digest, Outside);
        var approver = await world.PersonAsync("zqx-curator-2");

        var moved = await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserInDomainAsync(1, "UPDATE content.export_finding SET span_end = span_end + 1"));
        _ = await WriteAsync(world, ContentActor.Person(approver), $"{Release}; {Event}", approver);
        PostgresException[] refused =
        [
            moved,
            await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserInDomainAsync(1, "UPDATE content.export_finding SET released_by = NULL, released_at = NULL, reason = NULL")),
            await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserInDomainAsync(1, "UPDATE content.export_finding SET reason = 'other'")),
            await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserInDomainAsync(1, "TRUNCATE content.export_finding")),
            await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAsync(ContentActor.Person(approver), 1, "DELETE FROM content.export_finding")),
        ];

        Assert.All(refused, one => Assert.Equal(("CE006", Table), (one.SqlState, TableOf(one))));
    }

    private static Task<PostgresException> RefusedAsync(ContentWorld world, ContentActor actor, string statement, long person, int away = 0, string motive = "amount") =>
        Assert.ThrowsAsync<PostgresException>(() => WriteAsync(world, actor, statement, person, away, motive));

    private static Task<object?> WriteAsync(ContentWorld world, ContentActor actor, string statement, long person, int away = 0, string motive = "amount") =>
        world.InDomainAsync(actor, 1, statement, ("person", person), ("away", away), ("motive", motive));

    private static string TableOf(PostgresException refused) => $"{refused.SchemaName}.{refused.TableName}";
}
