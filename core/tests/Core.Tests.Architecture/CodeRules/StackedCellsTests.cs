using System.Text.RegularExpressions;

namespace Core.Tests.Architecture.CodeRules;

/// <summary>
/// A table of the screens stacks on the phone and each cell shows the header of its column above it (#1133), which the style reads from the <c>data-header</c> of the
/// cell: every cell and every header of a row a screen writes carries it, the header of a group of rows alone excepted, as it spans every column.
/// </summary>
public sealed partial class StackedCellsTests
{
    [Fact]
    public void EveryCellOfTheScreensCarriesTheHeaderOfItsColumn()
    {
        var screens = Path.Combine(SourceTree.CoreRoot, "src", "Core.Host", "Screens");

        var cells = Directory.EnumerateFiles(screens, "*.razor", SearchOption.AllDirectories)
            .SelectMany(path => Cells().Matches(File.ReadAllText(path)).Select(cell => (Screen: Path.GetFileName(path), Tag: cell.Value)))
            .Where(cell => !cell.Tag.Contains("data-table__group", StringComparison.Ordinal))
            .ToList();

        Assert.NotEmpty(cells);
        Assert.DoesNotContain(cells, cell => !cell.Tag.Contains("data-header=", StringComparison.Ordinal));
    }

    /// <summary>The opening tag of a cell or of a header of a row.</summary>
    [GeneratedRegex("""<(td|th)\b[^>]*\brole="(cell|rowheader)"[^>]*>""")]
    private static partial Regex Cells();
}
