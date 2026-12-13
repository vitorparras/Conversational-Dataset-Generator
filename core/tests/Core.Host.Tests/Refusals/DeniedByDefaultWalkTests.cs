using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Refusals;

/// <summary>
/// Every route the host maps, asked for by a session of a person who holds a function of a domain and no grant: none answers but the ones of everyone and the screens that answer the
/// function with no domain, and every other gives the 404 of an address that does not exist.
/// </summary>
[Trait("Category", "Database")]
public sealed class DeniedByDefaultWalkTests
{
    public static TheoryData<string> FunctionsOfADomain => [.. PersonFunctions.Accepted.Where(PersonFunctions.HoldsADomain)];

    [DatabaseTheory]
    [MemberData(nameof(FunctionsOfADomain))]
    public async Task EveryMappedRouteDeniesASessionWithoutGrant(string function)
    {
        await using var world = await RefusalWorld.StartAsync();
        var session = world.Open(await world.PersonAsync("zqx-sem-concessao", function));
        var walked = MappedRoutes.Read().Where(route => !route.Open && !AnswersWithNoGrant(route, function)).ToList();

        var asked = new List<(string Route, int Status)>();
        foreach (var route in walked)
        {
            asked.Add((route.ToString(), (await world.AskAsync(route.Method, MappedRoutes.Requested(route.Pattern), session)).Status));
        }

        Assert.NotEmpty(asked);
        Assert.Empty(asked.Where(answer => answer.Status != 404));
    }

    /// <summary>The pages of everyone, and the screens that answer the function given with no domain granted, which the gate opens by design.</summary>
    private static bool AnswersWithNoGrant(MappedRoute route, string function) =>
        route.Access is { Functions: null } || route.Access is { WithoutGrant: true, Functions: { } functions } && functions.Contains(function, StringComparer.Ordinal);
}
