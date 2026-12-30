using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Content.Opinions;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>What the database itself refuses of an opinion, whoever asks: one changed after it was kept, one by who does not evaluate, one without its event and one that carries text.</summary>
[Trait("Category", "Database")]
public sealed class ReadinessGuardsTests
{
    [DatabaseTheory]
    [InlineData("UPDATE content.readiness_opinion SET opinion = '{}'")]
    [InlineData("DELETE FROM content.readiness_opinion")]
    [InlineData("TRUNCATE content.readiness_opinion")]
    public async Task OpinionNeverChanges(string statement)
    {
        await using var ready = await MeasurementCase.CreateAsync();
        Assert.Equal(OpinionOutcome.Done, await ready.IssueAsync((await ready.OpenAsync()).Id));

        var refused = await Assert.ThrowsAsync<PostgresException>(() => ready.World.Content.AsSuperuserInDomainAsync(1, statement));

        Assert.Equal("CE006", refused.SqlState);
    }

    [DatabaseFact]
    public async Task OpinionIsKeptOnlyByTheEvaluationInItsOwnNameAndWithItsEvent()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        var (evaluator, curator) = (ContentActor.Person(ready.Evaluator), ContentActor.Person(ready.World.Curator));

        Assert.Equal("CE007:readiness_opinion_by_the_evaluation", await ready.World.RefusalAsync(curator, Keeping(campaign, ready.World.Curator)));
        Assert.Equal("CE007:readiness_opinion_by_the_evaluation", await ready.World.RefusalAsync(curator, Keeping(campaign, ready.Evaluator)));
        Assert.Equal("CE005:", await ready.World.RefusalAsync(evaluator, Keeping(campaign, ready.Evaluator)));
    }

    [DatabaseTheory]
    [InlineData("{\"nota\":\"duas palavras\"}", "0", "readiness_opinion_form")]
    [InlineData("{\"nota\":\"ação\"}", "0", "readiness_opinion_form")]
    [InlineData("[]", "0", "readiness_opinion_form")]
    [InlineData("{}", "z", "readiness_opinion_digest_form")]
    public async Task OpinionCarriesNoText(string opinion, string digit, string constraint)
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;

        Assert.Equal(
            $"{PostgresErrorCodes.CheckViolation}:{constraint}",
            await ready.World.RefusalAsync(ContentActor.Person(ready.Evaluator), Keeping(campaign, ready.Evaluator, opinion, digit)));
    }

    // The counts of an opinion, small ones among them, are answered to who evaluates, who curates and the work of the system, and to nobody else of the domain.
    [DatabaseFact]
    public async Task OpinionIsAnsweredOnlyToWhoEvaluatesWhoCuratesAndTheSystem()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        Assert.Equal(OpinionOutcome.Done, await ready.IssueAsync((await ready.OpenAsync()).Id));
        ContentActor[] actors =
        [
            ContentActor.Person(ready.Evaluator), ContentActor.Person(ready.World.Curator), ContentActor.Of(SystemWork.Assignment),
            ContentActor.Person(ready.World.First), ContentActor.Person(ready.World.Arbiter),
        ];

        List<object?> read = [];
        foreach (var actor in actors)
        {
            read.Add(await ready.World.AsAsync(actor, "SELECT count(*) FROM content.readiness_opinion"));
        }

        Assert.Equal([1L, 1L, 1L, 0L, 0L], read);
    }

    private static string Keeping(long campaign, long person, string opinion = "{}", string digit = "0") => string.Create(
        CultureInfo.InvariantCulture,
        $"INSERT INTO content.readiness_opinion (domain_id, campaign_id, opinion, set_digest, issued_by) VALUES (1, {campaign}, '{opinion}', repeat('{digit}', 64), {person})");
}
