using System.Text.Json.Nodes;
using Core.Annotation;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Startup;
using Core.Tests.Support.Annotation;
using Npgsql;

namespace Core.Host.Tests.Annotation;

/// <summary>
/// The start under a new version of the taxonomy: in a domain with annotations, a category redefined, gone or back with another meaning must be declared, and the refusal names it;
/// what is declared goes to the chain with the version; and a version recorded without the digests of its categories asks for one start with its own file.
/// </summary>
[Trait("Category", "Database")]
public sealed class TaxonomyChangeStartTests : IDisposable
{
    private const string Versions = "SELECT version FROM content.taxonomy_version ORDER BY id";

    private const string Declared = "SELECT concat_ws('|', item_kind, item_id, reference) FROM public.custody_event WHERE step = 'taxonomy_change_declared' ORDER BY sequence";

    private readonly string folder = Directory.CreateTempSubdirectory("zqx-taxonomy-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [DatabaseFact]
    public async Task UndeclaredRedefinitionRefusesStartNamingTheCategory()
    {
        await using var world = await AnnotatedAsync();
        Write(Redefine);

        var check = await world.StartAsync(folder);

        Assert.Equal(
            (CheckStatus.Failed,
                "nenhum domínio sobe: domínio 'zqx-domain-a', arquivo 'zqx-domain-a.json': categoria 'zqx-cat-a' mudou de definição, \"includes\" ou \"excludes\" desde a versão 'ensaio-1'; "
                + "declare-a em \"changes\" como 'esclarecida', 'redefinida' ou 'dividida'"),
            (check.Status, check.Message));
        Assert.Equal(["ensaio-1"], await world.ReadAsync(Versions));
    }

    /// <summary>The removal was declared, but what comes back under the same identifier is another category: the annotations of the first version would be read as of the new one.</summary>
    [DatabaseFact]
    public async Task RemovedCategoryThatComesBackWithAnotherMeaningRefusesStartUntilDeclared()
    {
        await using var world = await AnnotatedAsync();
        Write(file =>
        {
            file["categories"]!.AsArray().RemoveAt(2);
            file["changes"] = new JsonArray(Change("zqx-cat-b", "removida"));
        });
        Assert.Equal(CheckStatus.Passed, (await world.StartAsync(folder)).Status);

        Write(ComeBack);
        var undeclared = await world.StartAsync(folder);
        Write(file =>
        {
            ComeBack(file);
            file["changes"] = new JsonArray(Change("zqx-cat-b", "redefinida"));
        });
        var declared = await world.StartAsync(folder);

        Assert.Equal(CheckStatus.Failed, undeclared.Status);
        Assert.Contains("categoria 'zqx-cat-b' mudou de definição, \"includes\" ou \"excludes\" desde a versão 'ensaio-1'", undeclared.Message, StringComparison.Ordinal);
        Assert.Equal(CheckStatus.Passed, declared.Status);
        Assert.Equal(["ensaio-1", "ensaio-2", "ensaio-3"], await world.ReadAsync(Versions));
        Assert.Equal(["domain|1|removed/zqx-cat-b", "domain|1|redefined/zqx-cat-b"], await world.ReadAsync(Declared));

        static void ComeBack(JsonNode file) => (file["version"], file["categories"]![2]!["definition"]) = ("ensaio-3", "Terceira definição sintética de ensaio.");
    }

    [DatabaseFact]
    public async Task DeclaredChangeIsRecordedInTheChain()
    {
        await using var world = await AnnotatedAsync();
        Write(file =>
        {
            Redefine(file);
            file["categories"]!.AsArray().RemoveAt(2);
            file["changes"] = new JsonArray(Change("zqx-cat-a", "redefinida"), Change("zqx-cat-b", "removida"));
        });

        var first = await world.StartAsync(folder);
        var again = await world.StartAsync(folder);

        Assert.Equal((CheckStatus.Passed, CheckStatus.Passed), (first.Status, again.Status));
        Assert.Equal(["ensaio-1", "ensaio-2"], await world.ReadAsync(Versions));
        Assert.Equal(["domain|1|redefined/zqx-cat-a", "domain|1|removed/zqx-cat-b"], await world.ReadAsync(Declared));
    }

    [DatabaseFact]
    public async Task NewVersionWithoutAnnotationsNeedsNoDeclaration()
    {
        await using var world = await MarkingWorld.CreateAsync(RehearsalFolders.First);
        Write(Redefine);

        var check = await world.StartAsync(folder);

        Assert.Equal(CheckStatus.Passed, check.Status);
        Assert.Equal(["ensaio-1", "ensaio-2"], await world.ReadAsync(Versions));
        Assert.Empty(await world.ReadAsync(Declared));
    }

    /// <summary>The refusal says the way out, and the way out works: one start with the file of the version recorded, and then the new one is compared.</summary>
    [DatabaseFact]
    public async Task NewVersionOverOneWithoutDigestsRefusesStartNamingIt()
    {
        await using var world = await AnnotatedAsync();
        await world.ForgetTheDigestsAsync();
        Write(_ => { });

        var refused = await world.StartAsync(folder);
        var withItsOwnFile = await world.StartAsync(TaxonomyFiles.Folder);
        var compared = await world.StartAsync(folder);

        Assert.Equal(
            (CheckStatus.Failed,
                "nenhum domínio sobe: domínio 'zqx-domain-a', arquivo 'zqx-domain-a.json': a versão gravada 'ensaio-1' ainda não tem o resumo das categorias, e o domínio já tem anotação; "
                + "suba uma vez com o arquivo dela, e depois com o da versão 'ensaio-2'"),
            (refused.Status, refused.Message));
        Assert.Equal((CheckStatus.Passed, CheckStatus.Passed), (withItsOwnFile.Status, compared.Status));
        Assert.Equal(["ensaio-1", "ensaio-2"], await world.ReadAsync(Versions));
    }

    /// <summary>Every domain is compared before any is recorded: the defects of both come in the one message, and no version is written.</summary>
    [DatabaseFact]
    public async Task DefectsOfEveryDomainComeAtOnceAndNoVersionIsRecorded()
    {
        await using var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync("INSERT INTO public.domain (name) VALUES ('zqx-domain-a'), ('zqx-domain-b')");
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        Assert.Equal(CheckStatus.Passed, (await CheckOf(source, TaxonomyFiles.Folder).RunAsync(Token)).Status);
        Write(file => file["changes"] = new JsonArray(Change("zqx-cat-a", "redefinida")));
        Write(file => file["changes"] = new JsonArray(Change("zqx-cat-c", "redefinida")), "zqx-domain-b.json");

        var check = await CheckOf(source, folder).RunAsync(Token);
        Write(_ => { });
        Write(_ => { }, "zqx-domain-b.json");
        var corrected = await CheckOf(source, folder).RunAsync(Token);

        Assert.Equal(CheckStatus.Failed, check.Status);
        Assert.Contains("domínio 'zqx-domain-a', arquivo 'zqx-domain-a.json': categoria 'zqx-cat-a' está em", check.Message, StringComparison.Ordinal);
        Assert.Contains("; domínio 'zqx-domain-b', arquivo 'zqx-domain-b.json': categoria 'zqx-cat-c' está em", check.Message, StringComparison.Ordinal);
        Assert.Equal(CheckStatus.Passed, corrected.Status);
    }

    private static TaxonomyCheck CheckOf(NpgsqlDataSource source, string folder) =>
        new(CodebookParts.DomainsOf(source), folder, CodebookParts.RecorderOf(source), new TaxonomiesInForce());

    /// <summary>The world of the form under the first rehearsal, with one annotation recorded.</summary>
    private static async Task<MarkingWorld> AnnotatedAsync()
    {
        var world = await MarkingWorld.CreateAsync(RehearsalFolders.First);
        _ = await world.PostAsync(world.Item, world.Taxonomy.Label(world.Taxonomy.First));
        Assert.Equal(["1"], await world.ReadAsync("SELECT count(*)::text FROM content.annotation"));
        return world;
    }

    private static void Redefine(JsonNode file) => file["categories"]![0]!["definition"] = "Outra definição sintética de ensaio, mais estreita.";

    private static JsonObject Change(string category, string kind) => new() { ["category"] = category, ["kind"] = kind };

    /// <summary>Writes the file of the domain as the next version of the rehearsal, after the change given.</summary>
    private void Write(Action<JsonNode> change, string name = "zqx-domain-a.json")
    {
        var file = JsonNode.Parse(File.ReadAllText(Path.Combine(TaxonomyFiles.Folder, name)))!;
        file["version"] = "ensaio-2";
        change(file);
        File.WriteAllText(Path.Combine(folder, name), file.ToJsonString());
    }
}
