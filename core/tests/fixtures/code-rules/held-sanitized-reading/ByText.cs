namespace Zqx.Fixtures;

internal static class ByText
{
    internal static void Run(dynamic reader, string prefix)
    {
        var statement = ContentQueries.All["ReadHeldSanitizedText"];
        var reading = reader.GetType().GetMethod("ReadHeldSanitizedAsync");
        var composed = $"{prefix}ReadHeldSanitizedAsync";
        var bytes = "ReadHeldSanitizedText"u8;
    }
}
