using Core.Persistence.People;

namespace Core.Host.Endpoints;

/// <summary>
/// Shows the last verification of the chain of custody as the chain records it, with the interval in force and whether one is late, and the history of the verifications with who asked for
/// each. A route of a live session and not part of the status, which answers with no session: the state of the chain and the count of its events are not for whoever did not enter.
/// What it answers is what <see cref="ChainState" /> reads, the same the screen of the chain shows.
/// It is reached by the functions that reach the screen (policy 006): who has any other gets the answer of a route that does not exist, since the history names who asked for each verification.
/// </summary>
internal static class ChainVerificationEndpoint
{
    internal const string Route = "/custody/verification";

    /// <summary>Who reaches the route, to read the last verification and to ask for a new one: the functions that reach the screen of the chain.</summary>
    internal static readonly ScreenAccess Access = ScreenAccess.Unlisted(PersonFunctions.Administration, PersonFunctions.Audit);

    internal static void Map(IEndpointRouteBuilder endpoints) =>
        _ = endpoints.MapGet(Route, ShowAsync).WithMetadata(Access)
            .WithName("ShowChainVerification")
            .WithTags("Custódia")
            .WithSummary("A última verificação da cadeia de custódia, o intervalo em vigor e o histórico das verificações.")
            .Produces<ChainVerificationShown>()
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .Produces(StatusCodes.Status404NotFound)
            .Gated();

    /// <summary>With no database declared there is no chain to read, and one that cannot be read answers 503, with the type of the failure in the host's log.</summary>
    private static async Task<IResult> ShowAsync([AsParameters] ChainSources sources, CancellationToken cancellationToken) =>
        await ChainState.ReadAsync(sources, cancellationToken) is { } shown ? Results.Ok(shown) : Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
}
