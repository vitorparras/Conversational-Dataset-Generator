namespace Zqx.Fixtures;

internal sealed class ProtectedContentReader
{
    internal dynamic ReadHeldSanitizedAsync(dynamic read) => read(ContentQueries.ReadHeldSanitizedText);

    public dynamic ReadAnyHeld(dynamic token) => ReadHeldSanitizedAsync(token);
}
