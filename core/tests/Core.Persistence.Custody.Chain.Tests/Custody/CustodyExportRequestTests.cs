using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Custody;

/// <summary>The migration 202612270100: the chain takes the request of an export by a person, with the campaign, the counts and the digest of the set, and no other shape of it.</summary>
[Trait("Category", "Database")]
public sealed class CustodyExportRequestTests : IClassFixture<CustodyDatabase>
{
    private const string Insert = "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, corrects, reference) VALUES (";
    private const string Digest = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string Reference = "campanha=7;itens=12;fora=0;conjunto=" + Digest;

    private readonly CustodyDatabase database;

    public CustodyExportRequestTests(CustodyDatabase database)
    {
        this.database = database;
    }

    [DatabaseFact]
    public async Task TheRequestIsTakenAsTheApplicationWritesIt()
    {
        var person = await database.PersonAsync(active: true);

        await database.RunAsOwnerAsync(Row($"{person}, false, 'export_request', 5, 'export_requested', 'administrative_act', NULL, '{Reference}'"));

        Assert.Equal(1L, await database.CountAsOwnerAsync($"SELECT count(*) FROM public.custody_event WHERE step = 'export_requested' AND reference = '{Reference}'"));
    }

    [DatabaseTheory]
    [InlineData("'export_request', 5, 'export_requested', 'verification_passed', NULL, '" + Reference + "'", "custody_event_export_request_shape")]
    [InlineData("'campaign', 5, 'export_requested', 'administrative_act', NULL, '" + Reference + "'", "custody_event_export_request_shape")]
    [InlineData("'export_request', 5, 'export_requested', 'administrative_act', NULL, 'campanha=0;itens=12;fora=0;conjunto=" + Digest + "'", "custody_event_export_request_shape")]
    [InlineData("'export_request', 5, 'export_requested', 'administrative_act', NULL, 'campanha=7;itens=12;conjunto=" + Digest + "'", "custody_event_export_request_shape")]
    [InlineData("'export_request', 5, 'export_requested', 'administrative_act', NULL, '" + Reference + ";recebe=zqx'", "custody_event_export_request_shape")]
    [InlineData("'export_request', 5, 'export_requested', 'administrative_act', NULL, NULL", "custody_event_emptying_shape")]
    public async Task ARequestWithAnotherShapeIsRefused(string values, string constraint)
    {
        var person = await database.PersonAsync(active: true);

        var refused = await database.RefusedToOwnerAsync(Row($"{person}, false, {values}"));

        Assert.Equal((PostgresErrorCodes.CheckViolation, constraint), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseFact]
    public async Task ARequestByTheSystemIsRefused()
    {
        var refused = await database.RefusedToOwnerAsync(Row($"NULL, true, 'export_request', 5, 'export_requested', 'administrative_act', NULL, '{Reference}'"));

        Assert.Equal((PostgresErrorCodes.CheckViolation, "custody_event_export_request_shape"), (refused.SqlState, refused.ConstraintName));
    }

    private static string Row(string values) => Insert + values + ")";
}
