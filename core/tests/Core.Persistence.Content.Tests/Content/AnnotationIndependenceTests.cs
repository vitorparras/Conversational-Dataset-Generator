using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// No annotation reaches another before the comparison, and the database is what holds it: a person reads only the annotations they wrote, the person who arbitrates reads those of an
/// item once two other people annotated it, a second pass of the same person is not independent whatever the writer declares, and a person holds one grant in force per domain.
/// </summary>
[Trait("Category", "Database")]
public sealed class AnnotationIndependenceTests
{
    private const string People =
        "INSERT INTO public.person (name, function_name) VALUES ('zqx-anotadora-b', 'Anotação'), ('zqx-arbitra', 'Arbitragem')";

    private const string Reached = "SELECT id FROM content.annotation ORDER BY id";

    // The annotations, then who the transaction acts for and the probe token once the reading is over: the reading gives back the actor it was declared with, and no token.
    private const string ReachedThenActor =
        "SELECT id FROM content.annotation ORDER BY id; SELECT current_setting('app.actor', true) || '|' || coalesce(current_setting('app.event_domain_probe', true), '')";

    private const string Marks = "SELECT id || ':' || not_independent FROM content.annotation ORDER BY id";

    private const string SecondGrant =
        "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) "
        + "SELECT id, 1, now() + interval '60 days', 'zqx-finalidade: a segunda', 'zqx-termo/2', function_name FROM public.person WHERE name = @name";

    // Only the superuser can, setting aside for the one statement the trigger that lets a grant only be revoked.
    private const string ExpireTheOther =
        "ALTER TABLE public.domain_grant DISABLE TRIGGER domain_grant_only_revoked; "
        + "UPDATE public.domain_grant g SET granted_at = now() - interval '2 days', expires_at = now() - interval '1 day' FROM public.person p "
        + "WHERE p.id = g.person_id AND p.name = 'zqx-anotadora-b' AND g.domain_id = 1; "
        + "ALTER TABLE public.domain_grant ENABLE ALWAYS TRIGGER domain_grant_only_revoked";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task AnnotationOfAnotherIsInvisibleBeforeClosing()
    {
        await using var world = await WorldAsync();
        var (first, other, arbiter, item) = (await world.PersonAsync("zqx-active"), await world.PersonAsync("zqx-anotadora-b"), await world.PersonAsync("zqx-arbitra"), await ItemAsync(world));
        var pending = await SeededAnnotations.RecordAsync(world.DataSource, 1, first, item);

        var byOther = await ReadAsync(world, other, Reached);
        var byArbiter = await ReadAsync(world, arbiter, Reached);
        var counted = await ReadAsync(world, other, "SELECT count(*) FROM content.annotation WHERE item_id = @item", ("item", item));
        var byAuthor = await ReadAsync(world, first, Reached);

        Assert.Equal((string.Empty, string.Empty, "0", $"{pending}"), (byOther, byArbiter, counted, byAuthor));
    }

    [DatabaseFact]
    public async Task ArbitrationReachesBothAfterClosing()
    {
        await using var world = await WorldAsync();
        var (first, other, arbiter, curator) =
            (await world.PersonAsync("zqx-active"), await world.PersonAsync("zqx-anotadora-b"), await world.PersonAsync("zqx-arbitra"), await world.PersonAsync("zqx-curator"));
        var (closed, twice) = (await ItemAsync(world), await ItemAsync(world, "outro texto zqx"));
        var both = $"{await SeededAnnotations.RecordAsync(world.DataSource, 1, first, closed)},{await SeededAnnotations.RecordAsync(world.DataSource, 1, other, closed, "zqx-cat-b")}";
        _ = await SeededAnnotations.RecordAsync(world.DataSource, 1, first, twice);
        _ = await SeededAnnotations.RecordAsync(world.DataSource, 1, first, twice, "zqx-cat-b");

        var byArbiter = await ReadAsync(world, arbiter, ReachedThenActor);
        var byCurator = await ReadAsync(world, curator, Reached);

        Assert.Equal(($"{both},person:{arbiter}|", string.Empty), (byArbiter, byCurator));
    }

    [DatabaseFact]
    public async Task ArbiterWhoAnnotatedTheItemDoesNotReachTheOthers()
    {
        await using var world = await WorldAsync();
        var (first, other, arbiter) = (await world.PersonAsync("zqx-active"), await world.PersonAsync("zqx-anotadora-b"), await world.PersonAsync("zqx-arbitra"));
        var item = await ItemAsync(world);
        var own = await SeededAnnotations.RecordAsync(world.DataSource, 1, arbiter, item);
        _ = await SeededAnnotations.RecordAsync(world.DataSource, 1, first, item);
        _ = await SeededAnnotations.RecordAsync(world.DataSource, 1, other, item, "zqx-cat-b");

        var byArbiter = await ReadAsync(world, arbiter, Reached);

        Assert.Equal($"{own}", byArbiter);
    }

