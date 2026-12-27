using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Custody;

/// <summary>The migration 202612262300: the server takes the draw of the shift of the dates by the system, about a domain, with no reference, and no other shape of it.</summary>
[Trait("Category", "Database")]
public sealed class CustodyDateShiftDrawnListTests : IClassFixture<CustodyDatabase>
{
    private const string Insert = "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, corrects, reference) VALUES (";

    private readonly CustodyDatabase database;

    public CustodyDateShiftDrawnListTests(CustodyDatabase database)
    {
        this.database = database;
    }

    [DatabaseFact]
    public async Task DrawIsTakenAsTheApplicationWritesIt()
    {
        var drawn = CustodyEvent.DateShiftDrawn(7);

        await database.RunAsOwnerAsync(Row($"NULL, true, '{CustodyNames.Of(drawn.Item.Kind)}', {drawn.Item.Id}, '{CustodyNames.Of(drawn.Step)}', '{CustodyNames.Of(drawn.Reason)}', NULL, NULL"));

        Assert.Equal(1L, await database.CountAsOwnerAsync("SELECT count(*) FROM public.custody_event WHERE step = 'date_shift_drawn' AND item_id = 7"));
    }

    [DatabaseTheory]
    [InlineData("NULL, true, 'domain', 1, 'date_shift_drawn', 'administrative_act', NULL, '12'")]
    [InlineData("NULL, true, 'domain', 1, 'date_shift_drawn', 'content_read', NULL, NULL")]
    [InlineData("NULL, true, 'person', 1, 'date_shift_drawn', 'administrative_act', NULL, NULL")]
    public async Task DrawWithAnotherShapeIsRefused(string values)
    {
        var refused = await database.RefusedToOwnerAsync(Row(values));

        Assert.Equal((PostgresErrorCodes.CheckViolation, "custody_event_domain_shape"), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseFact]
    public async Task DrawByAPersonIsRefused()
    {
        var person = await database.PersonAsync(active: true);

        var refused = await database.RefusedToOwnerAsync(Row($"{person}, false, 'domain', 1, 'date_shift_drawn', 'administrative_act', NULL, NULL"));

        Assert.Equal((PostgresErrorCodes.CheckViolation, "custody_event_domain_shape"), (refused.SqlState, refused.ConstraintName));
    }

    private static string Row(string values) => Insert + values + ")";
}
