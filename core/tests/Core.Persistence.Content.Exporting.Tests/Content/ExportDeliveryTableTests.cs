using Core.Persistence.Content;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Tampering;
using Core.Persistence.Tests.Fixtures;
using Npgsql;
using static Core.Persistence.Tests.Content.SeededExportRequests;
using static Core.Persistence.Tests.Content.SeededExportRuns;

namespace Core.Persistence.Tests.Content;

/// <summary>The table refuses by itself what the application would not write: the delivery to who did not ask, without an approval, of anything but the last production, without its own event, and any change after it.</summary>
[Trait("Category", "Database")]
public sealed class ExportDeliveryTableTests
{
    private const string Insert =
        "INSERT INTO content.export_delivery (domain_id, request_id, run_id, delivered_by, mark, condition, content_digest, archive_digest) "
        + "VALUES (@domain, @request, @run, @person, @mark, @condition, @content, @archive)";

    private const string AtAMoment =
        "INSERT INTO content.export_delivery (domain_id, request_id, run_id, delivered_by, mark, condition, content_digest, archive_digest, delivered_at) "
        + "VALUES (@domain, @request, @run, @person, @mark, @condition, @content, @archive, now())";

    private const string WithEvent =
        Insert + "; INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
        + "SELECT @author, false, 'export_request', @about, 'export_delivered', 'administrative_act', replace(public.export_delivery_reference(d), @told, @said) FROM content.export_delivery d";

    // What the delivery would say, recorded in a transaction before its own.
    private const string EventAlone =
        "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
        + "VALUES (@person, false, 'export_request', @about, 'export_delivered', 'administrative_act', "
        + "'entrega=1;producao=' || @run || ';marca=' || @mark || ';conteudo=' || @content || ';arquivo=' || @archive || ';condicao=' || @condition)";

    private const string Table = "content.export_delivery";

    [DatabaseFact]
    public async Task DatabaseTakesTheDeliveryOnlyByWhoAskedInTheirOwnName()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await ReadyAsync(world);
        var approver = await world.PersonAsync("zqx-curator-2");

        PostgresException[] refused =
        [
            await RefusedAsync(world, WithEvent, row with { Person = approver }),
            await RefusedAsync(world, WithEvent, row, ContentActor.Person(approver)),
            await RefusedAsync(world, WithEvent, row, ContentActor.Of(SystemWork.Assignment)),
            await RefusedAsync(world, WithEvent, row with { Request = row.Request + 1000 }),
        ];
        await SeededGrants.ChangeAsync(world.Database, Curator, "zqx-domain-a", "Anotação");
        var notCurating = await RefusedAsync(world, WithEvent, row);

