using Core.Persistence.Custody.Chain;
using Core.Persistence.People;
using NpgsqlTypes;

namespace Core.Persistence.Domains;

/// <summary>The function a person holds in one domain, read from the grant valid there in the transaction that acts on it, so that a function held in another domain counts for nothing.</summary>
internal static class DomainFunction
{
    /// <summary>Whether the person holds the curation of the collection in the domain by a grant valid there.</summary>
    internal static async Task<bool> IsCurationAsync(CustodyScope scope, long personId, int domainId, CancellationToken cancellationToken)
    {
        var command = scope.CreateCommand(DomainGrantStatements.FunctionIn);
        await using (command.ConfigureAwait(false))
        {
            PersonQueries.Add(command, "person", NpgsqlDbType.Bigint, personId);
            PersonQueries.Add(command, "domain", NpgsqlDbType.Integer, domainId);
            PersonQueries.Add(command, "administration", NpgsqlDbType.Text, PersonFunctions.Administration);
            PersonQueries.Add(command, "audit", NpgsqlDbType.Text, PersonFunctions.Audit);
            return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is string function
                && string.Equals(function, PersonFunctions.Curation, StringComparison.Ordinal);
        }
    }
}
