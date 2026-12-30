using System.Text.RegularExpressions;
using Core.Persistence.Content;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Opinions;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>What the files say of a campaign of the database, and what of it none of them says.</summary>
[Trait("Category", "Database")]
public sealed class ReleaseFilesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task EmptiedItemIsInNoFile()
    {
        await using var ready = await ReleaseCase.CreateAsync();
        var campaign = await ReleaseCase.ReadyAsync(ready);
        var code = (await ReleaseCase.CodesAsync(ready))[0];

        var before = await ReleaseCase.FilesAsync(ready, campaign);
        var after = await EmptiedAsync(ready, campaign);

        Assert.Contains(code, before["itens.jsonl"], StringComparison.Ordinal);
        Assert.All(after.Values, text => Assert.DoesNotContain(code, text, StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task ReasonDoesNotSayRemoval()
    {
        await using var ready = await ReleaseCase.CreateAsync();
        var files = await EmptiedAsync(ready, await ReleaseCase.ReadyAsync(ready));

        var manifest = ReleaseCase.ObjectOf(files, "manifesto.json");
        var told = manifest["fora"]!.ToJsonString() + manifest["comparacao"]!.ToJsonString() + ReleaseCase.ObjectOf(files, "campanha.json")["faltam_por_motivo"]!.ToJsonString();

        Assert.False(Regex.IsMatch(Regex.Unescape(told), "remo[vç]|exclu|apag|retir|esvazi", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)));
    }

    [DatabaseFact]
    public async Task EmptyingIsExplainedByTheCountOfTheNewerManifest()
    {
        await using var ready = await ReleaseCase.CreateAsync();
        var campaign = await ReleaseCase.ReadyAsync(ready);

        var before = ReleaseCase.ObjectOf(await ReleaseCase.FilesAsync(ready, campaign), "manifesto.json");
        var after = ReleaseCase.ObjectOf(await EmptiedAsync(ready, campaign), "manifesto.json");

        Assert.Equal((4, 3), ((int)before["itens"]!["total"]!, (int)after["itens"]!["total"]!));
        Assert.Empty(before["fora"]!.AsArray());
        var reason = Assert.Single(after["fora"]!.AsArray())!;
        Assert.Equal(("sem conteúdo disponível", 1), ((string?)reason["motivo"], (int)reason["itens"]!));
        Assert.Equal((string?)before["recorte"]!["campanha"], (string?)after["recorte"]!["campanha"]);
    }

    [DatabaseFact]
    public async Task UndecidableIsCountedAndGoesWithoutTextAndTheResolvedOneWithBothReadings()
    {
        await using var ready = await ReleaseCase.CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.AgreeAsync(0);
        _ = await ready.ReadAsync(1, ready.World.First, MeasurementCase.CategoryB);
        _ = await ready.ReadAsync(1, ready.World.Second, MeasurementCase.CategoryB);
        await ready.DivergeAsync(2, 3);
        await ReleaseCase.ArbitrateAsync(ready, undecidable: ready.Items[3]);
        await ReleaseCase.JudgeAsync(ready, campaign);
        var codes = await ReleaseCase.CodesAsync(ready);

        var files = await ReleaseCase.FilesAsync(ready, campaign);

        var undecided = ReleaseCase.LinesOf(files, "fora.jsonl");
        Assert.Equal([codes[3], codes[3]], undecided.Select(line => (string?)line["codigo"]));
        Assert.All(undecided, line => Assert.False(line.ContainsKey("texto")));
        var counted = Assert.Single(ReleaseCase.ObjectOf(files, "manifesto.json")["fora"]!.AsArray())!;
        Assert.Equal(("não decidível: contexto-insuficiente", 1), ((string?)counted["motivo"], (int)counted["itens"]!));
        Assert.DoesNotContain(codes[3], files["itens.jsonl"] + files["anotacoes.jsonl"], StringComparison.Ordinal);
        Assert.Equal(3, files.Values.Sum(text => Regex.Count(text, ReleaseCase.Text, RegexOptions.None, TimeSpan.FromSeconds(1))));

        var readings = ReleaseCase.LinesOf(files, "anotacoes.jsonl").Where(line => (string?)line["codigo"] == codes[2]).ToList();
        Assert.Equal([MeasurementCase.CategoryA, MeasurementCase.CategoryB], readings.Select(line => (string?)line["principal"]).Order(StringComparer.Ordinal));
        var resolutions = ReleaseCase.LinesOf(files, "arbitragens.jsonl");
        Assert.Equal(
            new[] { (codes[2], "other", false), (codes[3], "taxonomy_reason", true) }.OrderBy(line => line.Item1, StringComparer.Ordinal),
            resolutions.Select(line => ((string)line["codigo"]!, (string)line["motivo"]!, (bool)line["nao_decidivel"]!)));
        var resolution = resolutions.Single(line => (string?)line["codigo"] == codes[2]);
        Assert.Contains((string?)resolution["leitura_escolhida"], readings.Select(line => (string?)line["pessoa"]));
    }

    [DatabaseFact]
    public async Task ItemWhoseArbitrationChoseTheReadingThatDidNotDecideLeavesOnlyByItsReadings()
    {
        await using var ready = await ReleaseCase.CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.AgreeAsync(0);
        _ = await ready.ReadAsync(1, ready.World.First, MeasurementCase.CategoryB);
        _ = await ready.ReadAsync(1, ready.World.Second, MeasurementCase.CategoryB);
        foreach (var item in new[] { 2, 3 })
        {
            _ = await ready.ReadAsync(item, ready.World.First);
            await ReleaseCase.UndecidedByAsync(ready, ready.World.Second, ready.Items[item]);
        }

        await ReleaseCase.ChooseAsync(ready, undecided: ready.Items[3]);
        await ReleaseCase.JudgeAsync(ready, campaign);
        var codes = await ReleaseCase.CodesAsync(ready);

        var files = await ReleaseCase.FilesAsync(ready, campaign);

        Assert.Equal(codes.Take(3).Order(StringComparer.Ordinal), ReleaseCase.LinesOf(files, "itens.jsonl").Select(line => (string?)line["codigo"]).Order(StringComparer.Ordinal));
        var apart = ReleaseCase.LinesOf(files, "fora.jsonl");
        Assert.Equal([codes[3], codes[3]], apart.Select(line => (string?)line["codigo"]));
        Assert.All(apart, line => Assert.False(line.ContainsKey("texto")));
        Assert.Equal(3, files.Values.Sum(text => Regex.Count(text, ReleaseCase.Text, RegexOptions.None, TimeSpan.FromSeconds(1))));

        var manifest = ReleaseCase.ObjectOf(files, "manifesto.json");
        Assert.Equal("""[{"motivo":"não decidível: contexto-insuficiente","itens":1}]""", Regex.Unescape(manifest["fora"]!.ToJsonString()));
        Assert.Equal("""[{"categoria":"zqx-cat-a","itens":2},{"categoria":"zqx-cat-b","itens":1}]""", manifest["itens"]!["por_categoria"]!.ToJsonString());

        var resolutions = ReleaseCase.LinesOf(files, "arbitragens.jsonl").ToDictionary(line => (string)line["codigo"]!);
        Assert.All(resolutions.Values, line => Assert.False((bool)line["nao_decidivel"]!));
        var chosen = Assert.Single(apart, line => (string?)line["motivo_de_nao_decidir"] == "contexto-insuficiente");
        Assert.Equal((string?)chosen["pessoa"], (string?)resolutions[codes[3]]["leitura_escolhida"]);
        Assert.Contains(codes[3], files["campanha.json"], StringComparison.Ordinal);

        var facts = Assert.IsType<ExportFacts>(await ExportReading.ReadAsync(ready.World.Content.DataSource, 1, campaign, Token));
        Assert.Empty(facts.Items.Single(item => item.Code == codes[3]).Categories);
    }

    [DatabaseFact]
    public async Task WithdrawnExampleIsInNoFile()
    {
        await using var ready = await ReleaseCase.CreateAsync();
        var campaign = await ReleaseCase.ReadyAsync(ready);
        _ = await ready.World.Content.AsSuperuserAsync(
            "ALTER TABLE content.example_withheld DISABLE TRIGGER USER; INSERT INTO content.example_withheld (domain_id, taxonomy_version, category) VALUES (1, @version, @category); "
            + "ALTER TABLE content.example_withheld ENABLE TRIGGER USER",
            ("version", SeededAnnotations.Version),
            ("category", MeasurementCase.CategoryB));

        var files = await ReleaseCase.FilesAsync(ready, campaign);

        Assert.All(files.Values, text => Assert.DoesNotContain(ReleaseCase.ExampleOfB, text, StringComparison.Ordinal));
        Assert.Contains(ReleaseCase.ExampleOfA, files["taxonomia.json"], StringComparison.Ordinal);
        Assert.Equal("""[{"categoria":"zqx-cat-b","exemplos":1}]""", ReleaseCase.ObjectOf(files, "taxonomia.json")["exemplos_retirados"]!.ToJsonString());
    }

    [DatabaseFact]
    public async Task CampaignLeavesUnderItsOwnVersionAfterANewerOneRemovesACategory()
    {
        await using var ready = await ReleaseCase.CreateAsync();
        var campaign = await ReleaseCase.ReadyAsync(ready);
        var newer = new TaxonomyVersionRow(1, "zqx-dominio-1", "ensaio-2", new string('b', 64), MeasurementCase.CategoryB, "zqx-eixo/baixo\nzqx-eixo/alto", "contexto-insuficiente")
        {
            CategoryDigests = $"{MeasurementCase.CategoryB}={new string('2', 64)}",
            DeclaredChanges = $"removed/{MeasurementCase.CategoryA}",
        };
        Assert.Null(await new TaxonomyVersions(ready.World.Content.DataSource).RecordAsync([newer], Token));

        var files = await ReleaseCase.FilesAsync(ready, campaign);

        Assert.Equal(SeededAnnotations.Version, (string?)ReleaseCase.ObjectOf(files, "manifesto.json")["recorte"]!["taxonomia"]);
        Assert.Equal(SeededAnnotations.Version, (string?)ReleaseCase.ObjectOf(files, "taxonomia.json")["version"]);
        Assert.Equal(
            [MeasurementCase.CategoryA, MeasurementCase.CategoryB],
            ReleaseCase.ObjectOf(files, "taxonomia.json")["categories"]!.AsArray().Select(category => (string?)category!["id"]));
        Assert.Equal(4, ReleaseCase.LinesOf(files, "anotacoes.jsonl").Count(line => (string?)line["principal"] == MeasurementCase.CategoryA));
    }

    /// <summary>The files after the first item lost its content and the opinion was given again.</summary>
    private static async Task<IReadOnlyDictionary<string, string>> EmptiedAsync(MeasurementCase ready, long campaign)
    {
        await ready.EmptyAsync(0);
        Assert.Equal(OpinionOutcome.Done, await ready.IssueAsync(campaign));
        return await ReleaseCase.FilesAsync(ready, campaign);
    }
}
