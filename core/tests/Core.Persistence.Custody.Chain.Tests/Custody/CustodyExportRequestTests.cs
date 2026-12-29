using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Custody;

/// <summary>The chain takes the request of an export, the decision on it and the reading of who receives it, each by a person, and the end of a production of it, by the system, each in its own shape, and no other shape of them.</summary>
[Trait("Category", "Database")]
public sealed class CustodyExportRequestTests : IClassFixture<CustodyDatabase>
{
    private const string Insert = "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, corrects, reference) VALUES (";
    private const string Digest = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string Reference = "campanha=7;itens=12;fora=0;conjunto=" + Digest;

    private const string Produced = "producao=9;conteudo=" + Digest + ";selo=4;nucleo=0.1.0;sanitizacao=" + Digest;

    private const string Delivered = "entrega=9;producao=8;marca=BCDFGHJKLMNP;conteudo=" + Digest + ";arquivo=" + Digest + ";condicao=zqx_restrito";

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
    [InlineData("export_approved", "'" + Reference + ";pediu=3;ate=20270103T120000Z'")]
    [InlineData("export_refused", "'" + Reference + ";pediu=3;motivo=wrong_recipient'")]
    [InlineData("export_request_read", "NULL")]
    public async Task TheDecisionAndTheReadingAreTakenAsTheApplicationWritesThem(string step, string reference)
    {
        var person = await database.PersonAsync(active: true);

        await database.RunAsOwnerAsync(Row($"{person}, false, 'export_request', 6, '{step}', 'administrative_act', NULL, {reference}"));

        Assert.Equal(1L, await database.CountAsOwnerAsync($"SELECT count(*) FROM public.custody_event WHERE step = '{step}'"));
    }

    [DatabaseTheory]
    [InlineData("'export_request', 5, 'export_requested', 'verification_passed', NULL, '" + Reference + "'", "custody_event_export_request_shape")]
    [InlineData("'report', 5, 'export_requested', 'administrative_act', NULL, '" + Reference + "'", "custody_event_export_request_shape")]
    [InlineData("'export_request', 5, 'export_requested', 'administrative_act', NULL, 'campanha=0;itens=12;fora=0;conjunto=" + Digest + "'", "custody_event_export_request_shape")]
    [InlineData("'export_request', 5, 'export_requested', 'administrative_act', NULL, 'campanha=7;itens=12;conjunto=" + Digest + "'", "custody_event_export_request_shape")]
    [InlineData("'export_request', 5, 'export_requested', 'administrative_act', NULL, '" + Reference + ";recebe=zqx'", "custody_event_export_request_shape")]
    [InlineData("'export_request', 5, 'export_requested', 'administrative_act', NULL, NULL", "custody_event_emptying_shape")]
    [InlineData("'export_request', 5, 'export_approved', 'administrative_act', NULL, '" + Reference + "'", "custody_event_export_request_shape")]
    [InlineData("'export_request', 5, 'export_approved', 'administrative_act', NULL, '" + Reference + ";pediu=3;motivo=other'", "custody_event_export_request_shape")]
    [InlineData("'export_request', 5, 'export_approved', 'administrative_act', NULL, '" + Reference + ";pediu=0;ate=20270103T120000Z'", "custody_event_export_request_shape")]
    [InlineData("'export_request', 5, 'export_refused', 'administrative_act', NULL, '" + Reference + ";pediu=3;motivo=zqx'", "custody_event_export_request_shape")]
    [InlineData("'export_request', 5, 'export_refused', 'administrative_act', NULL, '" + Reference + ";pediu=3;ate=20270103T120000Z'", "custody_event_export_request_shape")]
    [InlineData("'export_request', 5, 'export_request_read', 'administrative_act', NULL, '" + Reference + "'", "custody_event_emptying_shape")]
    [InlineData("'export_request', 5, 'export_approved', 'administrative_act', NULL, NULL", "custody_event_emptying_shape")]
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

