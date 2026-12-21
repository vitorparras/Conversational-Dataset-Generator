using System.Globalization;
using System.Net;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Content.Writing;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Annotating;

/// <summary>
/// The doubts of who annotates behind the real gates and the real routes of the curation: only who curates the domain reads them, with no text of an item opened, each leads to the form
/// of the entry with its term, and only the entry recorded from one closes it.
/// </summary>
[Trait("Category", "Database")]
public sealed class GlossaryDoubtRouteTests
{
    private const string Term = "zqxduvida";
    private const string Readings = "SELECT count(*)::text FROM public.custody_event WHERE step LIKE '%text_read'";
    private const string Open = "SELECT count(*)::text FROM content.glossary_doubt WHERE answered_by IS NULL";
    private const string Entries = "SELECT count(*)::text FROM content.glossary_entry";

    [DatabaseFact]
    public async Task OnlyCurationReadsTheDoubts()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        _ = await RaisedAsync(world, Term);

        var curation = await world.GetAsync(ScreenPaths.Glossary);
        var annotator = await world.GetAsync(ScreenPaths.Glossary, ReversalScreensWorld.Annotator);
        var taxonomy = await world.GetAsync(ScreenPaths.Codebook, ReversalScreensWorld.Annotator);
        var elsewhere = await world.GetAsync(ScreenPaths.Glossary, world.Other);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.NotFound, HttpStatusCode.OK), (curation.Status, annotator.Status, elsewhere.Status));
        Assert.Contains(Term, curation.Page, StringComparison.Ordinal);
        Assert.All([annotator, taxonomy, elsewhere], page => Assert.DoesNotContain(Term, page.Page, StringComparison.Ordinal));
        Assert.Contains("Nenhuma dúvida aberta.", elsewhere.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task DoubtRepeatedIsListedOnceWithHowManyTimesItWasRaised()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        _ = await RaisedAsync(world, Term);
        var item = await RaisedAsync(world, Term.ToUpperInvariant());
        var other = await RaisedAsync(world, "zqxoutra");

        var listed = await world.GetAsync(ScreenPaths.Glossary);

        Assert.Equal(["zqxoutra", "ZQXDUVIDA"], Headings(listed.Page));
        Assert.Matches($"Item {other}, em <time ", listed.Page);
        Assert.Matches($"2 registros; o último no item {item}, em <time ", listed.Page);
    }

    [DatabaseFact]
    public async Task OpeningTheDoubtListOpensNoItemText()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        _ = await RaisedAsync(world, Term);

        var listed = await world.GetAsync(ScreenPaths.Glossary);
        var asked = await world.GetAsync(DoubtList.AddressOf(1));

        Assert.All([listed, asked], page =>
        {
            Assert.Contains(Term, page.Page, StringComparison.Ordinal);
            Assert.DoesNotContain("zqx secao", page.Page, StringComparison.Ordinal);
        });
        Assert.Equal("0", await world.ScalarAsync(Readings));
    }

    [DatabaseFact]
    public async Task EntryWrittenFromADoubtStartsWithItsTermAndClosesOnlyIt()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        _ = await RaisedAsync(world, Term);
        _ = await RaisedAsync(world, Term);
        _ = await RaisedAsync(world, "zqxoutra");

        var listed = await world.GetAsync(ScreenPaths.Glossary);
        var form = await world.GetAsync(DoubtList.AddressOf(2));
        var recorded = await world.PostAsync(ScreenPaths.Glossary, Typed(doubt: "2"));
        var after = await world.GetAsync(recorded.Location ?? ScreenPaths.Glossary);

        Assert.Contains($"href=\"{DoubtList.AddressOf(2)}\"", listed.Page, StringComparison.Ordinal);
        Assert.Matches($"<input[^>]* value=\"{Term}\"", form.Page);
        Assert.Contains($"<input type=\"hidden\" name=\"{DoubtList.DoubtKey}\" value=\"2\" />", form.Page, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.SeeOther, recorded.Status);
        Assert.Equal(["zqxoutra"], Headings(after.Page));
        Assert.Equal("1", await world.ScalarAsync(Open));
        Assert.NotEmpty(world.Log.Lines);
        Assert.DoesNotContain(world.Log.Lines, line => line.Contains(Term, StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task EntryOfItsOwnOrRefusedLeavesTheDoubtOpen()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        _ = await RaisedAsync(world, Term);
        var incomplete = Typed(doubt: "1");
        incomplete[GlossaryEntryScreen.MeaningField] = "";

        var refused = await world.PostAsync(ScreenPaths.Glossary, incomplete);
        var own = await world.PostAsync(ScreenPaths.Glossary, Typed(doubt: ""));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.SeeOther), (refused.Status, own.Status));
        Assert.Contains($"name=\"{DoubtList.DoubtKey}\" value=\"1\"", refused.Page, StringComparison.Ordinal);
        Assert.Equal(("1", "1"), (await world.ScalarAsync(Open), await world.ScalarAsync(Entries)));
    }

    [DatabaseFact]
    public async Task DoubtNoLongerOpenIsSaidBeforeAnythingIsRecordedAndTheEntryStillCanBe()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        _ = await RaisedAsync(world, Term);
        _ = await world.PostAsync(ScreenPaths.Glossary, Typed(doubt: "1"));

        var late = await world.GetAsync(DoubtList.AddressOf(1));
        var typed = Typed(doubt: "1");
        typed[GlossaryEntryScreen.TermField] = "zqx-digitado";
        var warned = await world.PostAsync(ScreenPaths.Glossary, typed);
        var afterWarned = await world.ScalarAsync(Entries);
        typed[DoubtList.DoubtKey] = "";
        var recorded = await world.PostAsync(ScreenPaths.Glossary, typed);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.SeeOther), (late.Status, warned.Status, recorded.Status));
        Assert.Contains(GlossaryEntryScreen.DoubtClosed, late.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(Term, late.Page, StringComparison.Ordinal);
        Assert.Contains(GlossaryEntryScreen.DoubtNotOpen, warned.Page, StringComparison.Ordinal);
        Assert.Matches("<input[^>]* value=\"zqx-digitado\"", warned.Page);
        Assert.All([late, warned], page => Assert.DoesNotContain($"name=\"{DoubtList.DoubtKey}\"", page.Page, StringComparison.Ordinal));
        Assert.Equal("1", afterWarned);
        Assert.Equal("2", await world.ScalarAsync(Entries));
    }

    [DatabaseFact]
    public async Task SameFormSentTwiceIsToldItsOwnEntryMayHaveClosedTheDoubtAndRecordsOneEntry()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        _ = await RaisedAsync(world, Term);

        var first = await world.PostAsync(ScreenPaths.Glossary, Typed(doubt: "1"));
        var second = await world.PostAsync(ScreenPaths.Glossary, Typed(doubt: "1"));

        Assert.Equal((HttpStatusCode.SeeOther, HttpStatusCode.OK), (first.Status, second.Status));
        Assert.Contains("se você o enviou duas vezes, ele mesmo pode ter encerrado a dúvida", second.Page, StringComparison.Ordinal);
        Assert.Equal("1", await world.ScalarAsync(Entries));
    }

    [DatabaseFact]
    public async Task DoubtThatDoesNotOpenIsSaidAndHoldsTheEntryWrittenFromIt()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        _ = await RaisedAsync(world, Term);
        await world.Submissions.Database.ExecuteAsSuperuserAsync(
            "ALTER TABLE content.glossary_doubt DISABLE TRIGGER USER; "
            + "UPDATE content.glossary_doubt SET term = set_byte(term, length(term) - 1, get_byte(term, length(term) - 1) # 1); "
            + "ALTER TABLE content.glossary_doubt ENABLE TRIGGER USER");

        var listed = await world.GetAsync(ScreenPaths.Glossary);
        var fromIt = await world.PostAsync(ScreenPaths.Glossary, Typed(doubt: "1"));
        var own = await world.PostAsync(ScreenPaths.Glossary, Typed(doubt: ""));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.ServiceUnavailable, HttpStatusCode.SeeOther), (listed.Status, fromIt.Status, own.Status));
        Assert.Contains(DoubtList.Unread, listed.Page, StringComparison.Ordinal);
        Assert.Contains("nada foi registrado", fromIt.Page, StringComparison.Ordinal);
        Assert.Equal("1", await world.ScalarAsync(Entries));
    }

    [DatabaseTheory]
    [InlineData(null)]
    [InlineData("Anotação")]
    public async Task WhoLeavesTheCurationAfterTheGateGetsTheEntryAsTypedAndReadsNothing(string? nowHolds)
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        _ = await world.PostAsync(ScreenPaths.Glossary, Typed(doubt: ""));
        _ = await RaisedAsync(world, Term);
        world.BeforeTheNextKey(() => SeededGrants.ChangeAsync(world.Submissions.Database, world.Curator, SubmissionWorld.NameOf(SubmissionWorld.Domain), nowHolds));
        var typed = Typed(doubt: "1");
        typed[GlossaryEntryScreen.TermField] = "zqx-digitado";
        typed[GlossaryEntryScreen.ReplacesField] = "1";

        var refused = await world.PostAsync(ScreenPaths.Glossary, typed);

        Assert.Equal(HttpStatusCode.Forbidden, refused.Status);
        Assert.Contains("você já não é da Curadoria do acervo neste domínio, e nada foi registrado", refused.Page, StringComparison.Ordinal);
        Assert.Contains("zqx-digitado", refused.Page, StringComparison.Ordinal);
        Assert.Contains("<option value=\"1\" selected>Verbete 1</option>", refused.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(Term, refused.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-termo", refused.Page, StringComparison.Ordinal);
        Assert.Equal(("1", "1"), (await world.ScalarAsync(Open), await world.ScalarAsync(Entries)));
    }

    // The item the doubt is on, one of its own, assigned to who annotates.
    private static async Task<string> RaisedAsync(ReversalScreensWorld world, string term)
    {
        var token = TestContext.Current.CancellationToken;
        var item = (await world.MaterialAsync("document", ("zqx secao unica", new ItemStructure(0))))[0];
        var source = world.Submissions.DataSource;
        var clearance = Assert.NotNull(await new Annotations(source, TimeProvider.System, SeededAnnotations.Alike).ClearanceOfAsync(ReversalScreensWorld.Annotator, 1, item, token));
        var raised = await new GlossaryDoubts(source, world.Submissions.Content, TimeProvider.System).RaiseAsync(1, ReversalScreensWorld.Annotator, new(item, clearance, term), token);
        Assert.Equal(GlossaryDoubtOutcome.Raised, raised);
        return item.ToString(CultureInfo.InvariantCulture);
    }

    private static IEnumerable<string> Headings(string page) => page.Split("<h3>")[1..].Select(rest => rest.Split("</h3>")[0]);

    private static Dictionary<string, string> Typed(string doubt) => new(StringComparer.Ordinal)
    {
        [GlossaryEntryScreen.TermField] = "zqx-termo",
        [GlossaryEntryScreen.MeaningField] = "zqx-sentido",
        [GlossaryEntryScreen.CommonField] = "",
        [GlossaryEntryScreen.DistinctionField] = "",
        [GlossaryEntryScreen.ContextField] = "zqx-contexto",
        [GlossaryEntryScreen.ExampleField] = "zqx-exemplo",
        [GlossaryEntryScreen.ReplacesField] = "",
        [DoubtList.DoubtKey] = doubt,
    };
}
