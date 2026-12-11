namespace Core.Tests.Integration.Fixtures;

/// <summary>Reads the entries of one block of a compose file, enough for the few keys the tests look at, without a YAML library.</summary>
internal static class ComposeEntries
{
    /// <summary>The lines nested under the only <c>key:</c> line, trimmed, without list dashes or quotes.</summary>
    public static IReadOnlyList<string> Under(IReadOnlyList<string> lines, string key) =>
        [.. Block(lines, line => line.Trim() == key + ":").Select(line => line.Trim().TrimStart('-').Trim().Trim('"'))];

    /// <summary>The lines of a top-level section (<c>services</c>, <c>secrets</c>, <c>volumes</c>), as written.</summary>
    public static IReadOnlyList<string> Section(IReadOnlyList<string> lines, string key) => Block(lines, line => line == key + ":");

    /// <summary>The names a top-level section declares, in the order of the file.</summary>
    public static IReadOnlyList<string> Names(IReadOnlyList<string> lines, string key) =>
        [.. Section(lines, key).Where(line => Indent(line) == 2 && !line.TrimStart().StartsWith('#')).Select(line => line.Trim().TrimEnd(':'))];

    /// <summary>The lines of one service, as written, without the line that names it.</summary>
    public static IReadOnlyList<string> Service(IReadOnlyList<string> lines, string name) =>
        Block(Section(lines, "services"), line => line == "  " + name + ":");

    private static IReadOnlyList<string> Block(IReadOnlyList<string> lines, Func<string, bool> opens)
    {
        var start = lines.Select((line, index) => new NumberedLine(index, line)).Single(entry => opens(entry.Text));
        var indent = Indent(start.Text);
        return
        [
            .. lines.Skip(start.Index + 1)
                .TakeWhile(line => line.Trim().Length == 0 || Indent(line) > indent)
                .Where(line => line.Trim().Length > 0),
        ];
    }

    private static int Indent(string line) => line.Length - line.TrimStart().Length;

    private sealed record NumberedLine(int Index, string Text);
}
