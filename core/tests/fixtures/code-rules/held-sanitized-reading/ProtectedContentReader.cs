namespace Zqx.Fixtures;

internal sealed class ProtectedContentReader
{
    internal dynamic ReadHeldSanitizedAsync(dynamic read) => read(ContentQueries.ReadHeldSanitizedText);
}
