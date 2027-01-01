using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Custody;

/// <summary>The server takes the reading of an item by its spans by a person, about the reading, with no reference, and no other shape of it.</summary>
[Trait("Category", "Database")]
public sealed class CustodySpanReadingListTests(CustodyDatabase database) : IClassFixture<CustodyDatabase>
{
    private const string Insert = "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, corrects, reference) VALUES (";

    [DatabaseFact]
    public async Task ReadingIsTakenAsTheApplicationWritesIt()
    {
        var person = await database.PersonAsync(active: true);
        var told = CustodyEvent.ReadingRecorded(person, 71);

        await database.RunAsOwnerAsync(Row($"{person}, false, '{CustodyNames.Of(told.Item.Kind)}', {told.Item.Id}, '{CustodyNames.Of(told.Step)}', '{CustodyNames.Of(told.Reason)}', NULL, NULL"));

        Assert.Equal(1L, await database.CountAsOwnerAsync("SELECT count(*) FROM public.custody_event WHERE item_id = 71 AND item_kind = 'span_reading' AND step = 'reading_recorded'"));
    }

    [DatabaseTheory]
    [InlineData("NULL, true, 'span_reading', 1, 'reading_recorded', 'administrative_act', NULL, NULL", "custody_event_span_reading_shape")]
    [InlineData("@person, false, 'annotation', 1, 'reading_recorded', 'administrative_act', NULL, NULL", "custody_event_annotation_shape")]
    [InlineData("@person, false, 'span_reading', 1, 'annotation_recorded', 'administrative_act', NULL, NULL", "custody_event_annotation_shape")]
    [InlineData("@person, false, 'person', 1, 'reading_recorded', 'administrative_act', NULL, NULL", "custody_event_span_reading_shape")]
    [InlineData("@person, false, 'span_reading', 1, 'person_deactivated', 'administrative_act', NULL, NULL", "custody_event_span_reading_shape")]
    [InlineData("@person, false, 'span_reading', 1, 'reading_recorded', 'content_read', NULL, NULL", "custody_event_span_reading_shape")]
    [InlineData("@person, false, 'span_reading', 1, 'reading_recorded', 'administrative_act', NULL, 'zqx'", "custody_event_emptying_shape")]
    public async Task AnotherShapeIsRefused(string values, string constraint)
    {
        var person = await database.PersonAsync(active: true);

        var refused = await database.RefusedToOwnerAsync(Row(values.Replace("@person", $"{person}", StringComparison.Ordinal)));

        Assert.Equal((PostgresErrorCodes.CheckViolation, constraint), (refused.SqlState, refused.ConstraintName));
    }

    private static string Row(string values) => Insert + values + ")";
}
