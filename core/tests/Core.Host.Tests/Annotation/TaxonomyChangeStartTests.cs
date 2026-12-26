using System.Text;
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
/// The examples of a version new, or that comes back into use after another, are looked for in the material.
/// </summary>
[Trait("Category", "Database")]
public sealed class TaxonomyChangeStartTests : IDisposable
{
    private const string Versions = "SELECT version FROM content.taxonomy_version ORDER BY id";

    private const string ReadBySystem = "SELECT count(*)::text FROM public.custody_event WHERE step LIKE '%text_read' AND actor_person_id IS NULL";

    private const string Declared = "SELECT concat_ws('|', item_kind, item_id, reference) FROM public.custody_event WHERE step = 'taxonomy_change_declared' ORDER BY sequence";

    private const string BackInUse =
        "SELECT concat_ws('|', e.actor_system, e.item_kind, e.item_id, e.reason, v.version, split_part(e.reference, '/', 4)) FROM public.custody_event e "
        + "JOIN content.taxonomy_version v ON v.domain_id = e.item_id AND e.reference LIKE 'versao/' || v.id || '/item/%' WHERE e.step = 'taxonomy_examples_checked' ORDER BY e.sequence";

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

    /// <summary>What the first version meant is still read, whole, from the database, after its file gave place to the next one.</summary>
    [DatabaseFact]
    public async Task OldDefinitionsAreReadAfterTheFileChanges()
    {
        await using var world = await MarkingWorld.CreateAsync(RehearsalFolders.First);
        var first = await File.ReadAllTextAsync(Path.Combine(TaxonomyFiles.Folder, "zqx-domain-a.json"), Token);
        Write(Redefine);

        var check = await world.StartAsync(folder);

        Assert.Equal(CheckStatus.Passed, check.Status);
        var kept = await world.ReadAsync("SELECT document FROM content.taxonomy_version ORDER BY id");
        Assert.Equal([first, await File.ReadAllTextAsync(Path.Combine(folder, "zqx-domain-a.json"), Token)], kept);
        Assert.Equal(JsonNode.Parse(first)!["categories"]![0]!["definition"]!.GetValue<string>(), DefinitionIn(kept[0]!));
        Assert.Equal("Outra definição sintética de ensaio, mais estreita.", DefinitionIn(kept[1]!));

        static string DefinitionIn(string document) => TaxonomyFile.Read(Encoding.UTF8.GetBytes(document)).Taxonomy!.Categories[0].Definition;
    }

    [DatabaseTheory]
    [InlineData("includes")]
    [InlineData("excludes")]
    public async Task TaxonomyExampleFoundInTheMaterialRefusesStartNamingTheCategory(string list)
    {
        await using var world = await MarkingWorld.CreateAsync(RehearsalFolders.First);
        _ = await world.MaterialAsync("document", "antes zqx secao unica depois");
        Write(file => file["categories"]![2]![list] = new JsonArray("zqx ausente do material", "ZQX  secao unica"));

        var refused = await world.StartAsync(folder);
        Write(file => file["categories"]![2]![list] = new JsonArray("zqx ausente do material"));
        var corrected = await world.StartAsync(folder);

        Assert.Equal(
            (CheckStatus.Failed,
                "nenhum domínio sobe: domínio 'zqx-domain-a', arquivo 'zqx-domain-a.json': a categoria 'zqx-cat-b' tem um exemplo que aparece no material; escreva outro no arquivo"),
            (refused.Status, refused.Message));
        Assert.Equal(CheckStatus.Passed, corrected.Status);
        Assert.Equal(["ensaio-1", "ensaio-2"], await world.ReadAsync(Versions));
    }

    /// <summary>The material that came in after the version was recorded holds an example of it, and the key is lost: neither is looked at by a start over the same version.</summary>
    [DatabaseFact]
    public async Task VersionAlreadyCheckedIsNotCheckedAgain()
    {
        await using var world = await MarkingWorld.CreateAsync(RehearsalFolders.First);
        _ = await world.MaterialAsync("document", "exemplo sintético zqx um");
        var before = await world.ReadAsync(ReadBySystem);
        world.Key.Lost = true;

        var again = await world.StartAsync(TaxonomyFiles.Folder);

        Assert.Equal(CheckStatus.Passed, again.Status);
        Assert.Equal(["2"], before);
        Assert.Equal(before, await world.ReadAsync(ReadBySystem));
    }

