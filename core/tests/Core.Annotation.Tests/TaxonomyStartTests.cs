using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Core.Platform.Startup;
using Core.Tests.Support.Annotation;

namespace Core.Annotation.Tests;

/// <summary>
/// The taxonomy of each domain is loaded from its file before the host serves (#120, decision 0004): a file missing, malformed or incoherent refuses the start naming the file and
/// the defect (CA-1, CA-2, CA-3), one invalid domain keeps every domain down (CA-5), and once up each domain says which version, file and digest it works under (CA-4).
/// </summary>
public sealed class TaxonomyStartTests : IDisposable
{
    private const string DomainA = "zqx-domain-a";
    private const string DomainB = "zqx-domain-b";
    private const string FileA = DomainA + ".json";
    private const string AxisValues = "[{ \"id\": \"baixo\", \"label\": \"Valor ZQX baixo\" }, { \"id\": \"alto\", \"label\": \"Valor ZQX alto\" }]";
    private const string Reasons = "[{ \"id\": \"contexto-insuficiente\", \"label\": \"Motivo ZQX do contexto\" }, { \"id\": \"fora-da-taxonomia\", \"label\": \"Motivo ZQX de fora\" }]";

    private readonly string folder = Path.Combine(Path.GetTempPath(), "zqx-taxonomy-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));

    public TaxonomyStartTests()
    {
        _ = Directory.CreateDirectory(folder);
        Write(DomainA, Rehearsal(DomainA));
        Write(DomainB, Rehearsal(DomainB));
    }

    public static TheoryData<string, string> MissingMalformedOrRepeated() => new()
    {
        { "", "arquivo ausente" },
        { "{", "não é JSON" },
        { "{\n  \"version\": \"ensaio-1\",\n  zqx\n}", "não é JSON no formato da taxonomia em $ (linha 3)" },
        { "null", "o arquivo não declara uma taxonomia" },
        { Rehearsal(DomainA).Replace("\"ensaio-1\"", "null", StringComparison.Ordinal), "não é JSON no formato da taxonomia em $" },
        { $"{{ \"version\": \"ensaio-1\", \"categories\": [], \"axes\": [], \"undecided_reasons\": {Reasons} }}", "nenhuma categoria declarada" },
        { Rehearsal(DomainA).Replace("\"zqx-cat-b\"", "\"zqx-cat-a\"", StringComparison.Ordinal), "identificador de categoria repetido: 'zqx-cat-a'" },
    };

    public static TheoryData<string, string> MalformedOrRepeated() => new()
    {
        { "{", "não é JSON" },
        { Rehearsal(DomainA).Replace("\"zqx-cat-b\"", "\"zqx-cat-a\"", StringComparison.Ordinal), "identificador de categoria repetido: 'zqx-cat-a'" },
    };

    public static TheoryData<string, string> UnknownKeys() => new()
    {
        { Rehearsal(DomainA).Replace("\"axes\":", "\"axis\": [], \"axes\":", StringComparison.Ordinal), "$.axis" },
        { Rehearsal(DomainA).Replace("\"key\": \"3\"", "\"key\": \"3\", \"colour\": \"zqx\"", StringComparison.Ordinal), "$.categories[2].colour" },
    };

    public static TheoryData<string, string> AxesWithoutValues() => new()
    {
        { Rehearsal(DomainA).Replace(AxisValues, "[]", StringComparison.Ordinal), "nenhum valor do eixo 'zqx-eixo' declarado" },
        { Rehearsal(DomainA).Replace("\"axes\": [", "\"axes\": [{ \"id\": \"zqx-outro\", \"label\": \"Outro eixo ZQX\" },", StringComparison.Ordinal), "$.axes[0]" },
    };

    public static TheoryData<string, string> RepeatedOrReservedKeys() => new()
    {
        { "\"key\": \"1\"", "tecla repetida: '1', na categoria 'zqx-cat-a1'" },
        { "\"key\": \"[\"", "tecla reservada '['" },
        { "\"key\": \"]\"", "tecla reservada ']'" },
        { "\"key\": \"e\"", "tecla reservada 'e'" },
        { "\"key\": \"g\"", "tecla reservada 'g'" },
        { "\"key\": \"c\"", "tecla reservada 'c'" },
        { "\"key\": \"12\"", "tecla '12', que não é um caractere" },
        { "\"key\": \" \"", "tecla ' ', que não é um caractere" },
        { "\"key\": \"\"", "tecla '', que não é um caractere" },
    };

    public static TheoryData<string, string, string> Incoherent() => new()
    {
        { "\"parent\": \"zqx-cat-a\"", "\"parent\": \"zqx-cat-b\"", "categoria 'zqx-cat-a1' com pai 'zqx-cat-b' que não foi declarado antes dela" },
        { "\"parent\": \"zqx-cat-a\"", "\"parent\": \"zqx-cat-a1\"", "categoria 'zqx-cat-a1' com pai 'zqx-cat-a1'" },
        { "\"label\": \"Categoria ZQX B\"", "\"label\": \" \"", "categoria 'zqx-cat-b' sem rótulo ou sem definição" },
        { "\"definition\": \"Outra definição sintética de ensaio.\"", "\"definition\": \"\"", "categoria 'zqx-cat-b' sem rótulo ou sem definição" },
        { Reasons, "[]", "nenhum motivo de não decidir declarado" },
        { "\"id\": \"fora-da-taxonomia\"", "\"id\": \"contexto-insuficiente\"", "repetido: 'contexto-insuficiente'" },
        { "\"id\": \"alto\"", "\"id\": \"baixo\"", "repetido: 'baixo'" },
        { "\"axes\": [", "\"axes\": [{ \"id\": \"zqx-eixo\", \"label\": \"Outro eixo ZQX\", \"values\": [{ \"id\": \"baixo\", \"label\": \"Valor ZQX baixo\" }] },", "identificador de eixo repetido: 'zqx-eixo'" },
        { "\"id\": \"zqx-cat-b\"", "\"id\": \"Zqx-cat-b\"", "categoria 'Zqx-cat-b' fora da forma" },
        { "\"id\": \"zqx-cat-b\"", $"\"id\": \"{new string('z', 65)}\"", "fora da forma" },
        { "\"id\": \"zqx-cat-b\"", "\"id\": \"-zqx-cat-b\"", "categoria '-zqx-cat-b' fora da forma" },
        { "\"id\": \"zqx-cat-b\"", "\"id\": \"\"", "categoria '' fora da forma" },
        { "\"id\": \"zqx-cat-b\"", "\"id\": \"zqx cat b\"", "categoria 'zqx cat b' fora da forma" },
        { "\"id\": \"zqx-cat-b\"", "\"id\": \"zqx-cat-b\\n\"", "categoria 'zqx-cat-b\n' fora da forma" },
        { "\"version\": \"ensaio-1\"", "\"version\": \"ensaio-1\\n\"", "versão 'ensaio-1\n' fora da forma" },
        { "\"version\": \"ensaio-1\"", "\"version\": \"ensaio/1\"", "versão 'ensaio/1' fora da forma" },
        { "{ \"id\": \"alto\", \"label\": \"Valor ZQX alto\" }", "null", "null no lugar" },
        { "\"categories\": [", "\"categories\": [null,", "null no lugar" },
        { "[\"exemplo sintético zqx um\"]", "[null]", "null no lugar" },
        { "[\"exemplo sintético zqx dois\"]", "[null]", "null no lugar" },
        { "\"axes\": [", "\"axes\": [null,", "null no lugar" },
        { "\"undecided_reasons\": [", "\"undecided_reasons\": [null,", "null no lugar" },
        { "\"Valor ZQX alto\"", "\"Valor ZQX baixo\"", "rótulo de valor do eixo 'zqx-eixo' repetido: 'Valor ZQX baixo', em 'alto'" },
        { "\"Motivo ZQX de fora\"", "\"Motivo ZQX do contexto\"", "rótulo de motivo de não decidir repetido: 'Motivo ZQX do contexto', em 'fora-da-taxonomia'" },
        { "\"Valor ZQX alto\"", "\" Valor ZQX baixo \"", "rótulo de valor do eixo 'zqx-eixo' repetido: ' Valor ZQX baixo ', em 'alto'" },
        { "\"Valor ZQX alto\"", "\"VALOR ZQX BAIXO\"", "rótulo de valor do eixo 'zqx-eixo' repetido: 'VALOR ZQX BAIXO', em 'alto'" },
        { "\"Motivo ZQX de fora\"", "\" MOTIVO ZQX do contexto\"", "rótulo de motivo de não decidir repetido: ' MOTIVO ZQX do contexto', em 'fora-da-taxonomia'" },
    };

    public static TheoryData<string, string, string> WithoutLabel() => new()
    {
        { "\"label\": \"Categoria ZQX B\",", "", "categoria 'zqx-cat-b' sem rótulo ou sem definição" },
        { "\"label\": \"Eixo ZQX\",", "", "eixo 'zqx-eixo' sem rótulo" },
        { ", \"label\": \"Valor ZQX alto\"", "", "valor do eixo 'zqx-eixo' 'alto' sem rótulo" },
        { ", \"label\": \"Motivo ZQX de fora\"", "", "motivo de não decidir 'fora-da-taxonomia' sem rótulo" },
        { "\"label\": \"Eixo ZQX\"", "\"label\": \" \"", "eixo 'zqx-eixo' sem rótulo" },
        { "\"label\": \"Valor ZQX alto\"", "\"label\": \" \"", "valor do eixo 'zqx-eixo' 'alto' sem rótulo" },
        { "\"label\": \"Motivo ZQX de fora\"", "\"label\": \" \"", "motivo de não decidir 'fora-da-taxonomia' sem rótulo" },
        { "\"label\": \"Categoria ZQX B\"", "\"label\": null", "categoria 'zqx-cat-b' sem rótulo ou sem definição" },
        { "\"label\": \"Eixo ZQX\"", "\"label\": null", "eixo 'zqx-eixo' sem rótulo" },
        { "\"label\": \"Valor ZQX alto\"", "\"label\": null", "valor do eixo 'zqx-eixo' 'alto' sem rótulo" },
        { "\"label\": \"Motivo ZQX de fora\"", "\"label\": null", "motivo de não decidir 'fora-da-taxonomia' sem rótulo" },
        { AxisValues, "[{ \"id\": \"baixo\", \"label\": null }, { \"id\": \"alto\", \"label\": null }]", "valor do eixo 'zqx-eixo' 'alto' sem rótulo" },
        { AxisValues, "[\"baixo\", \"alto\"]", "$.axes[0].values[0]" },
        { Reasons, "[\"contexto-insuficiente\"]", "$.undecided_reasons[0]" },
    };

    [Theory]
    [MemberData(nameof(MissingMalformedOrRepeated))]
    public async Task MissingMalformedOrRepeatedTaxonomyRefusesStartNamingFileAndDefect(string content, string defect)
    {
        if (content.Length == 0)
        {
            File.Delete(Path.Combine(folder, FileA));
        }
        else
        {
            Write(DomainA, content);
        }

        await AssertRefusedAsync($"domínio '{DomainA}', arquivo '{FileA}'", defect);
    }

    [Fact]
    public async Task MissingFileIsRefusedWithoutThePathOfTheFolder()
    {
        File.Delete(Path.Combine(folder, FileA));

        var (result, _, _) = await RunAsync(DomainA);

        Assert.Contains("arquivo ausente", result.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(folder, result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MissingFolderIsRefusedAsAMissingFile()
    {
        Directory.Delete(folder, recursive: true);

        var (result, _, _) = await RunAsync(DomainA);
        _ = Directory.CreateDirectory(folder);

        Assert.Equal(CheckStatus.Failed, result.Status);
        Assert.Contains("arquivo ausente", result.Message, StringComparison.Ordinal);
    }

    // A folder in the place of the file is refused as a file this process may not read, on every system and whoever runs the test.
    [Fact]
    public async Task FileWithoutPermissionToReadRefusesStartAndSaysSo()
    {
        File.Delete(Path.Combine(folder, FileA));
        _ = Directory.CreateDirectory(Path.Combine(folder, FileA));

        await AssertRefusedAsync($"domínio '{DomainA}', arquivo '{FileA}'", "o arquivo não pôde ser lido; confira a permissão de leitura dele");
    }

    [Fact]
    public async Task FileHeldByAnotherProgramRefusesStartAndSaysSo()
    {
        await using var held = new FileStream(Path.Combine(folder, FileA), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        await AssertRefusedAsync($"domínio '{DomainA}', arquivo '{FileA}'", "o arquivo não pôde ser lido");
    }

    [Fact]
    public async Task FileWithAByteOrderMarkIsRefusedForTheMark()
    {
        await File.WriteAllTextAsync(Path.Combine(folder, FileA), Rehearsal(DomainA), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), TestContext.Current.CancellationToken);

        await AssertRefusedAsync(FileA, "o arquivo começa com a marca de ordem de bytes (BOM); grave UTF-8 sem ela");
    }

    /// <summary>The database keeps the file as text, so a byte that no text has is refused before it is read as another character.</summary>
    [Fact]
    public async Task FileWithAByteThatIsNotTextIsRefused()
    {
        var content = Encoding.UTF8.GetBytes(Rehearsal(DomainA));
        content[Rehearsal(DomainA).IndexOf("\"definition\": \"", StringComparison.Ordinal) + "\"definition\": \"".Length] = 0xFF;
        await File.WriteAllBytesAsync(Path.Combine(folder, FileA), content, TestContext.Current.CancellationToken);

        await AssertRefusedAsync(FileA, "o arquivo não é JSON no formato da taxonomia");
    }

    [Theory]
    [MemberData(nameof(UnknownKeys))]
    public async Task UnknownKeyRefusesStartAndIsNamed(string content, string key)
    {
        Write(DomainA, content);

        await AssertRefusedAsync(FileA, key);
    }

    [Fact]
    public async Task RepeatedPropertyRefusesStart()
    {
        Write(DomainA, Rehearsal(DomainA).Replace("\"axes\":", "\"version\": \"ensaio-2\", \"axes\":", StringComparison.Ordinal));

        await AssertRefusedAsync(FileA, "$.version");
    }

    [Theory]
    [MemberData(nameof(AxesWithoutValues))]
    public async Task AxisWithoutValuesRefusesStart(string content, string defect)
    {
        Write(DomainA, content);

        await AssertRefusedAsync(FileA, defect);
    }

    [Fact]
    public async Task EmptyListOfAxesIsADomainWithNoDimension()
    {
        var (result, inForce, _) = await RunAsync(DomainB);

        Assert.Equal(CheckStatus.Passed, result.Status);
        Assert.Empty(inForce.Of(1)!.Taxonomy.Axes);
    }

    [Theory]
    [MemberData(nameof(MalformedOrRepeated))]
    public async Task OneInvalidDomainKeepsEveryDomainDown(string content, string defect)
    {
        Write(DomainB, content);

        var (result, inForce, recorded) = await RunAsync(DomainA, DomainB);

        Assert.Equal(CheckStatus.Failed, result.Status);
        Assert.Contains($"arquivo '{DomainB}.json'", result.Message, StringComparison.Ordinal);
        Assert.Contains(defect, result.Message, StringComparison.Ordinal);
        Assert.Null(recorded);
        Assert.Null(inForce.Of(1));
        Assert.Null(inForce.Of(2));
    }

    [Fact]
    public async Task RefusedRecordingKeepsEveryDomainDownAndSaysWhy()
    {
        var (result, inForce, _) = await RunAsync([DomainA, DomainB], "versão 'ensaio-1' já carregada com outro conteúdo");

        Assert.Equal(CheckStatus.Failed, result.Status);
        Assert.Contains("versão 'ensaio-1' já carregada com outro conteúdo", result.Message, StringComparison.Ordinal);
        Assert.Null(inForce.Of(1));
    }

    [Theory]
    [MemberData(nameof(RepeatedOrReservedKeys))]
    public async Task RepeatedOrReservedKeyRefusesStart(string key, string defect)
    {
        Write(DomainA, Rehearsal(DomainA).Replace("\"key\": \"2\"", key, StringComparison.Ordinal));

        await AssertRefusedAsync(FileA, defect);
    }

    [Theory]
    [MemberData(nameof(Incoherent))]
    [MemberData(nameof(WithoutLabel))]
    public async Task IncoherentTaxonomyRefusesStartNamingTheDefect(string found, string replacement, string defect)
    {
        Write(DomainA, Rehearsal(DomainA).Replace(found, replacement, StringComparison.Ordinal));

        await AssertRefusedAsync(FileA, defect);
    }

    [Fact]
    public async Task IdentifierOfSixtyFourCharactersIsAccepted()
    {
        Write(DomainA, Rehearsal(DomainA).Replace("\"id\": \"zqx-cat-b\"", $"\"id\": \"{new string('z', 64)}\"", StringComparison.Ordinal));

        var (result, _, _) = await RunAsync(DomainA);

        Assert.Equal(CheckStatus.Passed, result.Status);
    }

    [Fact]
    public async Task IdentifierWithADotAndAnUnderscoreIsAccepted()
    {
        Write(DomainA, Rehearsal(DomainA).Replace("\"id\": \"zqx-cat-b\"", "\"id\": \"zqx.cat_b\"", StringComparison.Ordinal));

        var (_, inForce, _) = await RunAsync(DomainA);

        Assert.Equal("zqx.cat_b", inForce.Of(1)!.Taxonomy.Categories[2].Id);
    }

    [Fact]
    public async Task LabelMayBeTheSameInAnotherList()
    {
        Write(DomainA, Rehearsal(DomainA)
            .Replace("\"axes\": [", $"\"axes\": [{{ \"id\": \"zqx-outro\", \"label\": \"Eixo ZQX\", \"values\": {AxisValues} }},", StringComparison.Ordinal)
            .Replace("\"Motivo ZQX de fora\"", "\"Valor ZQX alto\"", StringComparison.Ordinal));

        var (result, _, _) = await RunAsync(DomainA);

        Assert.Equal(CheckStatus.Passed, result.Status);
    }

    [Fact]
    public async Task EveryDefectOfEveryDomainIsNamedInTheSameRefusal()
    {
        File.Delete(Path.Combine(folder, FileA));
        Write(DomainB, "null");

        var (result, _, _) = await RunAsync(DomainA, DomainB);

        Assert.Equal(
            ("Taxonomy", $"nenhum domínio sobe: domínio '{DomainA}', arquivo '{FileA}': arquivo ausente; domínio '{DomainB}', arquivo '{DomainB}.json': o arquivo não declara uma taxonomia"),
            (result.Name, result.Message));
    }

    [Fact]
    public async Task DatabaseWithoutDomainsStartsAndSaysSo()
    {
        var (result, _, _) = await RunAsync();

        Assert.Equal((CheckStatus.Passed, "nenhum domínio no banco"), (result.Status, result.Message));
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("zqx/domain")]
    [InlineData("/zqx")]
    [InlineData("zqx\\domain")]
    [InlineData("\\zqx")]
    [InlineData("zqx\0domain")]
    [InlineData("\0zqx")]
    public async Task DomainWhoseNameCannotBeAFileIsRefusedForTheName(string domain)
    {
        var (result, _, _) = await RunAsync(domain);

        Assert.Equal((CheckStatus.Failed, $"nenhum domínio sobe: domínio '{domain}', arquivo '-': o nome do domínio não serve de nome de arquivo"), (result.Status, result.Message));
    }

    [Theory]
    [InlineData("zqx-domain-c")]
    [InlineData("zqx/domain")]
    [InlineData("..")]
    public async Task DomainWithoutFileRefusesStartNamingIt(string domain)
    {
        var (result, _, _) = await RunAsync(DomainA, domain);

        Assert.Equal(CheckStatus.Failed, result.Status);
        Assert.Contains($"domínio '{domain}'", result.Message, StringComparison.Ordinal);
        Assert.Equal(TaxonomyConfiguration.FolderPath, result.ExpectedSource);
    }

    /// <summary>The digest is of the bytes of the file, so the text kept beside it goes back to the same bytes, whatever the end of line.</summary>
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public async Task DocumentInForceIsTheFileByteByByte(string endOfLine)
    {
        Write(DomainA, Rehearsal(DomainA).ReplaceLineEndings(endOfLine) + endOfLine);

        var (_, inForce, _) = await RunAsync(DomainA, DomainB);

        Assert.Equal(await File.ReadAllBytesAsync(Path.Combine(folder, FileA), TestContext.Current.CancellationToken), Encoding.UTF8.GetBytes(inForce.Of(1)!.Document));
    }

    [Fact]
    public async Task TaxonomyInForceSaysVersionFileAndDigest()
    {
        var digest = await DigestAsync(FileA);

        var (result, inForce, recorded) = await RunAsync(DomainA, DomainB);

        Assert.Equal(CheckStatus.Passed, result.Status);
        Assert.Equal(
            $"taxonomia em vigor: {DomainA}=ensaio-1 ({FileA}, sha256 {digest}), {DomainB}={inForce.Of(2)!.Taxonomy.Version} ({DomainB}.json, sha256 {await DigestAsync(DomainB + ".json")})",
            result.Message);
        var a = inForce.Of(1)!;
        Assert.Equal((DomainA, "ensaio-1", FileA, digest), (a.Domain.Name, a.Taxonomy.Version, a.File, a.Digest));
        Assert.Equal(["zqx-cat-a", "zqx-cat-a1", "zqx-cat-b"], a.Taxonomy.Categories.Select(category => category.Id));
        Assert.Equal([null, "zqx-cat-a", null], a.Taxonomy.Categories.Select(category => category.Parent));
        Assert.Equal(["1", "2", "3"], a.Taxonomy.Categories.Select(category => category.Key));
        Assert.Equal(["baixo", "alto"], Assert.Single(a.Taxonomy.Axes, axis => axis.Id == "zqx-eixo").Values.Select(value => value.Id));
        Assert.Equal(["contexto-insuficiente", "fora-da-taxonomia"], a.Taxonomy.UndecidedReasons.Select(reason => reason.Id));
        Assert.Equal("zqx-cat-c", Assert.Single(inForce.Of(2)!.Taxonomy.Categories).Id);
        Assert.Equal([DomainA, DomainB], recorded!.Select(taxonomy => taxonomy.Domain.Name));
        Assert.Null(inForce.Of(3));
    }

    [Fact]
    public async Task SecondRehearsalStartsAndIsTheTaxonomyInForce()
    {
        var (_, before, _) = await RunAsync(DomainA);
        var first = before.Of(1)!.Taxonomy;
        Write(DomainA, Rehearsal(DomainA, RehearsalFolders.Second));

        var (result, inForce, _) = await RunAsync(DomainA);

        Assert.Equal(CheckStatus.Passed, result.Status);
        var second = inForce.Of(1)!.Taxonomy;
        Assert.Equal("zqx-segunda-1", second.Version);
        Assert.Equal(["zqx-tipo-n", "zqx-tipo-m", "zqx-tipo-m1", "zqx-tipo-k", "zqx-tipo-j"], second.Categories.Select(category => category.Id));
        Assert.Equal(["zqx-escala", "zqx-tom"], second.Axes.Select(axis => axis.Id));
        Assert.NotEqual(first.Categories.Count, second.Categories.Count);
        Assert.Empty(first.Categories.Select(category => category.Id).Intersect(second.Categories.Select(category => category.Id)));
        Assert.Empty(first.Axes.Select(axis => axis.Id).Intersect(second.Axes.Select(axis => axis.Id)));
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private static string Rehearsal(string domain, string folder = RehearsalFolders.First) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, folder, domain + ".json"));

    private async Task<string> DigestAsync(string file) =>
        Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(Path.Combine(folder, file), TestContext.Current.CancellationToken)));

    private void Write(string domain, string content) => File.WriteAllText(Path.Combine(folder, domain + ".json"), content);

    private async Task AssertRefusedAsync(string named, string defect)
    {
        var (result, inForce, recorded) = await RunAsync(DomainA, DomainB);

        Assert.Equal(CheckStatus.Failed, result.Status);
        Assert.Contains(named, result.Message, StringComparison.Ordinal);
        Assert.Contains(defect, result.Message, StringComparison.Ordinal);
        Assert.Null(recorded);
        Assert.Null(inForce.Of(2));
    }

    private Task<(CheckResult Result, TaxonomiesInForce InForce, IReadOnlyList<TaxonomyInForce>? Recorded)> RunAsync(params string[] domains) => RunAsync(domains, refusal: null);

    private async Task<(CheckResult Result, TaxonomiesInForce InForce, IReadOnlyList<TaxonomyInForce>? Recorded)> RunAsync(string[] domains, string? refusal)
    {
        var inForce = new TaxonomiesInForce();
        IReadOnlyList<TaxonomyInForce>? recorded = null;
        IReadOnlyList<TaxonomyDomain> listed = [.. domains.Select((name, index) => new TaxonomyDomain(index + 1, name))];
        var check = new TaxonomyCheck(
            _ => Task.FromResult(listed),
            folder,
            (loaded, _) =>
            {
                recorded = loaded;
                return Task.FromResult(refusal);
            },
            inForce);

        var result = await check.RunAsync(TestContext.Current.CancellationToken);
        return (result, inForce, refusal is null ? recorded : null);
    }
}
