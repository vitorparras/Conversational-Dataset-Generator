using System.Globalization;
using System.Net;
using System.Text.Json;
using Core.Host.Endpoints;
using Core.Host.Marking;
using Core.Host.Tests.Submissions;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Annotation;

/// <summary>
/// The recording of the annotation of a whole item behind the real gate (issue 122): the person of the annotation function, in the domain of its session, records the label the core
/// judged against the version the start loaded, with its event in the chain; a defect is named and nothing is written.
/// </summary>
[Trait("Category", "Database")]
public sealed class AnnotationRouteTests
{
    private const string Version = "ensaio-1";

    private const string Rows =
        "SELECT concat_ws('|', domain_id, author_id, taxonomy_version, outcome, coalesce(replace(categories, E'\\n', ','), '-'), coalesce(principal, '-'), "
        + "coalesce(principal_derived::text, '-'), coalesce(replace(axis_values, E'\\n', ','), '-'), coalesce(undecided_reason, '-'), provenance, not_independent::text) "
        + "FROM content.annotation ORDER BY id";

    private const string Events = "SELECT concat_ws('|', step, actor_person_id, item_id) FROM public.custody_event WHERE item_kind = 'annotation' ORDER BY sequence";

    [DatabaseFact]
    public async Task TwoCategoriesWithAPrincipalAreRecorded()
    {
        await using var world = await MarkingWorld.CreateAsync();

        var (status, body) = await world.PostAsync(world.Item, """{"categories":["zqx-cat-b","zqx-cat-a"],"principals":["zqx-cat-b"],"axes":{"zqx-eixo":"alto"}}""");

        Assert.Equal(HttpStatusCode.Created, status);
        var id = body.GetProperty("id").GetInt64();
        Assert.Equal(("zqx-cat-b", false), (body.GetProperty("principal").GetString(), body.GetProperty("principalDerived").GetBoolean()));
        Assert.Equal([$"1|{SubmissionWorld.Person}|{Version}|decided|zqx-cat-a,zqx-cat-b|zqx-cat-b|false|zqx-eixo/alto|-|created|false"], await world.ReadAsync(Rows));
        Assert.Equal([$"annotation_recorded|{SubmissionWorld.Person}|{id}"], await world.ReadAsync(Events));
    }

    [DatabaseFact]
    public async Task EachDefectIsNamed()
    {
        await using var world = await MarkingWorld.CreateAsync();
        (string Label, string Defect)[] cases =
        [
            ("""{"categories":["zqx-cat-z"],"principals":["zqx-cat-z"],"axes":{"zqx-eixo":"alto"}}""", "UnknownCategory"),
            ("""{"categories":["zqx-cat-a","zqx-cat-a"],"principals":["zqx-cat-a"],"axes":{"zqx-eixo":"alto"}}""", "RepeatedCategory"),
            ("""{"categories":[],"axes":{"zqx-eixo":"alto"}}""", "NoCategory"),
            ("""{"categories":["zqx-cat-a","zqx-cat-b"],"axes":{"zqx-eixo":"alto"}}""", "PrincipalMissing"),
            ("""{"categories":["zqx-cat-a","zqx-cat-b"],"principals":["zqx-cat-a","zqx-cat-b"],"axes":{"zqx-eixo":"alto"}}""", "MorePrincipals"),
            ("""{"categories":["zqx-cat-a"],"principals":["zqx-cat-b"],"axes":{"zqx-eixo":"alto"}}""", "PrincipalOutside"),
            ("""{"categories":["zqx-cat-a"],"principals":["zqx-cat-a"],"axes":{"zqx-outro":"alto"}}""", "UnknownAxis"),
            ("""{"categories":["zqx-cat-a"],"principals":["zqx-cat-a"],"axes":{"zqx-eixo":"medio"}}""", "ValueOutsideAxis"),
            ("""{"categories":["zqx-cat-a"],"principals":["zqx-cat-a"]}""", "AxisWithoutValue"),
            ("""{"categories":["zqx-cat-a"],"undecided":"fora-da-taxonomia"}""", "UndecidedWithLabels"),
        ];

        foreach (var (label, defect) in cases)
        {
            var (status, body) = await world.PostAsync(world.Item, label);

            Assert.Equal((HttpStatusCode.UnprocessableEntity, defect), (status, body.GetProperty(MarkingEndpoint.Defect).GetString()));
        }

        Assert.Empty(await world.ReadAsync(Rows));
        Assert.Empty(await world.ReadAsync(Events));
    }

    [DatabaseFact]
    public async Task AnnotationSaysItsTaxonomyVersion()
    {
        await using var world = await MarkingWorld.CreateAsync();

        var (status, body) = await world.PostAsync(world.Item, """{"categories":["zqx-cat-a"],"principals":["zqx-cat-a"],"axes":{"zqx-eixo":"baixo"}}""");

        Assert.Equal((HttpStatusCode.Created, Version), (status, body.GetProperty("version").GetString()));
        Assert.Equal([Version], await world.ReadAsync("SELECT taxonomy_version FROM content.annotation"));
    }