    /// <summary>What came in under the second version was looked in only for the examples of that one, so the first is not shown again before its own are looked for.</summary>
    [DatabaseFact]
    public async Task OlderVersionThatComesBackIsCheckedAgainstTheMaterialThatCameInUnderAnother()
    {
        await using var world = await MarkingWorld.CreateAsync(RehearsalFolders.First);
        Write(WithoutExamples);
        Assert.Equal(CheckStatus.Passed, (await world.StartAsync(folder)).Status);
        _ = await world.MaterialAsync("document", "antes exemplo sintético zqx um depois");

        var refused = await world.StartAsync(TaxonomyFiles.Folder);

        Assert.Equal(
            (CheckStatus.Failed,
                "nenhum domínio sobe: domínio 'zqx-domain-a', arquivo 'zqx-domain-a.json': a categoria 'zqx-cat-a' tem um exemplo que aparece no material; escreva outro no arquivo"),
            (refused.Status, refused.Message));
        Assert.Empty(await world.ReadAsync(BackInUse));
    }

    /// <summary>The last version recorded was out of use while the older one was back, and what came in meanwhile was looked in only for the examples of the older one.</summary>
    [DatabaseFact]
    public async Task LastVersionLoadedAgainIsCheckedAgainstTheMaterialThatCameInUnderTheOlderOne()
    {
        await using var world = await MarkingWorld.CreateAsync(RehearsalFolders.First);
        Write(file => file["categories"]![2]!["includes"] = new JsonArray("zqx so da segunda"));
        Assert.Equal(CheckStatus.Passed, (await world.StartAsync(folder)).Status);
        Assert.Equal(CheckStatus.Passed, (await world.StartAsync(TaxonomyFiles.Folder)).Status);
        _ = await world.MaterialAsync("document", "antes zqx so da segunda depois");

        var refused = await world.StartAsync(folder);

        Assert.Equal(
            (CheckStatus.Failed,
                "nenhum domínio sobe: domínio 'zqx-domain-a', arquivo 'zqx-domain-a.json': a categoria 'zqx-cat-b' tem um exemplo que aparece no material; escreva outro no arquivo"),
            (refused.Status, refused.Message));
        Assert.Equal([$"t|domain|1|administrative_act|ensaio-1|{world.Item}"], await world.ReadAsync(BackInUse));
    }

    /// <summary>The start that brings the version back looks once; the ones after it, with the version in use or with nothing new to look in, read no text and need no key.</summary>
    [DatabaseFact]
    public async Task VersionBackInUseIsCheckedOnlyWhenMaterialCameInSinceItsLastCheck()
    {
        await using var world = await MarkingWorld.CreateAsync(RehearsalFolders.First);
        Write(_ => { });
        Assert.Equal(CheckStatus.Passed, (await world.StartAsync(folder)).Status);
        Assert.Equal(CheckStatus.Passed, (await world.StartAsync(TaxonomyFiles.Folder)).Status);
        Assert.Equal(CheckStatus.Passed, (await world.StartAsync(folder)).Status);
        var read = await world.ReadAsync(ReadBySystem);
        world.Key.Lost = true;

        var nothingNew = await world.StartAsync(TaxonomyFiles.Folder);
        _ = await world.MaterialAsync("document", "exemplo sintético zqx um");
        var inUse = await world.StartAsync(TaxonomyFiles.Folder);
        var withMaterial = await world.StartAsync(folder);

        Assert.Equal((CheckStatus.Passed, CheckStatus.Passed, CheckStatus.Failed), (nothingNew.Status, inUse.Status, withMaterial.Status));
        Assert.Contains("a chave mestra não pôde ser lida", withMaterial.Message, StringComparison.Ordinal);
        Assert.Equal(read, await world.ReadAsync(ReadBySystem));
        string[] versions = ["ensaio-1", "ensaio-2", "ensaio-1"];
        Assert.Equal(
            versions.Select(version => $"t|domain|1|administrative_act|{version}|{world.Item}"), await world.ReadAsync(BackInUse));
    }