    [DatabaseFact]
    public async Task AnnotatorReachesOnlyTheirOwn()
    {
        await using var world = await WorldAsync();
        var (first, other, item) = (await world.PersonAsync("zqx-active"), await world.PersonAsync("zqx-anotadora-b"), await ItemAsync(world));
        var ofFirst = await SeededAnnotations.RecordAsync(world.DataSource, 1, first, item);
        var ofOther = await SeededAnnotations.RecordAsync(world.DataSource, 1, other, item, "zqx-cat-b");

        var byFirst = await ReadAsync(world, first, Reached);
        var byOther = await ReadAsync(world, other, Reached);

        Assert.Equal(($"{ofFirst}", $"{ofOther}"), (byFirst, byOther));
    }

    [DatabaseFact]
    public async Task SecondPassIsMarkedNotIndependentByTheDatabase()
    {
        await using var world = await WorldAsync();
        var (first, other) = (await world.PersonAsync("zqx-active"), await world.PersonAsync("zqx-anotadora-b"));
        var (item, elsewhere) = (await ItemAsync(world), await ItemAsync(world, "outro texto zqx"));
        var pass = await SeededAnnotations.RecordAsync(world.DataSource, 1, first, item);
        var ofOther = await SeededAnnotations.RecordAsync(world.DataSource, 1, other, item, "zqx-cat-b");
        var onAnother = await SeededAnnotations.RecordAsync(world.DataSource, 1, first, elsewhere);

        var again = await SeededAnnotations.RecordAsync(world.DataSource, 1, first, item, "zqx-cat-b");

        var byFirst = await ReadAsync(world, first, Marks);
        var byOther = await ReadAsync(world, other, Marks);

        Assert.Equal(($"{pass}:false,{onAnother}:false,{again}:true", $"{ofOther}:false"), (byFirst, byOther));
    }

    [DatabaseFact]
    public async Task SecondGrantInForceIsRefusedByTheDatabase()
    {
        await using var world = await WorldAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.ScalarAsync(SecondGrant, ("name", "zqx-active")));
        await world.Database.RunAsOwnerAsync("UPDATE public.domain_grant g SET revoked_at = now() FROM public.person p WHERE p.id = g.person_id AND p.name = 'zqx-curator' AND g.domain_id = 1");
        _ = await world.ScalarAsync(SecondGrant, ("name", "zqx-curator"));
        _ = await world.AsSuperuserAsync(ExpireTheOther);
        _ = await world.ScalarAsync(SecondGrant, ("name", "zqx-anotadora-b"));

        Assert.Equal((PostgresErrorCodes.ExclusionViolation, "domain_grant_one_in_force"), (refused.SqlState, refused.ConstraintName));
        Assert.Equal(
            "zqx-active:1,zqx-anotadora-b:1,zqx-curator:1",
            await world.ScalarAsync(
                "SELECT string_agg(p.name || ':' || g.n, ',' ORDER BY p.name) FROM public.person p JOIN (SELECT person_id, count(*) AS n FROM public.domain_grant "
                + "WHERE domain_id = 1 AND revoked_at IS NULL AND expires_at > now() GROUP BY person_id) g ON g.person_id = p.id WHERE p.name IN ('zqx-active', 'zqx-anotadora-b', 'zqx-curator')"));
    }

    [DatabaseFact]
    public async Task EventDomainOfAnAnnotationIsFound()
    {
        await using var world = await WorldAsync();
        var (first, other, item) = (await world.PersonAsync("zqx-active"), await world.PersonAsync("zqx-anotadora-b"), await ItemAsync(world));
        var pending = await SeededAnnotations.RecordAsync(world.DataSource, 1, first, item);

        var found = await ReadAsync(world, other, "SELECT public.event_domain('annotation', @id)", ("id", pending));

        Assert.Equal(("1", string.Empty), (found, await ReadAsync(world, other, Reached)));
    }

    private static async Task<ContentWorld> WorldAsync()
    {
        var world = await ContentWorld.CreateAsync();
        await world.Database.RunAsOwnerAsync([People, .. SeededGrants.FollowingTheRegistry]);
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        return world;
    }

    private static Task<long> ItemAsync(ContentWorld world, string text = "texto zqx") =>
        world.Writer.AddPseudonymizedItemAsync(1, ItemTexts.PseudonymizedItem("bruto " + text, "sanitizado " + text, "pseudonimizado " + text), Token);

    // The reading as the application under the domain, in the name of the person: the query any screen or export of theirs would run, with nothing filtering the annotations of others.
    private static async Task<string> ReadAsync(ContentWorld world, long person, string query, params (string Name, object Value)[] parameters)
    {
        await using var transaction = await ContentTransaction.BeginAsync(world.DataSource, ContentActor.Person(person), 1, Token);
        await using var command = transaction.CreateCommand(query);
        foreach (var (name, value) in parameters)
        {
            _ = command.Parameters.AddWithValue(name, value);
        }

        var values = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Token);
        do
        {
            while (await reader.ReadAsync(Token))
            {
                values.Add(Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture)!);
            }
        }
        while (await reader.NextResultAsync(Token));

        return string.Join(',', values);
    }
}
