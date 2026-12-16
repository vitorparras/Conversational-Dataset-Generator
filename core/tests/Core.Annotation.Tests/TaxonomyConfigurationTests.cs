using Core.Platform.Configuration;
using Core.Platform.Configuration.Sources;

namespace Core.Annotation.Tests;

/// <summary>The folder of the taxonomies is an absolute path, so that it does not depend on where the host was started; the migration may leave it out.</summary>
public sealed class TaxonomyConfigurationTests
{
    [Fact]
    public void RelativeFolderIsRefusedNamingTheKeyAndWhatItTakes()
    {
        var problem = Assert.Single(TaxonomyConfiguration.Refusals(Loaded("--Taxonomy:Folder=zqx-taxonomia")));

        Assert.Equal(
            "valor não aceito para 'Taxonomy:Folder': encontrado 'zqx-taxonomia'; aceitos: caminho absoluto da pasta com um arquivo <nome do domínio>.json por domínio, como /etc/cdg/taxonomia",
            problem.Describe());
    }

    [Fact]
    public void AbsoluteFolderIsAccepted()
    {
        var folder = Path.GetFullPath("zqx-taxonomia");

        var values = Loaded("--Taxonomy:Folder=" + folder);

        Assert.Empty(TaxonomyConfiguration.Refusals(values));
        Assert.Equal(folder, TaxonomyConfiguration.Folder(values));
    }

    [Fact]
    public void FolderLeftOutIsNotJudged() => Assert.Empty(TaxonomyConfiguration.Refusals(Loaded()));

    private static IReadOnlyDictionary<string, string> Loaded(params string[] arguments) =>
        ClosedConfiguration.Load(new ConfigurationSchema([TaxonomyConfiguration.SectionWhenMigrating]), new StrictArgumentsSource(arguments)).Values;
}