    /// <summary>A category withheld already is on no screen, so it does not keep the version from coming back.</summary>
    [DatabaseFact]
    public async Task CategoryWithheldAlreadyDoesNotRefuseTheVersionThatComesBack()
    {
        await using var world = await MarkingWorld.CreateAsync(RehearsalFolders.First);
        await world.WithholdAsync("exemplo sintético zqx um");
        _ = await world.MaterialAsync("document", "exemplo sintético zqx um");
        Write(WithoutExamples);
        Assert.Equal(CheckStatus.Passed, (await world.StartAsync(folder)).Status);

        var back = await world.StartAsync(TaxonomyFiles.Folder);

        Assert.Equal(CheckStatus.Passed, back.Status);
        _ = Assert.Single(await world.ReadAsync(BackInUse));
    }

    [DatabaseFact]
    public async Task NewVersionWithTheKeyLostRefusesStart()
    {
        await using var world = await MarkingWorld.CreateAsync(RehearsalFolders.First);
        world.Key.Lost = true;
        Write(_ => { });

        var check = await world.StartAsync(folder);

        Assert.Equal(CheckStatus.Failed, check.Status);
        Assert.Contains("a chave mestra não pôde ser lida, e os exemplos da taxonomia não foram procurados no material", check.Message, StringComparison.Ordinal);
        Assert.Equal(["ensaio-1"], await world.ReadAsync(Versions));
    }

    [DatabaseTheory]
    [InlineData(1, "1 item do material não abriu, e os exemplos não foram procurados nele por inteiro")]
    [InlineData(2, "2 itens do material não abriram, e os exemplos não foram procurados neles por inteiro")]
    public async Task NewVersionOverMaterialThatDoesNotOpenRefusesStartSayingOnlyHowManyItems(int items, string said)
    {
        await using var world = await MarkingWorld.CreateAsync(RehearsalFolders.First);
        var (_, written) = await world.MaterialAsync("document", items);
        await world.Submissions.Database.ExecuteAsSuperuserAsync(
            "ALTER TABLE content.item_text DISABLE TRIGGER USER; "
            + $"UPDATE content.item_text SET raw_text = set_byte(raw_text, length(raw_text) - 1, get_byte(raw_text, length(raw_text) - 1) # 1) WHERE id IN ({string.Join(", ", written)}); "
            + "ALTER TABLE content.item_text ENABLE TRIGGER USER");
        Write(_ => { });

        var check = await world.StartAsync(folder);

        Assert.Equal((CheckStatus.Failed, $"nenhum domínio sobe: domínio 'zqx-domain-a', arquivo 'zqx-domain-a.json': {said}; inicie de novo e, se continuar, confira se as chaves do domínio estão instaladas e se a cadeia de custódia está íntegra"), (check.Status, check.Message));
        Assert.Equal(["ensaio-1"], await world.ReadAsync(Versions));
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
        new(CodebookParts.DomainsOf(source), folder, CodebookParts.RecorderOf(source, new ReversalScreensWorld.MapKeySource()), new TaxonomiesInForce());

    /// <summary>The world of the form under the first rehearsal, with one annotation recorded.</summary>
    private static async Task<MarkingWorld> AnnotatedAsync()
    {
        var world = await MarkingWorld.CreateAsync(RehearsalFolders.First);
        _ = await world.PostAsync(world.Item, world.Taxonomy.Label(world.Taxonomy.First));
        Assert.Equal(["1"], await world.ReadAsync("SELECT count(*)::text FROM content.annotation"));
        return world;
    }

    private static void Redefine(JsonNode file) => file["categories"]![0]!["definition"] = "Outra definição sintética de ensaio, mais estreita.";

    private static void WithoutExamples(JsonNode file) => (file["categories"]![0]!["includes"], file["categories"]![0]!["excludes"]) = (new JsonArray(), new JsonArray());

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
