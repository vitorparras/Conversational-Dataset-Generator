using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Custody;

/// <summary>
/// The server takes the writing of an entry, of a doubt and of a decision by a person, about the row, with no reference, and the counting of the rows of before by the system, about a domain, with how
/// many and up to which number; and no other shape of them.
/// </summary>
[Trait("Category", "Database")]
public sealed class CustodyCuratedRowListTests(CustodyDatabase database) : IClassFixture<CustodyDatabase>
{
    private const string Insert = "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, corrects, reference) VALUES (";

    [DatabaseFact]
    public async Task WritingsAreTakenAsTheApplicationWritesThem()
    {
        var person = await database.PersonAsync(active: true);
        CustodyEvent[] written = [CustodyEvent.GlossaryEntryWritten(person, 71), CustodyEvent.GlossaryDoubtRaised(person, 71), CustodyEvent.CriterionDecided(person, 71)];

        foreach (var told in written)
        {
            await database.RunAsOwnerAsync(Row($"{person}, false, '{CustodyNames.Of(told.Item.Kind)}', {told.Item.Id}, '{CustodyNames.Of(told.Step)}', '{CustodyNames.Of(told.Reason)}', NULL, NULL"));
        }

        Assert.Equal(3L, await database.CountAsOwnerAsync("SELECT count(*) FROM public.custody_event WHERE item_id = 71 AND step IN ('glossary_entry_written', 'glossary_doubt_raised', 'criterion_decided')"));
    }

    [DatabaseTheory]
    [InlineData("glossary_entry_counted")]
    [InlineData("glossary_doubt_counted")]
    [InlineData("criterion_decision_counted")]
    public async Task CountingIsTakenWithHowManyAndUpToWhichNumber(string step)
    {
        await database.RunAsOwnerAsync(Row($"NULL, true, 'domain', 72, '{step}', 'administrative_act', NULL, '2/7'"));

        Assert.Equal(1L, await database.CountAsOwnerAsync($"SELECT count(*) FROM public.custody_event WHERE item_id = 72 AND step = '{step}'"));
    }

    [DatabaseTheory]
    [InlineData("NULL, true, 'glossary_entry', 1, 'glossary_entry_written', 'administrative_act', NULL, NULL", "custody_event_curated_row_shape")]
    [InlineData("NULL, true, 'glossary_doubt', 1, 'glossary_doubt_raised', 'administrative_act', NULL, NULL", "custody_event_curated_row_shape")]
    [InlineData("NULL, true, 'criterion_decision', 1, 'criterion_decided', 'administrative_act', NULL, NULL", "custody_event_curated_row_shape")]
    [InlineData("@person, false, 'glossary_doubt', 1, 'glossary_entry_written', 'administrative_act', NULL, NULL", "custody_event_curated_row_shape")]
    [InlineData("@person, false, 'criterion_decision', 1, 'glossary_doubt_raised', 'administrative_act', NULL, NULL", "custody_event_curated_row_shape")]
    [InlineData("@person, false, 'glossary_entry', 1, 'criterion_decided', 'administrative_act', NULL, NULL", "custody_event_curated_row_shape")]
    [InlineData("@person, false, 'glossary_entry', 1, 'glossary_entry_written', 'content_read', NULL, NULL", "custody_event_curated_row_shape")]
    [InlineData("@person, false, 'person', 1, 'glossary_entry_written', 'administrative_act', NULL, NULL", "custody_event_curated_row_shape")]
    [InlineData("@person, false, 'glossary_entry', 1, 'glossary_entry_written', 'administrative_act', NULL, 'zqx'", "custody_event_emptying_shape")]
    [InlineData("@person, false, 'glossary_doubt', 1, 'glossary_doubt_raised', 'administrative_act', NULL, 'zqx'", "custody_event_emptying_shape")]
    [InlineData("@person, false, 'criterion_decision', 1, 'criterion_decided', 'administrative_act', NULL, 'zqx'", "custody_event_emptying_shape")]
    [InlineData("@person, false, 'domain', 1, 'glossary_entry_counted', 'administrative_act', NULL, '2/7'", "custody_event_domain_shape")]
    [InlineData("@person, false, 'domain', 1, 'glossary_doubt_counted', 'administrative_act', NULL, '2/7'", "custody_event_domain_shape")]
    [InlineData("@person, false, 'domain', 1, 'criterion_decision_counted', 'administrative_act', NULL, '2/7'", "custody_event_domain_shape")]
    [InlineData("NULL, true, 'domain', 1, 'glossary_entry_counted', 'administrative_act', NULL, '0/0'", "custody_event_domain_shape")]
    [InlineData("NULL, true, 'domain', 1, 'glossary_doubt_counted', 'administrative_act', NULL, '2'", "custody_event_domain_shape")]
    [InlineData("NULL, true, 'domain', 1, 'criterion_decision_counted', 'administrative_act', NULL, NULL", "custody_event_domain_shape")]
    [InlineData("NULL, true, 'custody_chain', 1, 'glossary_entry_counted', 'administrative_act', NULL, '2/7'", "custody_event_domain_shape")]
    public async Task AnotherShapeIsRefused(string values, string constraint)
    {
        var person = await database.PersonAsync(active: true);

        var refused = await database.RefusedToOwnerAsync(Row(values.Replace("@person", $"{person}", StringComparison.Ordinal)));

        Assert.Equal((PostgresErrorCodes.CheckViolation, constraint), (refused.SqlState, refused.ConstraintName));
    }

    private static string Row(string values) => Insert + values + ")";
}
