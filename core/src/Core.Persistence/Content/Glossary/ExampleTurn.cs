using Core.Persistence.Custody.Chain;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Glossary;

/// <summary>
/// The turn of a domain, until the transaction ends, between who ends the check of an example after looking in the material and who withholds the ones the material that came in holds: whichever comes second
/// sees what the first committed. It is taken before the chain, and never the other way round.
/// </summary>
internal static class ExampleTurn
{
    private const string Lock = "SELECT pg_advisory_xact_lock(hashtext('example_in_the_material'), @domain)";

    internal static Task TakeAsync(CustodyScope scope, int domainId, CancellationToken cancellationToken) =>
        RowsAsync(scope, Lock, [new("domain", NpgsqlDbType.Integer, domainId)], _ => true, cancellationToken);
}