        Assert.All([.. refused, notCurating], one => Assert.Equal((CustodyStatements.ReversalSqlState, "export_delivery_by_who_asked", Table), (one.SqlState, one.ConstraintName, TableOf(one))));
    }

    [DatabaseFact]
    public async Task DatabaseTakesTheDeliveryOnlyWhileTheApprovalHolds()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await ReadyAsync(world);
        await ExpireAsync(world);

        var refused = await RefusedAsync(world, WithEvent, row);

        Assert.Equal((CustodyStatements.ReversalSqlState, "export_delivery_approved", Table), (refused.SqlState, refused.ConstraintName, TableOf(refused)));
    }

    [DatabaseFact]
    public async Task DatabaseTakesTheDeliveryOnlyOfTheLastProductionAsItWasMade()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await ReadyAsync(world);

        var otherContent = await RefusedAsync(world, WithEvent, row with { Content = Digest });
        var otherRun = await RefusedAsync(world, WithEvent, row with { Run = row.Run + 1000 });
        var later = await SendAsync(world, row.Request);
        var notTheLast = await RefusedAsync(world, WithEvent, row);
        var notReady = await RefusedAsync(world, WithEvent, row with { Run = later });

        Assert.All(
            [otherContent, otherRun, notTheLast, notReady],
            one => Assert.Equal((CustodyStatements.ReversalSqlState, "export_delivery_as_produced", Table), (one.SqlState, one.ConstraintName, TableOf(one))));
    }

    [DatabaseFact]
    public async Task DatabaseTakesNoDeliveryWhileATamperingWaitsForTheDecision()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await ReadyAsync(world);
        await TamperedAsync(world);

        var refused = await RefusedAsync(world, WithEvent, row);

        Assert.Equal((CustodyStatements.ChainBrokenSqlState, "export_delivery_tampering_decided", Table), (refused.SqlState, refused.ConstraintName, TableOf(refused)));
    }

    [DatabaseFact]
    public async Task DeliveryHasTheFormOfTheTable()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await ReadyAsync(world);
        (Row Row, string Constraint)[] cases =
        [
            (row with { Mark = "BCDFGHJKLMN" }, "export_delivery_mark_form"),
            (row with { Mark = "BCDFGHJKLMNPQ" }, "export_delivery_mark_form"),
            (row with { Mark = "ACDFGHJKLMNP" }, "export_delivery_mark_form"),
            (row with { Mark = "bcdfghjklmnp" }, "export_delivery_mark_form"),
            (row with { Condition = "Zqx um texto" }, "export_delivery_condition_form"),
            (row with { Archive = "zqx" }, "export_delivery_archive_form"),
        ];

        foreach (var (written, constraint) in cases)
        {
            var refused = await RefusedAsync(world, Insert, written);
            Assert.Equal((PostgresErrorCodes.CheckViolation, constraint), (refused.SqlState, refused.ConstraintName));
        }

        // The guards hold the content to the production before its form is looked at, so this check is reached only past them.
        var content = await Assert.ThrowsAsync<PostgresException>(
            () => world.AsSuperuserInDomainAsync(1, "ALTER TABLE content.export_delivery DISABLE TRIGGER USER; " + AtAMoment, ValuesOf(row with { Content = "zqx" })));
        Assert.Equal((PostgresErrorCodes.CheckViolation, "export_delivery_content_form"), (content.SqlState, content.ConstraintName));
    }

    [DatabaseFact]
    public async Task MarkIsOfOneDeliveryAlone()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await ReadyAsync(world);
        _ = await WriteAsync(world, WithEvent, row);

        // Of another request, with the guards off, so only the mark is what the two have in common.
        var refused = await Assert.ThrowsAsync<PostgresException>(
            () => world.AsSuperuserInDomainAsync(1, "ALTER TABLE content.export_delivery DISABLE TRIGGER USER; " + AtAMoment, ValuesOf(row with { Request = row.Request + 1000 })));

        Assert.Equal((PostgresErrorCodes.UniqueViolation, "export_delivery_mark_once"), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseFact]
    public async Task DeliveryWithoutItsEventOrWithAnotherIsRefused()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await ReadyAsync(world);
        (string Statement, Row Row)[] cases =
        [
            (Insert, row),
            (WithEvent, row with { About = row.About + 1000 }),
            (WithEvent, row with { Author = 1 }),
            (WithEvent, row with { Told = "entrega=", Said = "entrega=9" }),
            (WithEvent, row with { Told = "producao=", Said = "producao=9" }),
            (WithEvent, row with { Told = "marca=BC", Said = "marca=CB" }),
            (WithEvent, row with { Told = "conteudo=1", Said = "conteudo=2" }),
            (WithEvent, row with { Told = "arquivo=0", Said = "arquivo=1" }),
            (WithEvent, row with { Told = "zqx_restrito", Said = "zqx_livre" }),
        ];

        foreach (var (statement, written) in cases)
        {
            var refused = await RefusedAsync(world, statement, written);
            Assert.Equal((CustodyStatements.WithoutEventSqlState, Table), (refused.SqlState, TableOf(refused)));
        }
    }

    [DatabaseFact]
    public async Task EventRecordedBeforeTheDeliveryDoesNotCoverIt()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await ReadyAsync(world);
        _ = await WriteAsync(world, EventAlone, row);

        var refused = await RefusedAsync(world, Insert, row);

        Assert.Equal((CustodyStatements.WithoutEventSqlState, Table), (refused.SqlState, TableOf(refused)));
    }

    [DatabaseFact]
    public async Task DeliveryNeverChangesAndNeverGoes()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await WriteAsync(world, WithEvent, await ReadyAsync(world));

        PostgresException[] refused =
        [
            await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserInDomainAsync(1, "UPDATE content.export_delivery SET mark = 'ZZZZZZZZZZZZ'")),
            await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserInDomainAsync(1, "DELETE FROM content.export_delivery")),
            await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserInDomainAsync(1, "TRUNCATE content.export_delivery")),
        ];

        Assert.All(refused, one => Assert.Equal((CustodyStatements.BatchSqlState, Table), (one.SqlState, TableOf(one))));
        Assert.Equal(4L, await world.ScalarAsync("SELECT count(*) FROM pg_trigger WHERE tgrelid = 'content.export_delivery'::regclass AND tgname LIKE 'export_deliver%' AND tgenabled = 'A'"));
    }

    [DatabaseFact]
    public async Task MomentIsNotTheApplicationsToWriteAndNothingIsToChange()
    {
        await using var world = await ContentWorld.CreateAsync();

        Assert.Equal(
            "delivered_at=false/false,mark=true/false",
            await world.ScalarAsync(
                "SELECT string_agg(name || '=' || has_column_privilege('app', 'content.export_delivery', name, 'INSERT') || '/' || has_column_privilege('app', 'content.export_delivery', name, 'UPDATE'), ',') "
                + "FROM unnest(ARRAY['delivered_at', 'mark']) name"));
    }

    [DatabaseFact]
    public async Task OnlyWhoCuratesTheDomainReadsItsDeliveries()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await WriteAsync(world, WithEvent, await ReadyAsync(world));
        const string Count = "SELECT count(*) FROM content.export_delivery";

        Assert.Equal(
            (1L, 0L, 0L),
            (await world.InDomainAsync(ContentActor.Person(Curator), 1, Count), await world.InDomainAsync(ContentActor.Person(1), 1, Count), await world.InDomainAsync(ContentActor.Person(Curator), 2, Count)));
    }

    // Asked for, approved and produced under a seal, with what delivers it.
    private static async Task<Row> ReadyAsync(ContentWorld world)
    {
        var (request, run) = await ProducedAsync(world);
        return new Row(request, run, Curator, request);
    }

    private static Task<PostgresException> RefusedAsync(ContentWorld world, string statement, Row row, ContentActor? actor = null) =>
        Assert.ThrowsAsync<PostgresException>(() => WriteAsync(world, statement, row, actor));

    private static Task<object?> WriteAsync(ContentWorld world, string statement, Row row, ContentActor? actor = null) =>
        world.InDomainAsync(actor ?? ContentActor.Person(Curator), 1, statement, ValuesOf(row));

    private static (string Name, object Value)[] ValuesOf(Row row) =>
    [
        ("domain", 1), ("request", row.Request), ("run", row.Run), ("person", row.Person), ("mark", row.Mark), ("condition", row.Condition), ("content", row.Content), ("archive", row.Archive),
        ("about", row.About), ("author", row.Author ?? row.Person), ("told", row.Told), ("said", row.Said)
    ];

    private static string TableOf(PostgresException refused) => $"{refused.SchemaName}.{refused.TableName}";

    // The event is about the request delivered and says what the database answers, unless the case says otherwise.
    private sealed record Row(long Request, long Run, long Person, long About, string Told = "#", string Said = "#")
    {
        public long? Author { get; init; }

        public string Mark { get; init; } = Delivery.Mark;

        public string Condition { get; init; } = "zqx_restrito";

        public string Content { get; init; } = Digests.Content;

        public string Archive { get; init; } = Delivery.Archive;
    }
}
