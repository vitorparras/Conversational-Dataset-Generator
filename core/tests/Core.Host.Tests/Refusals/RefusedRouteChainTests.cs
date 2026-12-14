using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Refusals;

/// <summary>
/// The refusal of a route that exists, to a session, as the chain keeps it: the person who asked, about themselves, the closed reason and the template of the route without its keys,
/// at most one of a person, a route and a reason each minute; the answer stays the 404 of an address that does not exist, and a route that does not exist stays in the log alone.
/// </summary>
[Trait("Category", "Database")]
public sealed class RefusedRouteChainTests
{
    private const string Annotation = "Anotação";
    private const string Missing = "/zqx-nao-existe-1110";

    [DatabaseFact]
    public async Task ExpiredGrantAttemptIsRecordedWithWho()
    {
        await using var world = await RefusalWorld.StartAsync();
        var curator = await world.PersonAsync("zqx-curadora-vencida", PersonFunctions.Curation);
        await world.ExpiredGrantAsync(curator, PersonFunctions.Curation);

        var (status, _) = await world.AskAsync("GET", "/esvaziamento", world.Open(curator));

        Assert.Equal(404, status);
        Assert.Equal([$"{curator}|person|{curator}|route_not_reached|esvaziamento"], await world.RefusalEventsAsync());
    }

    [DatabaseFact]
    public async Task AnnotatorReversalAttemptAtTheRouteIsRecordedWithWho()
    {
        await using var world = await RefusalWorld.StartAsync();
        var annotator = await world.PersonAsync("zqx-anotadora", Annotation);
        await world.GrantAsync(annotator, Annotation);

        var (status, _) = await world.AskAsync("POST", "/reversao/pedir", world.Open(annotator));

        Assert.Equal(404, status);
        Assert.Equal([$"{annotator}|person|{annotator}|route_not_reached|reversao/pedir"], await world.RefusalEventsAsync());
    }

    [DatabaseFact]
    public async Task RouteThatDeclaresNoAccessIsRecordedWithItsReason()
    {
        await using var world = await RefusalWorld.StartAsync();
        var curator = await world.PersonAsync("zqx-curadora-sem-marca", PersonFunctions.Curation);
        await world.GrantAsync(curator, PersonFunctions.Curation);

        var (status, _) = await world.AskAsync("GET", RefusalWorld.Unmarked, world.Open(curator));

        Assert.Equal(404, status);
        Assert.Equal([$"{curator}|person|{curator}|no_access_declared|zqx-rota-sem-marca"], await world.RefusalEventsAsync());
    }

    [DatabaseFact]
    public async Task RefusalsOfAPersonFormASeries()
    {
        await using var world = await RefusalWorld.StartAsync();
        var (first, second) = (await world.PersonAsync("zqx-pessoa-a", Annotation), await world.PersonAsync("zqx-pessoa-b", Annotation));

        _ = await world.AskAsync("GET", "/esvaziamento", world.Open(first));
        _ = await world.AskAsync("GET", "/esvaziamento", world.Open(second));
        _ = await world.AskAsync("GET", "/reversao/autorizar", world.Open(first));

        Assert.Equal(
            [
                $"{first}|person|{first}|route_not_reached|esvaziamento",
                $"{second}|person|{second}|route_not_reached|esvaziamento",
                $"{first}|person|{first}|route_not_reached|reversao/autorizar",
            ],
            await world.RefusalEventsAsync());
    }

    [DatabaseFact]
    public async Task RefusalEventCarriesTheTemplateNeverThePath()
    {
        await using var world = await RefusalWorld.StartAsync();
        var annotator = await world.PersonAsync("zqx-anotadora-rota", Annotation);

        _ = await world.AskAsync("GET", "/lotes/4242/revisao/itens/7/achado", world.Open(annotator));

        Assert.Equal([$"{annotator}|person|{annotator}|route_not_reached|lotes/id/revisao/itens/place/achado"], await world.RefusalEventsAsync());
    }

    [DatabaseFact]
    public async Task RepeatedRefusalsWithinAMinuteAddOneEvent()
    {
        await using var world = await RefusalWorld.StartAsync();
        var session = world.Open(await world.PersonAsync("zqx-anotadora-insistente", Annotation));

        _ = await world.AskAsync("GET", "/esvaziamento", session);
        _ = await world.AskAsync("GET", "/esvaziamento", session);
        _ = await world.AskAsync("GET", "/esvaziamento", session);

        Assert.Equal((1, 3), ((await world.RefusalEventsAsync()).Count, world.RefusalLines.Count));
    }

    [DatabaseFact]
    public async Task UnknownRouteStaysOutOfTheChain()
    {
        await using var world = await RefusalWorld.StartAsync();
        var session = world.Open(await world.PersonAsync("zqx-anotadora-perdida", Annotation));

        var (status, _) = await world.AskAsync("GET", Missing, session, page: true);

        Assert.Equal((404, 0, 1), (status, (await world.RefusalEventsAsync()).Count, world.RefusalLines.Count));
    }

    [DatabaseFact]
    public async Task RefusalAnswerIsTheSameWithTheEvent()
    {
        await using var world = await RefusalWorld.StartAsync();
        var session = world.Open(await world.PersonAsync("zqx-anotadora-pagina", Annotation));

        var refused = await world.AskAsync("GET", "/esvaziamento", session, page: true);
        var missing = await world.AskAsync("GET", Missing, session, page: true);

        Assert.Equal((404, 404, 1), (refused.Status, missing.Status, (await world.RefusalEventsAsync()).Count));
        Assert.Equal(missing.Body, refused.Body);
    }
}
