using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Custody;

/// <summary>The migration 202612261600: the server takes the two results of an attempt to start the language service again, by the system, for the attempts 1 to 3, and no other shape of them.</summary>
[Trait("Category", "Database")]
public sealed class CustodyServiceRestartListTests : IClassFixture<CustodyDatabase>
{
    private const string Insert = "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, corrects, reference) VALUES (";

    private readonly CustodyDatabase database;

    public CustodyServiceRestartListTests(CustodyDatabase database)
    {
        this.database = database;
    }

    [DatabaseTheory]
    [InlineData(1, true)]
    [InlineData(3, false)]
    public async Task TheResultOfAnAttemptIsTakenAsTheApplicationWritesIt(int attempt, bool back)
    {
        var restart = CustodyEvent.LanguageServiceRestart(attempt, back);

        await database.RunAsOwnerAsync(Row($"NULL, true, '{CustodyNames.Of(restart.Item.Kind)}', {restart.Item.Id}, '{CustodyNames.Of(restart.Step)}', '{CustodyNames.Of(restart.Reason)}', NULL, NULL"));

        Assert.Equal(1L, await database.CountAsOwnerAsync($"SELECT count(*) FROM public.custody_event WHERE step = '{CustodyNames.Of(restart.Step)}' AND item_id = {attempt}"));
    }

    [DatabaseTheory]
    [InlineData("NULL, true, 'language_service', 0, 'language_service_restarted', 'administrative_act', NULL, NULL", "custody_event_restart_shape")]
    [InlineData("NULL, true, 'language_service', 4, 'language_service_not_restarted', 'administrative_act', NULL, NULL", "custody_event_restart_shape")]
    [InlineData("NULL, true, 'language_service', 1, 'language_service_restarted', 'verification_passed', NULL, NULL", "custody_event_restart_shape")]
    [InlineData("NULL, true, 'content_epoch', 1, 'language_service_restarted', 'administrative_act', NULL, NULL", "custody_event_restart_shape")]
    [InlineData("NULL, true, 'language_service', 1, 'language_service_restarted', 'administrative_act', NULL, 'zqx-1'", "custody_event_emptying_shape")]
    public async Task AnAttemptWithAnotherShapeIsRefused(string values, string constraint)
    {
        var refused = await database.RefusedToOwnerAsync(Row(values));

        Assert.Equal((PostgresErrorCodes.CheckViolation, constraint), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseFact]
    public async Task AnAttemptByAPersonIsRefused()
    {
        var person = await database.PersonAsync(active: true);

        var refused = await database.RefusedToOwnerAsync(Row($"{person}, false, 'language_service', 1, 'language_service_restarted', 'administrative_act', NULL, NULL"));

        Assert.Equal((PostgresErrorCodes.CheckViolation, "custody_event_restart_shape"), (refused.SqlState, refused.ConstraintName));
    }

    private static string Row(string values) => Insert + values + ")";
}
