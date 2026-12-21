using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>What the database itself refuses of a measurement, whoever asks: one changed after it was kept, one by who does not evaluate, one without its event and one that carries text.</summary>
[Trait("Category", "Database")]
public sealed class MeasurementGuardsTests
{
    [DatabaseTheory]
    [InlineData("UPDATE content.measurement SET results = '{}'")]
    [InlineData("UPDATE content.measurement SET parts = '{0}'")]
    [InlineData("DELETE FROM content.measurement")]
    [InlineData("TRUNCATE content.measurement")]
    public async Task MeasurementNeverChanges(string statement)
    {
        await using var ready = await MeasurementCase.CreateAsync();
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync((await ready.OpenAsync()).Id));

        var refused = await Assert.ThrowsAsync<PostgresException>(() => ready.World.Content.AsSuperuserInDomainAsync(1, statement));

        Assert.Equal("CE006", refused.SqlState);
    }

    [DatabaseFact]
    public async Task MeasurementIsKeptOnlyByTheEvaluationInItsOwnNameAndWithItsEvent()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        var (evaluator, curator) = (ContentActor.Person(ready.Evaluator), ContentActor.Person(ready.World.Curator));

        Assert.Equal("CE007:measurement_by_the_evaluation", await ready.World.RefusalAsync(curator, Keeping(campaign, ready.World.Curator)));
        Assert.Equal("CE007:measurement_by_the_evaluation", await ready.World.RefusalAsync(curator, Keeping(campaign, ready.Evaluator)));
        Assert.Equal("CE005:", await ready.World.RefusalAsync(evaluator, Keeping(campaign, ready.Evaluator)));
    }

    [DatabaseTheory]
    [InlineData("{\"texto\":\"duas palavras\"}", "{1}", "measurement_results_form")]
    [InlineData("{\"nota\":\"ação\"}", "{1}", "measurement_results_form")]
    [InlineData("[]", "{1}", "measurement_results_form")]
    [InlineData("{}", "{}", "measurement_parts")]
    [InlineData("{}", "{1,-1}", "measurement_parts")]
    [InlineData("{}", "{1,NULL}", "measurement_parts")]
    public async Task MeasurementCarriesNeitherTextNorCountsThatAreNone(string results, string parts, string constraint)
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;

        Assert.Equal(
            $"{PostgresErrorCodes.CheckViolation}:{constraint}",
            await ready.World.RefusalAsync(ContentActor.Person(ready.Evaluator), Keeping(campaign, ready.Evaluator, results, parts)));
    }

    private static string Keeping(long campaign, long person, string results = "{}", string parts = "{1}") => string.Create(
        CultureInfo.InvariantCulture,
        $"INSERT INTO content.measurement (domain_id, campaign_id, replicated, decimal_places, later_readings, span_readings, results, base_digest, parts, measured_by) "
        + $"VALUES (1, {campaign}, 'once', 6, 0, 0, '{results}', repeat('0', 64), '{parts}', {person})");
}
