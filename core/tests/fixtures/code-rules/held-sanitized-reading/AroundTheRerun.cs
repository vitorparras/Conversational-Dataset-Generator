namespace Zqx.Fixtures;

internal static class AroundTheRerun
{
    internal static async Task Run(dynamic reader, dynamic token)
    {
        var text = await reader.ReadHeldSanitizedAsync(1, 2, token);
        System.Func<int, long, dynamic, dynamic> opening = reader.ReadHeldSanitizedAsync;
        var statement = ContentQueries.ReadHeldSanitizedText;
    }
}
