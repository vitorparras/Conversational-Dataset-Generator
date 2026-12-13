using Core.Tests.Architecture.CodeRules;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>Every content transaction declares an actor: the domain is declared only in the content transaction, and always together with the actor.</summary>
public sealed class ContentActorTests
{
    private const string Fixture = "content-actor/NamesTheDomain.cs";
    private const string Folder = "core/src/Core.Persistence/";

    [Fact]
    public void EveryContentTransactionDeclaresAnActor()
    {
        var violations = ContentActorRules.Check(SourceTree.ProductionFiles());

        Assert.Empty(violations);
    }

    [Fact]
    public void ProductionIncludesTheContentTransaction()
    {
        var names = SourceTree.ProductionFiles().Select(file => file.FileName);

        Assert.Contains("ContentTransaction.cs", names);
    }

    [Fact]
    public void TheDomainIsNamedOnlyInTheContentTransactionPlainOrInterpolated()
    {
        var text = SourceTree.FixtureText(Fixture);

        var lines = ContentActorRules.Check([SourceFile.FromText(Folder + "Ingestion/IngestionBatches.cs", text)]).Select(violation => violation.Line).Order();

        Assert.Equal([5, 7, 9, 11, 13], lines);
    }

    [Fact]
    public void InTheContentTransactionTheDomainIsDeclaredOnlyWithTheActor()
    {
        var text = SourceTree.FixtureText(Fixture);

        var lines = ContentActorRules.Check([SourceFile.FromText(Folder + "Content/ContentTransaction.cs", text)]).Select(violation => violation.Line).Order();

        Assert.Equal([5, 9, 11, 13], lines);
    }
}
