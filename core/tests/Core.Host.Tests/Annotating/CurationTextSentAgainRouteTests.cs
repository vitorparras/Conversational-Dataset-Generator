using System.Net;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content.Writing;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Annotating;

/// <summary>The same new text of the curation sent a second time by the same person, by the real routes: nothing is written, and the notice says so instead of announcing a new record.</summary>
[Trait("Category", "Database")]
public sealed class CurationTextSentAgainRouteTests
{
    [DatabaseFact]
    public async Task CriterionSentAgainSaysItWasAlreadyInForce()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        Dictionary<string, string> typed = new(StringComparer.Ordinal)
        {
            [CriterionScreen.QuestionField] = "zqx-pergunta",
            [CriterionScreen.DecisionField] = "zqx-decisao",
            [CriterionScreen.ReasonField] = "zqx-razao",
        };
        var sent = await world.PostAsync(ScreenPaths.Criteria, typed);
        var before = (await world.GetAsync(sent.Location!)).Page;

        var again = await world.PostAsync(ScreenPaths.Criteria, typed);
        var page = (await world.GetAsync(again.Location!)).Page;

        Assert.Equal((HttpStatusCode.SeeOther, "1"), (again.Status, await world.ScalarAsync("SELECT count(*)::text FROM content.criterion_decision")));
        Assert.DoesNotContain(CriterionScreen.AlreadyInForce, before, StringComparison.Ordinal);
        Assert.Contains(CriterionScreen.AlreadyInForce, page, StringComparison.Ordinal);
        Assert.DoesNotContain("Decisão registrada", page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task EntrySentAgainSaysItWasAlreadyInForce()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        Dictionary<string, string> typed = new(StringComparer.Ordinal)
        {
            [GlossaryEntryScreen.TermField] = "zqx-termo",
            [GlossaryEntryScreen.MeaningField] = "zqx-sentido",
            [GlossaryEntryScreen.ContextField] = "zqx-contexto",
            [GlossaryEntryScreen.ExampleField] = "zqx-exemplo",
        };
        var sent = await world.PostAsync(ScreenPaths.Glossary, typed);
        var before = (await world.GetAsync(sent.Location!)).Page;

        var again = await world.PostAsync(ScreenPaths.Glossary, typed);
        var page = (await world.GetAsync(again.Location!)).Page;

        Assert.Equal((HttpStatusCode.SeeOther, "1"), (again.Status, await world.ScalarAsync("SELECT count(*)::text FROM content.glossary_entry")));
        Assert.DoesNotContain(GlossaryEntryScreen.AlreadyInForce, before, StringComparison.Ordinal);
        Assert.Contains(GlossaryEntryScreen.AlreadyInForce, page, StringComparison.Ordinal);
        Assert.DoesNotContain("Verbete registrado", page, StringComparison.Ordinal);
    }
}
