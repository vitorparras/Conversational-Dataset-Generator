using Core.Boundary.Text;

namespace Core.Boundary.Tests.Text;

/// <summary>The table of folds is read as it is written: each fold belongs to the code point after the one before, from the one that names the run.</summary>
public sealed class ServiceNameFoldingTests
{
    [Fact]
    public void EachFoldIsOfTheCodePointAfterTheOneBeforeAcrossLines()
    {
        var folds = ServiceNameFolding.Read("41: 61\n62 1F642: 73+74 +");

        Assert.Equal(new Dictionary<string, string> { ["A"] = "a", ["B"] = "b", ["\U0001F642"] = "st", ["\U0001F643"] = "" }, folds);
    }
}
