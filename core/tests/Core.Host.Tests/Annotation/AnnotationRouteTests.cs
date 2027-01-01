using System.Globalization;
using System.Net;
using System.Text.Json;
using Core.Host.Endpoints;
using Core.Host.Marking;
using Core.Host.Tests.Submissions;
using Core.Persistence.Tests.Fixtures;
using Core.Tests.Support.Annotation;

namespace Core.Host.Tests.Annotation;

/// <summary>
/// The recording of the annotation of a whole item behind the real gate (issue 122): the person of the annotation function, in the domain of its session, records the label the core
/// judged against the version the start loaded, with its event in the chain; a defect is named and nothing is written. Every case runs under each rehearsal taxonomy.
/// </summary>
[Trait("Category", "Database")]
public sealed class AnnotationRouteTests
{
    private const string Rows =
        "SELECT concat_ws('|', domain_id, author_id, taxonomy_version, outcome, coalesce(replace(categories, E'\\n', ','), '-'), coalesce(principal, '-'), "
        + "coalesce(principal_derived::text, '-'), coalesce(replace(axis_values, E'\\n', ','), '-'), coalesce(undecided_reason, '-'), provenance, not_independent::text) "
        + "FROM content.annotation ORDER BY id";

    private const string Events = "SELECT concat_ws('|', step, actor_person_id, item_id) FROM public.custody_event WHERE item_kind = 'annotation' ORDER BY sequence";

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task TwoCategoriesWithAPrincipalAreRecorded(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var names = world.Taxonomy;

        var (status, body) = await world.PostAsync(world.Item, names.Label(names.Last, names.First));

        Assert.Equal(HttpStatusCode.Created, status);
        var id = body.GetProperty("id").GetInt64();
        Assert.Equal((names.Last, false), (body.GetProperty("principal").GetString(), body.GetProperty("principalDerived").GetBoolean()));
        Assert.Equal([$"1|{SubmissionWorld.Person}|{names.Version}|decided|{names.First},{names.Last}|{names.Last}|false|{names.AxisValues}|-|created|false"], await world.ReadAsync(Rows));
        Assert.Equal([$"annotation_recorded|{SubmissionWorld.Person}|{id}"], await world.ReadAsync(Events));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task EachDefectIsNamed(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var names = world.Taxonomy;
        (string Label, string Defect)[] cases =
        [
            (names.Label("zqx-desconhecida"), "UnknownCategory"),
            ($$"""{"categories":["{{names.First}}","{{names.First}}"],"principals":["{{names.First}}"],{{names.Axes}}}""", "RepeatedCategory"),
            ($$"""{"categories":[],{{names.Axes}}}""", "NoCategory"),
            ($$"""{"categories":["{{names.First}}","{{names.Last}}"],{{names.Axes}}}""", "PrincipalMissing"),
            ($$"""{"categories":["{{names.First}}","{{names.Last}}"],"principals":["{{names.First}}","{{names.Last}}"],{{names.Axes}}}""", "MorePrincipals"),
            ($$"""{"categories":["{{names.First}}"],"principals":["{{names.Last}}"],{{names.Axes}}}""", "PrincipalOutside"),
            ($$"""{"categories":["{{names.First}}"],"principals":["{{names.First}}"],"axes":{"zqx-outro":"alto"} }""", "UnknownAxis"),
            ($$"""{"categories":["{{names.First}}"],"principals":["{{names.First}}"],"axes":{"{{names.Axis}}":"medio"} }""", "ValueOutsideAxis"),
            ($$"""{"categories":["{{names.First}}"],"principals":["{{names.First}}"]}""", "AxisWithoutValue"),
            ($$"""{"categories":["{{names.First}}"],"undecided":"{{names.Reason}}"}""", "UndecidedWithLabels"),
            ("{\"support\":[\"1:0\"]," + names.Label(names.First)[1..], "SupportNotAdmitted"),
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
    public async Task LabelOfTheFirstIsRefusedUnderTheSecond()
    {
        await using var first = await MarkingWorld.CreateAsync(RehearsalFolders.First);
        await using var second = await MarkingWorld.CreateAsync(RehearsalFolders.Second);

        foreach (var label in first.Taxonomy.Categories.Select(category => first.Taxonomy.Label(category)))
        {
            var (recorded, _) = await first.PostAsync(await first.AnotherItemAsync(), label);
            var (refused, body) = await second.PostAsync(second.Item, label);

            Assert.Equal(HttpStatusCode.Created, recorded);
            Assert.Equal((HttpStatusCode.UnprocessableEntity, "UnknownCategory"), (refused, body.GetProperty(MarkingEndpoint.Defect).GetString()));
        }

        Assert.Empty(await second.ReadAsync(Rows));
        Assert.Empty(await second.ReadAsync(Events));
    }

    [DatabaseFact]
    public async Task LabelOfTheNeighbourIsRefusedInTheSameInstallation()
    {
        await using var world = await MarkingWorld.CreateAsync(withTheNeighbour: true);
        var category = world.CategoriesOfTheNeighbour.Except(world.Taxonomy.Categories, StringComparer.Ordinal).First();

        var (status, body) = await world.PostAsync(world.Item, world.Taxonomy.Label(category));

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "UnknownCategory"), (status, body.GetProperty(MarkingEndpoint.Defect).GetString()));
        Assert.Empty(await world.ReadAsync(Rows));
        Assert.Empty(await world.ReadAsync(Events));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task AnnotationSaysItsTaxonomyVersion(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var names = world.Taxonomy;

        var (status, body) = await world.PostAsync(world.Item, names.Label(names.First));

        Assert.Equal((HttpStatusCode.Created, names.Version), (status, body.GetProperty("version").GetString()));
        Assert.Equal([names.Version], await world.ReadAsync("SELECT taxonomy_version FROM content.annotation"));
    }

    [DatabaseFact]
    public async Task AnnotationKeepsTheVersionItWasMadeUnderWhenAnotherComesIntoForce()
    {
        await using var world = await MarkingWorld.CreateAsync(RehearsalFolders.First);
        var first = world.Taxonomy;
        _ = await world.PostAsync(world.Item, first.Label(first.First));
        await world.BringIntoForceAsync(RehearsalFolders.Second);
        var second = world.Taxonomy;

        var (status, body) = await world.PostAsync(world.Item, second.Label(second.First));

        Assert.NotEqual(first.Version, second.Version);
        Assert.Equal((HttpStatusCode.Created, second.Version), (status, body.GetProperty("version").GetString()));
        Assert.Equal(
            [$"{first.Version}:{first.First}", $"{second.Version}:{second.First}"], await world.ReadAsync("SELECT taxonomy_version || ':' || principal FROM content.annotation ORDER BY id"));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task UndecidableWithMotiveIsRecorded(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var names = world.Taxonomy;

        var (status, body) = await world.PostAsync(world.Item, $$"""{"undecided":"{{names.Reason}}"}""");

        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("principal").ValueKind);
        Assert.Equal([$"1|{SubmissionWorld.Person}|{names.Version}|undecided|-|-|-|-|{names.Reason}|created|false"], await world.ReadAsync(Rows));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task MotiveOutsideTheListIsRefused(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);

        var (status, body) = await world.PostAsync(world.Item, """{"undecided":"zqx-motivo-inventado"}""");

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "UnknownReason"), (status, body.GetProperty(MarkingEndpoint.Defect).GetString()));
        Assert.Empty(await world.ReadAsync(Rows));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task TieRecordsTheDerivedPrincipal(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var names = world.Taxonomy;

        var (status, body) = await world.PostAsync(world.Item, $$"""{"categories":["{{names.Last}}","{{names.Child}}"],"tie":true,{{names.Axes}}}""");

        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal((names.Child, true), (body.GetProperty("principal").GetString(), body.GetProperty("principalDerived").GetBoolean()));
        Assert.Equal([$"1|{SubmissionWorld.Person}|{names.Version}|decided|{names.Child},{names.Last}|{names.Child}|true|{names.AxisValues}|-|created|false"], await world.ReadAsync(Rows));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task DomainAuthorAndVersionComeFromTheSession(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var names = world.Taxonomy;
        var label = names.Label(names.First);

        var (sent, _) = await world.PostAsync(world.Item, label[..^1] + ""","domain":2,"author":999,"version":"zqx-outra"}""");
        var (status, _) = await world.PostAsync(world.Item, label);

        Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.Created), (sent, status));
        Assert.Equal([$"1|{SubmissionWorld.Person}|{names.Version}"], await world.ReadAsync("SELECT concat_ws('|', domain_id, author_id, taxonomy_version) FROM content.annotation"));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task ItemNotAssignedToMeAnswersAsOneThatDoesNotExist(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var names = world.Taxonomy;
        var label = names.Label(names.First);
        var loose = await world.ItemNotAssignedAsync();
        var load = world.Forms.Issue(new ServedForm(SubmissionWorld.Person, SubmissionWorld.Domain, loose));

        (HttpStatusCode Status, JsonElement Body)[] answers = [await world.OpenAsync(loose), await world.PostAsync(loose, label), await world.PostWithAsync(loose, label, load)];
        (HttpStatusCode Status, JsonElement Body)[] missing = [await world.OpenAsync(999_999), await world.PostAsync(999_999, label), await world.PostAsync(999_999, label)];

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.NotFound, answer.Status));
        Assert.Equal(missing.Select(answer => (answer.Status, Detail(answer.Body))), answers.Select(answer => (answer.Status, Detail(answer.Body))));
        Assert.Empty(await world.ReadAsync(Rows));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task CorrectionOfAnItemAlreadyRecordedAnswersAsOneThatDoesNotExist(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var names = world.Taxonomy;
        var label = names.Label(names.First);
        var load = (await world.OpenAsync(world.Item)).Body.GetProperty("load").GetString();
        var (_, first) = await world.PostWithAsync(world.Item, label, load);
        var id = first.GetProperty("id").GetInt64();
        var corrects = label[..^1] + ",\"corrects\":" + id.ToString(CultureInfo.InvariantCulture) + "}";

        var (corrected, said) = await world.PostWithAsync(world.Item, corrects, load);
        var (nowhere, unknown) = await world.PostWithAsync(world.Item, label[..^1] + ",\"corrects\":999999}", load);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound, Detail(unknown)), (corrected, nowhere, Detail(said)));
        Assert.Equal(
            ["-|false"],
            await world.ReadAsync("SELECT concat_ws('|', coalesce(corrects::text, '-'), not_independent::text) FROM content.annotation ORDER BY id"));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task ItemOfAnotherDomainIsAnAddressThatDoesNotExist(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var names = world.Taxonomy;

        var (status, _) = await world.PostAsync(world.OtherItem, names.Label(names.First));

        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Empty(await world.ReadAsync(Rows));
        Assert.Empty(await world.ReadAsync(Events));
    }

    private static string? Detail(JsonElement problem) => problem.GetProperty("detail").GetString();
}