    [DatabaseFact]
    public async Task UndecidableWithMotiveIsRecorded()
    {
        await using var world = await MarkingWorld.CreateAsync();

        var (status, body) = await world.PostAsync(world.Item, """{"undecided":"fora-da-taxonomia"}""");

        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("principal").ValueKind);
        Assert.Equal([$"1|{SubmissionWorld.Person}|{Version}|undecided|-|-|-|-|fora-da-taxonomia|created|false"], await world.ReadAsync(Rows));
    }

    [DatabaseFact]
    public async Task MotiveOutsideTheListIsRefused()
    {
        await using var world = await MarkingWorld.CreateAsync();

        var (status, body) = await world.PostAsync(world.Item, """{"undecided":"zqx-motivo-inventado"}""");

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "UnknownReason"), (status, body.GetProperty(MarkingEndpoint.Defect).GetString()));
        Assert.Empty(await world.ReadAsync(Rows));
    }

    [DatabaseFact]
    public async Task TieRecordsTheDerivedPrincipal()
    {
        await using var world = await MarkingWorld.CreateAsync();

        var (status, body) = await world.PostAsync(world.Item, """{"categories":["zqx-cat-b","zqx-cat-a1"],"tie":true,"axes":{"zqx-eixo":"alto"}}""");

        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal(("zqx-cat-a1", true), (body.GetProperty("principal").GetString(), body.GetProperty("principalDerived").GetBoolean()));
        Assert.Equal([$"1|{SubmissionWorld.Person}|{Version}|decided|zqx-cat-a1,zqx-cat-b|zqx-cat-a1|true|zqx-eixo/alto|-|created|false"], await world.ReadAsync(Rows));
    }

    [DatabaseFact]
    public async Task DomainAuthorAndVersionComeFromTheSession()
    {
        await using var world = await MarkingWorld.CreateAsync();
        const string Label = """{"categories":["zqx-cat-a"],"principals":["zqx-cat-a"],"axes":{"zqx-eixo":"alto"}}""";

        var (sent, _) = await world.PostAsync(world.Item, Label[..^1] + ""","domain":2,"author":999,"version":"zqx-outra"}""");
        var (status, _) = await world.PostAsync(world.Item, Label);

        Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.Created), (sent, status));
        Assert.Equal([$"1|{SubmissionWorld.Person}|{Version}"], await world.ReadAsync("SELECT concat_ws('|', domain_id, author_id, taxonomy_version) FROM content.annotation"));
    }

    [DatabaseFact]
    public async Task ItemNotAssignedToMeAnswersAsOneThatDoesNotExist()
    {
        await using var world = await MarkingWorld.CreateAsync();
        const string Label = """{"categories":["zqx-cat-a"],"principals":["zqx-cat-a"],"axes":{"zqx-eixo":"alto"}}""";
        var loose = await world.ItemNotAssignedAsync();
        var load = world.Forms.Issue(new ServedForm(SubmissionWorld.Person, SubmissionWorld.Domain, loose));

        (HttpStatusCode Status, JsonElement Body)[] answers = [await world.OpenAsync(loose), await world.PostAsync(loose, Label), await world.PostWithAsync(loose, Label, load)];
        (HttpStatusCode Status, JsonElement Body)[] missing = [await world.OpenAsync(999_999), await world.PostAsync(999_999, Label), await world.PostAsync(999_999, Label)];

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.NotFound, answer.Status));
        Assert.Equal(missing.Select(answer => (answer.Status, Detail(answer.Body))), answers.Select(answer => (answer.Status, Detail(answer.Body))));
        Assert.Empty(await world.ReadAsync(Rows));
    }

    [DatabaseFact]
    public async Task CorrectionPointsTheOneBeforeOnlyOnce()
    {
        await using var world = await MarkingWorld.CreateAsync();
        const string Label = """{"categories":["zqx-cat-a"],"principals":["zqx-cat-a"],"axes":{"zqx-eixo":"alto"}}""";
        var (_, first) = await world.PostAsync(world.Item, Label);
        var id = first.GetProperty("id").GetInt64();
        var corrects = Label[..^1] + ",\"corrects\":" + id.ToString(CultureInfo.InvariantCulture) + "}";

        var (corrected, _) = await world.PostAsync(world.Item, corrects);
        var (again, _) = await world.PostAsync(world.Item, corrects);
        var (nowhere, _) = await world.PostAsync(world.Item, Label[..^1] + ",\"corrects\":999999}");

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Conflict, HttpStatusCode.NotFound), (corrected, again, nowhere));
        Assert.Equal(
            ["-|false", $"{id}|true"],
            await world.ReadAsync("SELECT concat_ws('|', coalesce(corrects::text, '-'), not_independent::text) FROM content.annotation ORDER BY id"));
    }

    [DatabaseFact]
    public async Task ItemOfAnotherDomainIsAnAddressThatDoesNotExist()
    {
        await using var world = await MarkingWorld.CreateAsync();

        var (status, _) = await world.PostAsync(world.OtherItem, """{"categories":["zqx-cat-a"],"principals":["zqx-cat-a"],"axes":{"zqx-eixo":"alto"}}""");

        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Empty(await world.ReadAsync(Rows));
        Assert.Empty(await world.ReadAsync(Events));
    }

    private static string? Detail(JsonElement problem) => problem.GetProperty("detail").GetString();
}
