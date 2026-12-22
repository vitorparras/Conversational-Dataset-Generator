using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Core.Annotation;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Persistence.Content;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Sessions;
using Core.Platform.Startup;
using Core.Tests.Support.Annotation;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.Host.Tests.Annotation;

/// <summary>
/// The query of the taxonomy behind the real gate and the grants of production: a function that holds a domain reads, of the domain of its session, the categories, the axes and the
/// origin the start loaded; a function with no domain, and a domain the start did not load, find nothing.
/// </summary>
[Trait("Category", "Database")]
public sealed class TaxonomyRouteTests
{
    private const string Loaded = "zqx-domain-a";
    private const string NotLoaded = "zqx-domain-b";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task AnnotatorReadsCategoriesAxesAndOriginOfTheDomainOfTheSession()
    {
        await using var world = await WorldAsync("Anotação", Loaded);

        using var response = await world.Host.GetAsync(CodebookEndpoint.Route, world.Session, encrypted: true, Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        var root = body.RootElement;
        Assert.Equal(Loaded, root.GetProperty("domain").GetProperty("name").GetString());
        Assert.Equal("zqx-domain-a.json", root.GetProperty("file").GetString());
        Assert.Matches("^[0-9a-f]{64}$", root.GetProperty("digest").GetString());
        var taxonomy = root.GetProperty("taxonomy");
        Assert.Equal("ensaio-1", taxonomy.GetProperty("version").GetString());
        Assert.Equal(
            ["zqx-cat-a/", "zqx-cat-a1/zqx-cat-a", "zqx-cat-b/"],
            taxonomy.GetProperty("categories").EnumerateArray().Select(category => category.GetProperty("id").GetString() + "/" + category.GetProperty("parent").GetString()));
        var axis = Assert.Single(taxonomy.GetProperty("axes").EnumerateArray());
        Assert.Equal("zqx-eixo", axis.GetProperty("id").GetString());
        Assert.Equal("Eixo ZQX", axis.GetProperty("label").GetString());
        Assert.Equal([("baixo", "Valor ZQX baixo"), ("alto", "Valor ZQX alto")], OptionsOf(axis.GetProperty("values")));
        Assert.Equal([("contexto-insuficiente", "Motivo ZQX do contexto"), ("fora-da-taxonomia", "Motivo ZQX de fora")], OptionsOf(taxonomy.GetProperty("undecidedReasons")));
    }

    [DatabaseFact]
    public async Task DomainTheStartDidNotLoadHasNoTaxonomy()
    {
        await using var world = await WorldAsync("Anotação", NotLoaded);

        using var response = await world.Host.GetAsync(CodebookEndpoint.Route, world.Session, encrypted: true, Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("não tem taxonomia carregada", await response.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task FunctionWithNoDomainDoesNotReachTheTaxonomy()
    {
        await using var world = await WorldAsync(PersonFunctions.Audit, granted: null);

        using var response = await world.Host.GetAsync(CodebookEndpoint.Route, world.Session, encrypted: true, Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("", await response.Content.ReadAsStringAsync(Token));
    }

    [DatabaseFact]
    public async Task DatabaseThatRefusesTheVersionsRefusesTheStartWithItsCode()
    {
        await using var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync($"INSERT INTO public.domain (name) VALUES ('{Loaded}')", "REVOKE INSERT ON content.taxonomy_version FROM app");
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);

        var check = await new TaxonomyCheck(CodebookParts.DomainsOf(source), TaxonomyFiles.Folder, CodebookParts.RecorderOf(source, new ReversalScreensWorld.MapKeySource()), new TaxonomiesInForce()).RunAsync(Token);

        Assert.Equal((CheckStatus.Failed, "nenhum domínio sobe: o banco não gravou as versões da taxonomia (SQLSTATE 42501); confira o banco e inicie de novo"), (check.Status, check.Message));
    }

    /// <summary>The start under a file that has the labels leaves the version recorded from a file without them as it was: the row never had a label to lose.</summary>
    [DatabaseFact]
    public async Task VersionRecordedBeforeTheLabelsStaysAsItWasBesideTheOneThatHasThem()
    {
        const string written = "SELECT string_agg(concat_ws('|', version, categories, axis_values, undecided_reasons), ' + ' ORDER BY id) FROM content.taxonomy_version";
        await using var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync($"INSERT INTO public.domain (name) VALUES ('{Loaded}')");
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        var old = new TaxonomyVersionRow(1, Loaded, "zqx-antes-1", new string('a', 64), "zqx-cat-a", "zqx-eixo/baixo\nzqx-eixo/alto", "contexto-insuficiente");
        Assert.Null(await new TaxonomyVersions(source).RecordAsync([old], Token));

        var check = await new TaxonomyCheck(CodebookParts.DomainsOf(source), TaxonomyFiles.Folder, CodebookParts.RecorderOf(source, new ReversalScreensWorld.MapKeySource()), new TaxonomiesInForce()).RunAsync(Token);

        Assert.Equal(CheckStatus.Passed, check.Status);
        await using var reading = await ContentTransaction.BeginAsync(source, ContentActor.Of(SystemWork.Taxonomy), 1, Token);
        await using var read = reading.CreateCommand(written);
        Assert.Equal(
            "zqx-antes-1|zqx-cat-a|zqx-eixo/baixo\nzqx-eixo/alto|contexto-insuficiente + "
                + "ensaio-1|zqx-cat-a\nzqx-cat-a/zqx-cat-a1\nzqx-cat-b|zqx-eixo/baixo\nzqx-eixo/alto|contexto-insuficiente\nfora-da-taxonomia",
            await read.ExecuteScalarAsync(Token));
    }

    private static IEnumerable<(string? Id, string? Label)> OptionsOf(JsonElement options) =>
        options.EnumerateArray().Select(option => (option.GetProperty("id").GetString(), option.GetProperty("label").GetString()));

    /// <summary>Both domains in the database, the taxonomy of the first loaded by the check of the start from the synthetic files, and a person of the function given.</summary>
    [SuppressMessage("Reliability", "CA2000", Justification = "The world takes the database, the source and the host it is given and lets go of them with itself.")]
    private static async Task<World> WorldAsync(string function, string? granted)
    {
        var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync(
            $"INSERT INTO public.domain (name) VALUES ('{Loaded}'), ('{NotLoaded}')",
            $"INSERT INTO public.person (name, function_name) VALUES ('zqx-pessoa', '{function}')");
        var source = NpgsqlDataSource.Create(database.AppConnectionString);
        var person = (await new PersonRegistry(source).IdOfAsync("zqx-pessoa", Token))!.Value;
        if (granted is not null)
        {
            await SeededGrants.GrantAsync(database, person, granted, function);
        }

        var loaded = int.Parse((await database.FirstColumnAsOwnerAsync($"SELECT id::text FROM public.domain WHERE name = '{Loaded}'"))[0], CultureInfo.InvariantCulture);
        var kept = new TaxonomiesInForce();
        var check = await new TaxonomyCheck(_ => Task.FromResult<IReadOnlyList<TaxonomyDomain>>([new(loaded, Loaded)]), TaxonomyFiles.Folder, (_, _) => Task.FromResult<string?>(null), kept)
            .RunAsync(Token);
        Assert.Equal(CheckStatus.Passed, check.Status);
        var staff = new OperatorAdministration(
            new PersonRegistry(source),
            new PersonCredentials(source, new PasswordDerivation(1)),
            new SessionStore(new SessionLifetimes(TimeSpan.FromMinutes(30), TimeSpan.FromHours(8)), TimeProvider.System),
            new PersonNotices(source));
        var host = await SessionedHost.StartAsync(
            services => services.AddSingleton(staff).AddSingleton(new DomainListing(source)).AddSingleton<DomainGrants>(new RegisteredDomainGrants(source)).AddSingleton(kept),
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                CodebookEndpoint.Map(routes);
            },
            Token);
        return new World(database, source, host, host.Sessions.Open(person));
    }

    private sealed class World(ScratchDatabase database, NpgsqlDataSource source, SessionedHost host, string session) : IAsyncDisposable
    {
        internal SessionedHost Host => host;

        internal string Session => session;

        public async ValueTask DisposeAsync()
        {
            await host.DisposeAsync();
            await source.DisposeAsync();
            await database.DisposeAsync();
        }
    }
}
