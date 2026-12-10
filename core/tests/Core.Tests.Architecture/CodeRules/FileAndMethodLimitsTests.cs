namespace Core.Tests.Architecture.CodeRules;

/// <summary>
/// Production files keep one public type and no tuple in a public signature; the size limits are reported, not
/// enforced. One fixture breaks each limit.
/// </summary>
public sealed class FileAndMethodLimitsTests
{
    [Fact]
    public void ProductionFilesRespectTheFileRules()
    {
        var violations = SourceTree.ProductionFiles().SelectMany(FileLimits.Check);

        Assert.Empty(violations);
    }

    [Fact]
    public void ProductionSizesAreReportedAgainstTheLimits()
    {
        var files = SourceTree.ProductionFiles();

        Violation[] violations = [.. files.SelectMany(FileLimits.CheckLength), .. files.SelectMany(MethodLimits.Check)];

        SizeReport.Write(violations, Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY"));

        Assert.NotEmpty(files);
        Assert.All(violations, violation => Assert.Contains(files, file => file.Path == violation.File));
    }

    [Fact]
    public void SizeReportListsEachViolationInTheJobSummary()
    {
        using var scratch = ScratchDirectory.Create();
        var summary = Path.Combine(scratch.Path, "summary.md");

        SizeReport.Write([new Violation("Big.cs", 1, "file has 251 lines; the limit is 250")], summary);

        var written = File.ReadAllText(summary);
        Assert.Contains("- `Big.cs:1 file has 251 lines; the limit is 250`", written, StringComparison.Ordinal);
    }

    [Fact]
    public void FileOverTwoHundredAndFiftyLinesPassesTheFileRules()
    {
        var fixture = SourceTree.Fixture("FileOver250Lines.cs");

        Assert.Empty(FileLimits.Check(fixture));
    }

    [Theory]
    [InlineData("TwoPublicTypes.cs", 8)]
    [InlineData("TupleInPublicSignature.cs", 5)]
    public void FileRulesStillRefuseAPublicTypeOrTupleTooMany(string fixtureName, int line)
    {
        var fixture = SourceTree.Fixture(fixtureName);

        var violation = Assert.Single(FileLimits.Check(fixture));

        Assert.Equal(line, violation.Line);
    }

    [Fact]
    public void FileOverTwoHundredAndFiftyLinesIsRefused()
    {
        var fixture = SourceTree.Fixture("FileOver250Lines.cs");

        var violation = Assert.Single(FileLimits.CheckLength(fixture));

        Assert.Contains("251 lines", violation.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SecondPublicTypeInAFileIsRefused()
    {
        var fixture = SourceTree.Fixture("TwoPublicTypes.cs");

        var violation = Assert.Single(FileLimits.CheckPublicTypes(fixture));

        Assert.Equal(8, violation.Line);
    }

    [Fact]
    public void TupleInAPublicSignatureIsRefused()
    {
        var fixture = SourceTree.Fixture("TupleInPublicSignature.cs");

        var violation = Assert.Single(FileLimits.CheckTuplesInPublicSignatures(fixture));

        Assert.Equal(5, violation.Line);
    }

    [Fact]
    public void MethodOverFortyLinesIsRefused()
    {
        var fixture = SourceTree.Fixture("MethodOver40Lines.cs");

        var violation = Assert.Single(MethodLimits.CheckLength(fixture));

        Assert.Contains("41 lines", violation.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FifthParameterIsRefused()
    {
        var fixture = SourceTree.Fixture("FiveParameters.cs");

        var violation = Assert.Single(MethodLimits.CheckParameters(fixture));

        Assert.Contains("5 parameters", violation.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ExplicitImplementationOfAnInterfaceFromOutsideIsNotCounted()
    {
        var fixture = SourceTree.Fixture("ExplicitOutsideInterface.cs");

        Assert.Empty(MethodLimits.CheckParameters(fixture));
    }

    [Fact]
    public void WideInterfaceOfOursIsRefusedWhereItIsDeclared()
    {
        var fixture = SourceTree.Fixture("ExplicitWideOwnInterface.cs");

        var violation = Assert.Single(MethodLimits.CheckParameters(fixture));

        Assert.Equal(5, violation.Line);
    }

    [Fact]
    public void ThirdNestingLevelIsRefused()
    {
        var fixture = SourceTree.Fixture("NestingDepthThree.cs");

        var violation = Assert.Single(MethodLimits.CheckNesting(fixture));

        Assert.Equal(13, violation.Line);
    }

    [Fact]
    public void ElseIfChainDoesNotCountAsNesting()
    {
        var fixture = SourceTree.Fixture("ElseIfChain.cs");

        Assert.Empty(MethodLimits.CheckNesting(fixture));
    }
}
