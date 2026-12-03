using Core.Host.Screens;

namespace Core.Host.Tests;

/// <summary>The kinds of marker the detail of a batch names, and where each goes in its table; a kind the screen does not know is said by its code, at the end.</summary>
public sealed class BatchDetailMarkerTests
{
    [Theory]
    [InlineData("person", "Pessoa", 0)]
    [InlineData("place", "Lugar", 1)]
    [InlineData("organization", "Organização", 2)]
    [InlineData("author", "Autor de mensagem", 3)]
    [InlineData("zqx", "Tipo zqx", 4)]
    public void EachKindOfMarkerHasItsNameAndItsPlaceInTheTable(string kind, string name, int order) =>
        Assert.Equal((name, order), (BatchDetailTexts.MarkerKindOf(kind), BatchDetailTexts.MarkerOrderOf(kind)));
}
