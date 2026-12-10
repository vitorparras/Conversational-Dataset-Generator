namespace Core.Tests.Architecture.CodeRules;

/// <summary>Writes the size violations, reported rather than enforced: to the test output and to the job summary.</summary>
internal static class SizeReport
{
    private const string Heading = "### Limites de tamanho no núcleo (relatório, não reprova)";

    public static void Write(IReadOnlyCollection<Violation> violations, string? summaryPath)
    {
        foreach (var violation in violations)
        {
            TestContext.Current.TestOutputHelper?.WriteLine(violation.ToString());
        }

        if (violations.Count > 0 && !string.IsNullOrEmpty(summaryPath))
        {
            File.AppendAllLines(summaryPath, [Heading, string.Empty, .. violations.Select(violation => $"- `{violation}`")]);
        }
    }
}
