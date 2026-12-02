using Core.Tests.Architecture.CodeRules;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>Only the rerun opens the sanitized text of the item it holds (contracts of phase 004), with fixtures that name the reading elsewhere and that keep to it.</summary>
public sealed class HeldSanitizedReadingTests
{
    private const string Fixtures = "held-sanitized-reading";

    [Fact]
    public void ProductionOpensTheHeldSanitizedTextOnlyFromTheSourceOfTheRerun()
    {
        var violations = HeldSanitizedReadingRules.Check(SourceTree.ProductionFiles());

        Assert.Empty(violations);
    }

    [Fact]
    public void NamingTheReadingOrItsStatementElsewhereIsRefused()
    {
        var fixture = SourceTree.Fixture(Path.Combine(Fixtures, "AroundTheRerun.cs"));

        var violations = HeldSanitizedReadingRules.Check([fixture]).ToList();

        Assert.Equal([7, 8, 9], violations.Select(violation => violation.Line));
    }

    [Fact]
    public void TheSourceOfTheRerunAndTheReaderAreAccepted()
    {
        var source = SourceTree.Fixture(SourceOfTheRerun(Fixtures));
        var reader = SourceTree.Fixture(Reader(Fixtures));

        var violations = HeldSanitizedReadingRules.Check([source, reader]);

        Assert.Empty(violations);
    }

    [Fact]
    public void AFileNamedAsTheSourceOfTheRerunOrTheReaderOutsideTheirFoldersIsRefused()
    {
        var source = SourceTree.Fixture(Path.Combine(Fixtures, "RerunItemSource.cs"));
        var reader = SourceTree.Fixture(Path.Combine(Fixtures, "ProtectedContentReader.cs"));

        var violations = HeldSanitizedReadingRules.Check([source, reader]);

        Assert.Equal([("ProtectedContentReader.cs", 5), ("RerunItemSource.cs", 5)], violations.Select(violation => (Path.GetFileName(violation.File), violation.Line)));
    }

    [Fact]
    public void TheSourceOfTheRerunNamingTheStatementAndTheReaderCallingTheReadingAreRefused()
    {
        var crossed = Path.Combine(Fixtures, "crossed");
        var source = SourceTree.Fixture(SourceOfTheRerun(crossed));
        var reader = SourceTree.Fixture(Reader(crossed));

        var violations = HeldSanitizedReadingRules.Check([source, reader]);

        Assert.Equal([("ProtectedContentReader.cs", 7), ("RerunItemSource.cs", 7)], violations.Select(violation => (Path.GetFileName(violation.File), violation.Line)));
    }

    [Fact]
    public void NamingTheReadingOrItsStatementInATextIsRefused()
    {
        var fixture = SourceTree.Fixture(Path.Combine(Fixtures, "ByText.cs"));

        var violations = HeldSanitizedReadingRules.Check([fixture]).ToList();

        Assert.Equal([7, 8, 9, 10], violations.Select(violation => violation.Line));
    }

    private static string SourceOfTheRerun(string fixtures) => Path.Combine(fixtures, "Core.Persistence", "Content", "Rerun", "RerunItemSource.cs");

    private static string Reader(string fixtures) => Path.Combine(fixtures, "Core.Persistence", "Content", "Reading", "ProtectedContentReader.cs");
}
