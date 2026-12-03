namespace Zqx.Fixtures;

internal static class RerunItemSource
{
    internal static dynamic Opened(dynamic reader, dynamic token) => reader.ReadHeldSanitizedAsync(1, 2, token);

    internal static string Statement() => ContentQueries.ReadHeldSanitizedText;
}
