using Core.Tests.Architecture.CodeRules;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>A text is sanitized on one path (contracts of phase 004), with fixtures that leave it and that keep to it.</summary>
public sealed class SanitizingPathTests
{
    private const string Fixtures = "sanitizing-path";

    [Fact]
    public void ProductionSanitizesOnlyThroughTheSanitizerTheRootBuilds()
    {
        var violations = SanitizingPathRules.Check(SourceTree.ProductionFiles());

        Assert.Empty(violations);
    }

    [Fact]
    public void AskingAStepForItsEditsAndBuildingTheSanitizerElsewhereAreRefused()
    {
        var fixture = SourceTree.Fixture(Path.Combine(Fixtures, "AroundTheSanitizer.cs"));

        var violations = SanitizingPathRules.Check([fixture]).ToList();

        Assert.Equal([7, 8, 9], violations.Select(violation => violation.Line));
    }

    [Fact]
    public void TheSanitizerAndTheRootAreAccepted()
    {
        var sanitizer = SourceTree.Fixture(Path.Combine(Fixtures, "Sanitizer.cs"));
        var root = SourceTree.Fixture(Path.Combine(Fixtures, "CompositionRoot.cs"));

        var violations = SanitizingPathRules.Check([sanitizer, root]);

        Assert.Empty(violations);
    }
}
