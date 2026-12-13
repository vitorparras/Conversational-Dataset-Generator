using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Custody;

/// <summary>
/// The server takes the item kind domain_grant and the steps domain_granted, with the reference to the term, and domain_grant_revoked, without one, written by the system or by a person for an
/// administrative act, and refuses every event of the two steps with another shape.
/// </summary>
[Trait("Category", "Database")]
public sealed class CustodyDomainGrantListTests(CustodyDatabase database) : IClassFixture<CustodyDatabase>
{
    private const string Insert = "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) VALUES (";

    [DatabaseFact]
    public async Task TheGrantAndItsRevocationAreTakenWithTheirShape()
    {
        await database.RunAsOwnerAsync(Row("NULL, true, 'domain_grant', 15001, 'domain_granted', 'administrative_act', 'zqx-termo/1'"));
        await database.RunAsOwnerAsync(Row("NULL, true, 'domain_grant', 15001, 'domain_grant_revoked', 'administrative_act', NULL"));

        Assert.Equal(2L, await database.CountAsOwnerAsync("SELECT count(*) FROM public.custody_event WHERE item_kind = 'domain_grant' AND item_id = 15001"));
    }

    [DatabaseTheory]
    [InlineData("NULL, true, 'content_epoch', 15002, 'domain_granted', 'administrative_act', 'zqx-termo-1'")]
    [InlineData("NULL, true, 'domain_grant', 15003, 'person_created', 'administrative_act', NULL")]
    [InlineData("NULL, true, 'domain_grant', 15004, 'domain_grant_revoked', 'correction_of_record', NULL")]
    public async Task AnEventOfAGrantWithAnotherItemOrStepOrReasonIsRefused(string values)
    {
        var refused = await database.RefusedToOwnerAsync(Row(values));

        Assert.Equal((PostgresErrorCodes.CheckViolation, "custody_event_grant_shape"), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseTheory]
    [InlineData("NULL, true, 'domain_grant', 15005, 'domain_granted', 'administrative_act', NULL")]
    [InlineData("NULL, true, 'domain_grant', 15006, 'domain_granted', 'administrative_act', 'zqx termo'")]
    [InlineData("NULL, true, 'domain_grant', 15007, 'domain_grant_revoked', 'administrative_act', 'zqx-termo-1'")]
    public async Task AGrantWithoutTheTermOrWithTheTermOutOfShapeOrARevocationWithOneIsRefused(string values)
    {
        var refused = await database.RefusedToOwnerAsync(Row(values));

        Assert.Equal((PostgresErrorCodes.CheckViolation, "custody_event_emptying_shape"), (refused.SqlState, refused.ConstraintName));
    }

    /// <summary>The curation grants and revokes through the screen as a person (#601), so the event of a grant is the person's too.</summary>
    [DatabaseFact]
    public async Task APersonAsTheAuthorOfAGrantIsTaken()
    {
        var person = await database.PersonAsync(active: true);

        await database.RunAsOwnerAsync(Row($"{person}, false, 'domain_grant', 15008, 'domain_granted', 'administrative_act', 'zqx-termo-1'"));
        await database.RunAsOwnerAsync(Row($"{person}, false, 'domain_grant', 15008, 'domain_grant_revoked', 'administrative_act', NULL"));

        Assert.Equal(2L, await database.CountAsOwnerAsync($"SELECT count(*) FROM public.custody_event WHERE item_kind = 'domain_grant' AND item_id = 15008 AND actor_person_id = {person}"));
    }

    private static string Row(string values) => Insert + values + ")";
}
