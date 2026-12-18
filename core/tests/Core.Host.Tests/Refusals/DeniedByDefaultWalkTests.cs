using Core.Persistence.Custody;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Refusals;

/// <summary>
/// Every route the host maps, asked for by a session of a person who holds a function of a domain and no grant: none answers but the ones of everyone and the screens that answer the
/// function with no domain, and every other gives the 404 of an address that does not exist. Walked in one minute, the routes leave in the chain one refusal for each template, the
/// most a session writes in a minute.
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
        var person = await world.PersonAsync("zqx-sem-concessao", function);
        var session = world.Open(person);
        var walked = MappedRoutes.Read().Where(route => !route.Open && !AnswersWithNoGrant(route, function)).ToList();

        var asked = new List<(string Route, int Status)>();
        foreach (var route in walked)
        {
            asked.Add((route.ToString(), (await world.AskAsync(route.Method, MappedRoutes.Requested(route.Pattern), session)).Status));
        }

        Assert.NotEmpty(asked);
        Assert.DoesNotContain(asked, answer => answer.Status != 404);
        Assert.Equal(
            walked.Select(route => CustodyEvent.AccessRefused(person, CustodyReason.RouteNotReached, route.Pattern).Reference).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal),
            (await world.RefusalEventsAsync()).Select(refusal => refusal.Split('|')[^1]).Order(StringComparer.Ordinal));
    }

    /// <summary>The pages of everyone, and the screens that answer the function given with no domain granted, which the gate opens by design.</summary>
    private static bool AnswersWithNoGrant(MappedRoute route, string function) =>
        route.Access is { Functions: null } || route.Access is { WithoutGrant: true, Functions: { } functions } && functions.Contains(function, StringComparer.Ordinal);
}
