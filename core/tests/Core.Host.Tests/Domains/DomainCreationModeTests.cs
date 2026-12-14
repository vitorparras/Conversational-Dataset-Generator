using Core.Host.Domains;
using Core.Platform.Keys;
using Core.Platform.Startup;
using Core.Tests.Support.Annotation;
using Npgsql;

namespace Core.Host.Tests.Domains;

/// <summary>
/// The create-domain mode (issue 54, CA-4) is asked for by the first argument alone, takes the name once, refuses without touching the database when it cannot go on,
/// and never prints the credential.
/// </summary>
public sealed class DomainCreationModeTests
{
    [Theory]
    [InlineData("create-domain --name x", true)]
    [InlineData("create-domain", true)]
    [InlineData("rotate-epoch", false)]
    [InlineData("--name x create-domain", false)]
    [InlineData("", false)]
    public void ModeIsAskedForByTheFirstArgumentAlone(string line, bool requested)
    {
        ArgumentNullException.ThrowIfNull(line);

        Assert.Equal(requested, DomainCreationMode.Requested(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
    }

    [Theory]
    [InlineData("create-domain --name zqx-a --Database:Host=h", "zqx-a", "--Database:Host=h")]
    [InlineData("create-domain --Database:Host=h --name zqx-a", "zqx-a", "--Database:Host=h")]
    [InlineData("create-domain --name=zqx-a", "zqx-a", "")]
    [InlineData("create-domain --name zqx-a --name zqx-b", null, "")]
    [InlineData("create-domain --name=zqx-a --name zqx-b", null, "")]
    [InlineData("create-domain --name", null, "")]
    [InlineData("create-domain --name=", null, "")]
    [InlineData("create-domain", null, "")]
    public void TheNameIsTakenOnceAndTheRestGoesToTheConfiguration(string line, string? name, string rest)
    {
        ArgumentNullException.ThrowIfNull(line);

        var (found, remaining) = DomainCreationMode.Split(line.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal((name, rest), (found, string.Join(' ', remaining)));
    }

    [Fact]
    public void ANameWithSpacesIsTakenWholeWhenTheShellKeepsItInOneArgument() =>
        Assert.Equal("domínio de teste", DomainCreationMode.Split(["create-domain", "--name", "domínio de teste"]).Name);

    [Fact]
    public async Task CustodyNotReadRefusesNamingWhyAndTouchesNothing()
    {
        await using var dataSource = NpgsqlDataSource.Create(UnreachableDatabase.WithPassword);
        using var reading = MasterKeyReading.Absent("o arquivo da chave não foi encontrado");
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exit = await DomainCreationMode.CreateAsync(dataSource, reading, "zqx-domain", new DomainCreationMode.Words(output, error));

        Assert.Equal((ExitCode.DomainCreationRefused, string.Empty), (exit, output.ToString()));
        Assert.Contains("o arquivo da chave não foi encontrado", error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" zqx-domain")]
    [InlineData("zqx-domain ")]
    public async Task ANameEmptyOrPaddedRefusesBeforeTouchingTheDatabase(string name)
    {
        await using var dataSource = NpgsqlDataSource.Create(UnreachableDatabase.WithPassword);
        using var reading = MasterKeyReading.FromBytes(new byte[MasterKey.Length], DerivationLabels.None, "teste");
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exit = await DomainCreationMode.CreateAsync(dataSource, reading, name, new DomainCreationMode.Words(output, error));

        Assert.Equal((ExitCode.DomainCreationRefused, string.Empty), (exit, output.ToString()));
        Assert.Contains("vazio nem ter espaço", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DatabaseThatCannotBeReachedFailsWithItsOwnCodeAndNeverPrintsTheCredentialNorTheName()
    {
        await using var dataSource = NpgsqlDataSource.Create(UnreachableDatabase.WithPassword);
        using var reading = MasterKeyReading.FromBytes(new byte[MasterKey.Length], DerivationLabels.None, "teste");
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exit = await DomainCreationMode.CreateAsync(dataSource, reading, "zqx-name-never-printed", new DomainCreationMode.Words(output, error));

        Assert.Equal(ExitCode.DomainCreationFailed, exit);
        Assert.DoesNotContain(UnreachableDatabase.Password, error.ToString() + output, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-name-never-printed", error.ToString() + output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("zqx-domain-c", "arquivo ausente em")]
    [InlineData("zqx/domain", "não serve de nome de arquivo")]
    public async Task DomainWithoutAFileOfItsTaxonomyIsRefusedWithoutPrintingTheName(string name, string defect)
    {
        using var error = new StringWriter();

        var refused = await DomainCreationMode.RefusedTaxonomyAsync(TaxonomyFiles.Folder, name, error);

        Assert.True(refused);
        Assert.Contains("nada foi gravado", error.ToString(), StringComparison.Ordinal);
        Assert.Contains(defect, error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(name, error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DomainWithAMalformedFileIsRefusedNamingTheDefect()
    {
        var folder = Directory.CreateTempSubdirectory("zqx-taxonomy-").FullName;
        try
        {
            await File.WriteAllTextAsync(Path.Combine(folder, "zqx-domain-c.json"), /*lang=json*/ """{"version": "ensaio-1", "colour": 1}""", TestContext.Current.CancellationToken);
            using var error = new StringWriter();

            var refused = await DomainCreationMode.RefusedTaxonomyAsync(folder, "zqx-domain-c", error);

            Assert.True(refused);
            Assert.Contains("$.colour", error.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task DomainWithAValidFileGoesOnSayingNothing()
    {
        using var error = new StringWriter();

        var refused = await DomainCreationMode.RefusedTaxonomyAsync(TaxonomyFiles.Folder, "zqx-domain-a", error);

        Assert.Equal((false, string.Empty), (refused, error.ToString()));
    }

    [Fact]
    public void TheExitCodesOfTheCreationAreDistinctFromEachOtherAndFromTheRotation() =>
        Assert.Equal(
            5,
            new[] { ExitCode.DomainLabelsMissing, ExitCode.DomainNameTaken, ExitCode.DomainCreationRefused, ExitCode.DomainCreationFailed, ExitCode.EpochRotationRefused }
                .Distinct().Count());
}