    [DatabaseTheory]
    [InlineData("export_produced", Produced)]
    [InlineData("export_blocked", "producao=9;conferencia=2;nucleo=0.1.0;sanitizacao=" + Digest)]
    [InlineData("export_blocked", "producao=9;conferencia=11;selo=4;nucleo=0.1.0;sanitizacao=" + Digest)]
    public async Task TheEndOfAProductionIsTakenFromTheSystemAndNeverFromAPerson(string step, string reference)
    {
        var person = await database.PersonAsync(active: true);

        await database.RunAsOwnerAsync(Row($"NULL, true, 'export_request', 5, '{step}', 'administrative_act', NULL, '{reference}'"));
        var refused = await database.RefusedToOwnerAsync(Row($"{person}, false, 'export_request', 5, '{step}', 'administrative_act', NULL, '{reference}'"));

        Assert.Equal((PostgresErrorCodes.CheckViolation, "custody_event_export_request_shape"), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseTheory]
    [InlineData("'export_produced'", "producao=9;conteudo=" + Digest + ";selo=4;nucleo=0.1.0")]
    [InlineData("'export_produced'", "producao=9;conteudo=" + Digest + ";nucleo=0.1.0;sanitizacao=" + Digest + "")]
    [InlineData("'export_produced'", "producao=9;conferencia=2;nucleo=0.1.0;sanitizacao=" + Digest + "")]
    [InlineData("'export_produced'", "" + Produced + ";recebe=zqx")]
    [InlineData("'export_produced'", "producao=0;conteudo=" + Digest + ";selo=4;nucleo=0.1.0;sanitizacao=" + Digest + "")]
    [InlineData("'export_blocked'", "producao=9;conferencia=1;nucleo=0.1.0;sanitizacao=" + Digest + "")]
    [InlineData("'export_blocked'", "producao=9;conferencia=12;nucleo=0.1.0;sanitizacao=" + Digest + "")]
    [InlineData("'export_blocked'", "" + Produced + "")]
    public async Task TheEndOfAProductionWithAnotherShapeIsRefused(string step, string reference)
    {
        var refused = await database.RefusedToOwnerAsync(Row($"NULL, true, 'export_request', 5, {step}, 'administrative_act', NULL, '{reference}'"));

        Assert.Equal((PostgresErrorCodes.CheckViolation, "custody_event_export_request_shape"), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseFact]
    public async Task ReleaseIsTakenFromAPersonAndNeverFromTheSystem()
    {
        var person = await database.PersonAsync(active: true);

        await database.RunAsOwnerAsync(Row($"{person}, false, 'export_request', 5, 'export_released', 'administrative_act', NULL, 'achado=9;motivo=amount'"));
        var refused = await database.RefusedToOwnerAsync(Row("NULL, true, 'export_request', 5, 'export_released', 'administrative_act', NULL, 'achado=9;motivo=amount'"));

        Assert.Equal((PostgresErrorCodes.CheckViolation, "custody_event_export_request_shape"), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseTheory]
    [InlineData("achado=0;motivo=amount")]
    [InlineData("achado=9;motivo=zqx")]
    [InlineData("achado=9;motivo=amount;inicio=4")]
    [InlineData("achado=9")]
    public async Task ReleaseThatSaysMoreOrLessThanTheFindingAndTheReasonIsRefused(string reference)
    {
        var person = await database.PersonAsync(active: true);

        var refused = await database.RefusedToOwnerAsync(Row($"{person}, false, 'export_request', 5, 'export_released', 'administrative_act', NULL, '{reference}'"));

        Assert.Equal((PostgresErrorCodes.CheckViolation, "custody_event_export_request_shape"), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseFact]
    public async Task DeliveryIsTakenFromAPersonAndNeverFromTheSystem()
    {
        var person = await database.PersonAsync(active: true);

        await database.RunAsOwnerAsync(Row($"{person}, false, 'export_request', 5, 'export_delivered', 'administrative_act', NULL, '{Delivered}'"));
        var refused = await database.RefusedToOwnerAsync(Row($"NULL, true, 'export_request', 5, 'export_delivered', 'administrative_act', NULL, '{Delivered}'"));

        Assert.Equal((PostgresErrorCodes.CheckViolation, "custody_event_export_request_shape"), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseTheory]
    [InlineData("entrega=0;producao=8;marca=BCDFGHJKLMNP;conteudo=" + Digest + ";arquivo=" + Digest + ";condicao=zqx_restrito")]
    [InlineData("entrega=9;producao=0;marca=BCDFGHJKLMNP;conteudo=" + Digest + ";arquivo=" + Digest + ";condicao=zqx_restrito")]
    [InlineData("entrega=9;producao=8;marca=BCDFGHJKLMN;conteudo=" + Digest + ";arquivo=" + Digest + ";condicao=zqx_restrito")]
    [InlineData("entrega=9;producao=8;marca=ACDFGHJKLMNP;conteudo=" + Digest + ";arquivo=" + Digest + ";condicao=zqx_restrito")]
    [InlineData("entrega=9;producao=8;marca=BCDFGHJKLMNP;conteudo=zqx;arquivo=" + Digest + ";condicao=zqx_restrito")]
    [InlineData("entrega=9;producao=8;marca=BCDFGHJKLMNP;conteudo=" + Digest + ";arquivo=zqx;condicao=zqx_restrito")]
    [InlineData("entrega=9;producao=8;marca=BCDFGHJKLMNP;conteudo=" + Digest + ";arquivo=" + Digest + ";condicao=ZQX")]
    [InlineData("entrega=9;producao=8;marca=BCDFGHJKLMNP;conteudo=" + Digest + ";arquivo=" + Digest + ";condicao=zqx_restrito;recebe=zqx")]
    [InlineData("entrega=9")]
    public async Task DeliveryThatSaysAnythingButItsNumberProductionMarkDigestsAndConditionIsRefused(string reference)
    {
        var person = await database.PersonAsync(active: true);

        var refused = await database.RefusedToOwnerAsync(Row($"{person}, false, 'export_request', 5, 'export_delivered', 'administrative_act', NULL, '{reference}'"));

        Assert.Equal((PostgresErrorCodes.CheckViolation, "custody_event_export_request_shape"), (refused.SqlState, refused.ConstraintName));
    }

    private static string Row(string values) => Insert + values + ")";
}
