using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Custody;

/// <summary>The chain takes a tampering recorded by a person of the technical administration, about the chain itself and with its document, and no other shape of it.</summary>
[Trait("Category", "Database")]
public sealed class CustodyTamperingTests : IClassFixture<CustodyDatabase>
{
    private readonly CustodyDatabase database;

    public CustodyTamperingTests(CustodyDatabase database)
    {
        this.database = database;
    }

    [DatabaseFact]
    public async Task TheRecordIsTakenAsTheApplicationWritesIt()
    {
        await database.RunAsOwnerAsync(Row(await AdministratorAsync(), "'custody_chain', 0, 'administrative_act', 'zqx-laudo/1'"));

        Assert.Equal(1L, await database.CountAsOwnerAsync("SELECT count(*) FROM public.custody_event WHERE step = 'tampering_recorded' AND reference = 'zqx-laudo/1'"));
    }

    [DatabaseTheory]
    [InlineData("'custody_chain', 1, 'administrative_act', 'zqx-laudo/2'", "custody_event_tampering_shape")]
    [InlineData("'custody_chain', 0, 'content_read', 'zqx-laudo/2'", "custody_event_tampering_shape")]
    [InlineData("'export_request', 5, 'administrative_act', 'zqx-laudo/2'", "custody_event_tampering_shape")]
    [InlineData("'domain', 1, 'administrative_act', 'zqx-laudo/2'", "custody_event_domain_shape")]
    [InlineData("'custody_chain', 0, 'administrative_act', NULL", "custody_event_emptying_shape")]
    public async Task ARecordWithAnotherShapeIsRefused(string values, string constraint)
    {
        var refused = await database.RefusedToOwnerAsync(Row(await AdministratorAsync(), values));

        Assert.Equal((PostgresErrorCodes.CheckViolation, constraint), (refused.SqlState, refused.ConstraintName));
    }

    private static string Row(long person, string values)
    {
        var parts = values.Split(", ");
        return "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason, reference) "
            + $"VALUES ({person}, {parts[0]}, {parts[1]}, 'tampering_recorded', {parts[2]}, {parts[3]})";
    }

    private async Task<long> AdministratorAsync()
    {
        var person = await database.PersonAsync(active: true);
        await database.RunAsOwnerAsync($"UPDATE public.person SET function_name = 'Administração técnica' WHERE id = {person}");
        return person;
    }
}
