using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Core.Annotation;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Content.Writing;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Sessions;
using Core.Platform.Startup;
using Core.Tests.Support.Annotation;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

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

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task TwoCategoriesWithAPrincipalAreRecorded()
    {
        await using var world = await WorldAsync();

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
        await using var world = await WorldAsync();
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
        await using var world = await WorldAsync();

        var (status, body) = await world.PostAsync(world.Item, """{"categories":["zqx-cat-a"],"principals":["zqx-cat-a"],"axes":{"zqx-eixo":"baixo"}}""");

        Assert.Equal((HttpStatusCode.Created, Version), (status, body.GetProperty("version").GetString()));
        Assert.Equal([Version], await world.ReadAsync("SELECT taxonomy_version FROM content.annotation"));
    }

    [DatabaseFact]
    public async Task UndecidableWithMotiveIsRecorded()
    {
        await using var world = await WorldAsync();

        var (status, body) = await world.PostAsync(world.Item, """{"undecided":"fora-da-taxonomia"}""");

        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("principal").ValueKind);
        Assert.Equal([$"1|{SubmissionWorld.Person}|{Version}|undecided|-|-|-|-|fora-da-taxonomia|created|false"], await world.ReadAsync(Rows));
    }

    [DatabaseFact]
    public async Task MotiveOutsideTheListIsRefused()
    {
        await using var world = await WorldAsync();

        var (status, body) = await world.PostAsync(world.Item, """{"undecided":"zqx-motivo-inventado"}""");

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "UnknownReason"), (status, body.GetProperty(MarkingEndpoint.Defect).GetString()));
        Assert.Empty(await world.ReadAsync(Rows));
    }

    [DatabaseFact]
    public async Task TieRecordsTheDerivedPrincipal()
    {
        await using var world = await WorldAsync();

        var (status, body) = await world.PostAsync(world.Item, """{"categories":["zqx-cat-b","zqx-cat-a1"],"tie":true,"axes":{"zqx-eixo":"alto"}}""");

        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal(("zqx-cat-a1", true), (body.GetProperty("principal").GetString(), body.GetProperty("principalDerived").GetBoolean()));
        Assert.Equal([$"1|{SubmissionWorld.Person}|{Version}|decided|zqx-cat-a1,zqx-cat-b|zqx-cat-a1|true|zqx-eixo/alto|-|created|false"], await world.ReadAsync(Rows));
    }

    [DatabaseFact]
    public async Task DomainAuthorAndVersionComeFromTheSession()
    {
        await using var world = await WorldAsync();
        const string Label = """{"categories":["zqx-cat-a"],"principals":["zqx-cat-a"],"axes":{"zqx-eixo":"alto"}}""";

        var (sent, _) = await world.PostAsync(world.Item, Label[..^1] + ""","domain":2,"author":999,"version":"zqx-outra"}""");
        var (status, _) = await world.PostAsync(world.Item, Label);

        Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.Created), (sent, status));
        Assert.Equal([$"1|{SubmissionWorld.Person}|{Version}"], await world.ReadAsync("SELECT concat_ws('|', domain_id, author_id, taxonomy_version) FROM content.annotation"));
    }

    [DatabaseFact]
    public async Task CorrectionPointsTheOneBeforeOnlyOnce()
    {
        await using var world = await WorldAsync();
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
        await using var world = await WorldAsync();

        var (status, _) = await world.PostAsync(world.OtherItem, """{"categories":["zqx-cat-a"],"principals":["zqx-cat-a"],"axes":{"zqx-eixo":"alto"}}""");

        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Empty(await world.ReadAsync(Rows));
        Assert.Empty(await world.ReadAsync(Events));
    }

    /// <summary>
    /// The two domains of the submissions with an item each, the taxonomy of the first loaded and recorded by the check of the start from the synthetic files, and the person of the
    /// annotation granted only the first once both items are written.
    /// </summary>
    [SuppressMessage("Reliability", "CA2000", Justification = "The world takes the submissions and the host it is given and lets go of them with itself.")]
    private static async Task<World> WorldAsync()
    {
        var submissions = await SubmissionWorld.CreateAsync();
        var database = submissions.Database;
        var source = submissions.DataSource;
        await database.RunAsOwnerAsync([.. SeededBatches.Statements(SubmissionWorld.Domain, SubmissionWorld.OtherDomain)]);
        var writer = new ContentWriter(source, submissions.Content).As(ContentActor.Person(SubmissionWorld.Person));
        var items = new List<long>();
        foreach (var domain in new[] { SubmissionWorld.Domain, SubmissionWorld.OtherDomain })
        {
            var written = await writer.AddPseudonymizedItemAsync(domain, domain, ItemTexts.PseudonymizedItem("zqx-bruto", null, "zqx-pseudonimizado"), Token);
            items.Add(Assert.NotNull(written.ItemId));
        }

        await SeededGrants.RevokeAsync(database, SubmissionWorld.Person, SubmissionWorld.NameOf(SubmissionWorld.OtherDomain));
        var kept = new TaxonomiesInForce();
        var check = await new TaxonomyCheck(
                _ => Task.FromResult<IReadOnlyList<TaxonomyDomain>>([new(SubmissionWorld.Domain, SubmissionWorld.NameOf(SubmissionWorld.Domain))]), TaxonomyFiles.Folder,
                CodebookParts.RecorderOf(source), kept)
            .RunAsync(Token);
        Assert.Equal(CheckStatus.Passed, check.Status);
        var host = await SessionedHost.StartAsync(
            services => services
                .AddSingleton(provider => new OperatorAdministration(
                    new PersonRegistry(source), new PersonCredentials(source, new PasswordDerivation(1)), provider.GetRequiredService<SessionStore>(), new PersonNotices(source)))
                .AddSingleton(new DomainListing(source)).AddSingleton<DomainGrants>(new RegisteredDomainGrants(source)).AddSingleton(kept)
                .AddSingleton(new Annotations(source, TimeProvider.System)),
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                MarkingEndpoint.Map(routes);
            },
            Token);
        return new World(submissions, host, host.Sessions.Open(SubmissionWorld.Person), (items[0], items[1]));
    }

    private sealed class World(SubmissionWorld submissions, SessionedHost host, string session, (long Own, long Other) items) : IAsyncDisposable
    {
        internal long Item => items.Own;

        internal long OtherItem => items.Other;

        /// <summary>Posts the annotation of the item given, with the members of the object given after it, as the person of the session: the status, and the body read as JSON, a problem included.</summary>
        internal async Task<(HttpStatusCode Status, JsonElement Body)> PostAsync(long item, string label)
        {
            var json = "{\"item\":" + item.ToString(CultureInfo.InvariantCulture) + "," + label[1..];
            using var response = await host.PostAsync(MarkingEndpoint.Route, json, session, Token);
            var text = await response.Content.ReadAsStringAsync(Token);
            using var body = JsonDocument.Parse(text.Length == 0 ? "{}" : text);
            return (response.StatusCode, body.RootElement.Clone());
        }

        /// <summary>The first column of the rows the statement reads as the owner, inside the domain of the session, as the policy of the table asks.</summary>
        internal Task<IReadOnlyList<string>> ReadAsync(string statement) => submissions.StoredAsync(statement);

        public async ValueTask DisposeAsync()
        {
            await host.DisposeAsync();
            await submissions.DisposeAsync();
        }
    }
}
