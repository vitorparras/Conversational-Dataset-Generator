using Core.Tests.Architecture.CodeRules;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>No mechanism of suggestion reads an annotation, with a fixture that names a type of the annotation, the persistence and the table.</summary>
public sealed class SuggestionMechanismTests
{
    [Fact]
    public void SuggestionMechanismDoesNotReadAnnotations()
    {
        var files = SuggestionMechanismRules.MechanismFiles();

        var violations = SuggestionMechanismRules.Check(files);

        Assert.NotEmpty(files);
        Assert.Empty(violations);
    }

    [Fact]
    public void AMechanismThatNamesTheAnnotationIsRefused()
    {
        var fixture = SourceTree.Fixture(Path.Combine("suggestion-mechanism", "ReadsAnnotations.cs"));

        var violations = SuggestionMechanismRules.Check([fixture]);

        Assert.Equal([1, 7, 9, 11], violations.Select(violation => violation.Line));
    }
}
