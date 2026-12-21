using Core.Persistence.Custody.Chain;
using Core.Persistence.People;
using NpgsqlTypes;

namespace Core.Persistence.Domains;

/// <summary>The function a person holds in one domain, read from the grant valid there in the transaction that acts on it, so that a function held in another domain counts for nothing.</summary>
internal static class DomainFunction
{
    /// <summary>Whether the person holds the curation of the collection in the domain by a grant valid there.</summary>
    internal static Task<bool> IsCurationAsync(CustodyScope scope, long personId, int domainId, CancellationToken cancellationToken) =>
        IsAsync(scope, (personId, domainId), PersonFunctions.Curation, cancellationToken);

    /// <summary>Whether the person annotates in the domain by a grant valid there.</summary>
    internal static Task<bool> IsAnnotationAsync(CustodyScope scope, long personId, int domainId, CancellationToken cancellationToken) =>
        IsAsync(scope, (personId, domainId), PersonFunctions.Annotation, cancellationToken);

    /// <summary>Whether the person arbitrates in the domain by a grant valid there.</summary>
    internal static Task<bool> IsArbitrationAsync(CustodyScope scope, long personId, int domainId, CancellationToken cancellationToken) =>
        IsAsync(scope, (personId, domainId), PersonFunctions.Arbitration, cancellationToken);

    /// <summary>Whether the person evaluates the domain by a grant valid there.</summary>
    internal static Task<bool> IsEvaluationAsync(CustodyScope scope, long personId, int domainId, CancellationToken cancellationToken) =>
        IsAsync(scope, (personId, domainId), PersonFunctions.Evaluation, cancellationToken);

    private static async Task<bool> IsAsync(CustodyScope scope, (long Person, int Domain) held, string function, CancellationToken cancellationToken)
    {
        var command = scope.CreateCommand(DomainGrantStatements.FunctionIn);
        await using (command.ConfigureAwait(false))
        {
            PersonQueries.Add(command, "person", NpgsqlDbType.Bigint, held.Person);
            PersonQueries.Add(command, "domain", NpgsqlDbType.Integer, held.Domain);
            PersonQueries.Add(command, "administration", NpgsqlDbType.Text, PersonFunctions.Administration);
            PersonQueries.Add(command, "audit", NpgsqlDbType.Text, PersonFunctions.Audit);
            return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is string inForce
                && string.Equals(inForce, function, StringComparison.Ordinal);
        }
    }
}
