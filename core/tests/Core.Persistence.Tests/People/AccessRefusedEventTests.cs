using Core.Persistence.Custody;
using Core.Persistence.Tests.Domains;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Notices;
using Npgsql;

namespace Core.Persistence.Tests.People;

/// <summary>
/// The refusal of a route in the chain: an event of the person of the session about themselves, with one of the two closed reasons and the template of the route without its keys,
/// never the path asked nor an identifier. The table refuses any other shape.
/// </summary>
[Trait("Category", "Database")]
public sealed class AccessRefusedEventTests(PeopleDatabase database) : IClassFixture<PeopleDatabase>
{
    private const string Shape = "custody_event_access_refused_shape";

    [DatabaseFact]
    public async Task RefusalEventKeepsTheTemplateWithoutItsKeys()
    {
        var (person, _) = await database.NewCuratorAsync();

        var appended = await database.AppendToChainAsync(CustodyEvent.AccessRefused(person, CustodyReason.RouteNotReached, "/lotes/{id:long}/revisao/itens/{place:int}/achado"));

        Assert.Equal(CustodyOutcome.Appended, appended.Outcome);
        Assert.Equal(
            $"{person}|person|{person}|route_not_reached|lotes/id/revisao/itens/place/achado",
            await database.TextAsync($"SELECT concat_ws('|', actor_person_id, item_kind, item_id, reason, reference) FROM public.custody_event WHERE step = 'access_refused' AND item_id = {person}"));
    }

    [DatabaseTheory]
    [InlineData("administrative_act", "'lotes/id'")]
    [InlineData("route_not_reached", "NULL")]
    [InlineData("route_not_reached", "'lotes/4242'")]
    [InlineData("no_access_declared", "'/lotes/{id:long}'")]
    public async Task RefusalEventNeedsAClosedReasonAndATemplate(string reason, string reference)
    {
        var (person, _) = await database.NewCuratorAsync();

        var refusal = await database.RefusedToOwnerAsync(
            "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
            + $"VALUES ({person}, false, 'person', {person}, 'access_refused', '{reason}', {reference})");

        Assert.Equal((PostgresErrorCodes.CheckViolation, Shape), (refusal.SqlState, refusal.ConstraintName));
    }

    [DatabaseTheory]
    [InlineData("{other}, false, 'person', {person}")]
    [InlineData("NULL, true, 'person', {person}")]
    [InlineData("{person}, false, 'domain', {person}")]
    public async Task RefusalEventIsOfThePersonAboutHerself(string authorAndItem)
    {
        var (person, _) = await database.NewCuratorAsync();
        var (other, _) = await database.NewCuratorAsync();
        var values = authorAndItem.Replace("{person}", $"{person}", StringComparison.Ordinal).Replace("{other}", $"{other}", StringComparison.Ordinal);

        var refusal = await database.RefusedToOwnerAsync(
            $"INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) VALUES ({values}, 'access_refused', 'route_not_reached', 'lotes/id')");

        Assert.Equal((PostgresErrorCodes.CheckViolation, Shape), (refusal.SqlState, refusal.ConstraintName));
    }
}
