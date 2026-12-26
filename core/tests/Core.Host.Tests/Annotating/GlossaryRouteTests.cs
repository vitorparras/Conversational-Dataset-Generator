using System.Globalization;
using System.Net;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Submissions;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content.Writing;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Annotating;

/// <summary>
/// The glossary behind the real gates and the real routes: only the curation of the domain records an entry, which who annotates sees once it was checked, an example that occurs in the material refuses it without saying where, the
/// taxonomy shows each entry with its date and the one that replaced it, and who annotates consults and searches it beside an item assigned to them without opening its text.
/// </summary>
[Trait("Category", "Database")]
public sealed class GlossaryRouteTests
{
    private const string Missing = "/zqx-nao-existe-1320";
    private const string Count = "SELECT count(*)::text FROM content.glossary_entry";
    private const string Readings = "SELECT count(*)::text FROM public.custody_event WHERE step LIKE '%text_read'";
    private const string DayOfTheFirst = "SELECT to_char(written_at AT TIME ZONE 'UTC', 'DD/MM/YYYY') FROM content.glossary_entry ORDER BY id LIMIT 1";

    // Each reading of the item, by whom: the system has no person.
    private const string Readers =
        "SELECT string_agg(concat_ws(':', step, coalesce(actor_person_id::text, 'sistema')), ',' ORDER BY sequence) FROM public.custody_event WHERE step LIKE '%text_read'";

    [DatabaseFact]
    public async Task OnlyCurationWritesAnEntry()
    {
        await using var world = await ReversalScreensWorld.StartAsync();

        var asked = await world.GetAsync(ScreenPaths.Glossary, ReversalScreensWorld.Annotator);
        var sent = await world.PostAsync(ScreenPaths.Glossary, Typed(1), ReversalScreensWorld.Annotator);
        var missing = await world.GetAsync(Missing, ReversalScreensWorld.Annotator);
        var before = await world.ScalarAsync(Count);
        var form = await world.GetAsync(ScreenPaths.Glossary);
        var recorded = await world.PostAsync(ScreenPaths.Glossary, Typed(1));
        var after = await world.GetAsync(recorded.Location ?? Missing);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound), (missing.Status, asked.Status, sent.Status));
        Assert.Equal("0", before);
        Assert.Equal(HttpStatusCode.OK, form.Status);
        Assert.Equal(HttpStatusCode.SeeOther, recorded.Status);
        Assert.Matches($"^{ScreenPaths.Glossary}\\?registrado=[0-9a-f]{{64}}$", recorded.Location);
        Assert.Equal("1", await world.ScalarAsync(Count));
        Assert.DoesNotContain(GlossaryEntryScreen.RecordedSaid, form.Page, StringComparison.Ordinal);
        Assert.Contains(GlossaryEntryScreen.RecordedSaid, after.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task EntryBeingCheckedIsShownToTheCurationAloneWithHowFarItWent()
    {
        await using var world = await ReversalScreensWorld.StartAsync();

        _ = await world.PostAsync(ScreenPaths.Glossary, Typed(1));
        var (waiting, unseen) = (await world.GetAsync(ScreenPaths.Codebook), await world.GetAsync(ScreenPaths.Codebook, ReversalScreensWorld.Annotator));
        await world.CheckGlossaryAsync();
        var (holding, seen) = (await world.GetAsync(ScreenPaths.Codebook), await world.GetAsync(ScreenPaths.Codebook, ReversalScreensWorld.Annotator));

        Assert.Contains("Em conferência: ainda não começou", waiting.Page, StringComparison.Ordinal);
        Assert.Contains("Nenhum verbete registrado.", unseen.Page, StringComparison.Ordinal);
        Assert.Contains("Valendo", holding.Page, StringComparison.Ordinal);
        Assert.Contains("zqx-sentido-1", seen.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("Valendo", seen.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task EntryWithAChangeBeingCheckedStillHoldsAndIsNotOfferedToBeReplaced()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        await RecordAsync(world, Typed(1));

        _ = await world.PostAsync(ScreenPaths.Glossary, Typed(2, replaces: "1"));
        var annotating = await world.GetAsync(ScreenPaths.Codebook, ReversalScreensWorld.Annotator);
        var curating = await world.GetAsync(ScreenPaths.Codebook);
        var form = await world.GetAsync(ScreenPaths.Glossary);

        Assert.Contains("zqx-sentido-1", annotating.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-sentido-2", annotating.Page, StringComparison.Ordinal);
        Assert.Contains(GlossaryCheckMark.HoldsMeanwhile, curating.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("<option value=\"1\"", form.Page, StringComparison.Ordinal);
    }

    [DatabaseTheory]
    [InlineData(GlossaryEntryScreen.TermField)]
    [InlineData(GlossaryEntryScreen.MeaningField)]
    [InlineData(GlossaryEntryScreen.CommonField)]
    [InlineData(GlossaryEntryScreen.DistinctionField)]
    [InlineData(GlossaryEntryScreen.ContextField)]
    [InlineData(GlossaryEntryScreen.ExampleField)]
    public async Task EntryWithAFieldMissingComesBackAsTyped(string field)
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var typed = Typed(1);
        typed[field] = "  ";

        var refused = await world.PostAsync(ScreenPaths.Glossary, typed);

        Assert.Equal(HttpStatusCode.OK, refused.Status);
        Assert.Contains($"<p id=\"{field}-erro\" class=\"field__error\" role=\"alert\">", refused.Page, StringComparison.Ordinal);
        Assert.Single(refused.Page.Split("class=\"field__error\"")[1..]);
        Assert.All(typed.Values.Where(value => value.StartsWith("zqx", StringComparison.Ordinal)), value => Assert.Contains(value, refused.Page, StringComparison.Ordinal));
        Assert.Equal("0", await world.ScalarAsync(Count));
    }

    [DatabaseFact]
    public async Task EntryWithTheOnlyMeaningOfTheTermIsRecorded()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var typed = Typed(1);
        (typed[GlossaryEntryScreen.CommonField], typed[GlossaryEntryScreen.DistinctionField]) = ("", "");

        await RecordAsync(world, typed);

        var shown = await world.GetAsync(ScreenPaths.Codebook, ReversalScreensWorld.Annotator);
        Assert.Contains("zqx-sentido-1", shown.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("<dt>No uso comum</dt>", shown.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("<dt>Distinção</dt>", shown.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task OnlyAnEntryInForceIsReplaced()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        await RecordAsync(world, Typed(1));
        var day = await world.ScalarAsync(DayOfTheFirst);
        var form = await world.GetAsync(ScreenPaths.Glossary);
        await RecordAsync(world, Typed(2, replaces: "1"));

        var again = await world.PostAsync(ScreenPaths.Glossary, Typed(3, replaces: "1"));
        var unreadable = await world.PostAsync(ScreenPaths.Glossary, Typed(3, replaces: "zqx"));

        Assert.Contains($"<option value=\"1\">zqx-termo-1 · desde {day}</option>", form.Page, StringComparison.Ordinal);
        Assert.All([again, unreadable], refused =>
        {
            Assert.Equal(HttpStatusCode.OK, refused.Status);
            Assert.Contains("Este verbete já não está em vigor, ou uma mudança dele está em conferência; escolha outro ou nenhum.", refused.Page, StringComparison.Ordinal);
            Assert.Contains("zqx-contexto-3", refused.Page, StringComparison.Ordinal);
        });
        Assert.DoesNotContain("<option value=\"1\"", again.Page, StringComparison.Ordinal);
        Assert.Equal("2", await world.ScalarAsync(Count));
    }

    [DatabaseFact]
    public async Task ExampleFoundInTheMaterialIsRefusedWithoutSayingWhere()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var items = await world.MaterialAsync("document", ("zqx secao unica que segue", new ItemStructure(0)));
        var typed = Typed(1);
        typed[GlossaryEntryScreen.ExampleField] = "ZQX  secao unica";

        await RecordAsync(world, typed);
        var refused = await world.GetAsync(ScreenPaths.Codebook);
        var annotating = await world.GetAsync(ScreenPaths.Codebook, ReversalScreensWorld.Annotator);
        var form = await world.GetAsync(GlossaryCheckMark.AddressOf(1));

        Assert.Contains(GlossaryCheckMark.ExampleFound, refused.Page, StringComparison.Ordinal);
        Assert.Contains($"href=\"{GlossaryCheckMark.AddressOf(1)}\"", refused.Page, StringComparison.Ordinal);
        Assert.Contains("Nenhum verbete registrado.", annotating.Page, StringComparison.Ordinal);
        Assert.Contains($"<p id=\"{GlossaryEntryScreen.ExampleField}-erro\" class=\"field__error\" role=\"alert\">", form.Page, StringComparison.Ordinal);
        Assert.Contains("zqx-contexto-1", form.Page, StringComparison.Ordinal);
        Assert.All([refused.Page, form.Page], page =>
        {
            Assert.DoesNotContain("secao unica", page, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain($"/itens/{items[0].ToString(CultureInfo.InvariantCulture)}", page, StringComparison.Ordinal);
        });
    }

    /// <summary>The example of the glossary comes in the raw text of a submission and the one of the taxonomy in another; each was on its screens before, and is on none after.</summary>
    [DatabaseFact]
    public async Task WithheldExampleIsOnNoScreen()
    {
        // The end of the example of the first category, which the taxonomy as data carries without an accent to escape.
        const string ofTheTaxonomy = "tico zqx um";
        const string told = "Exemplo retirado: aparece no material.";
        await using var world = await ReversalScreensWorld.StartAsync();
        await world.LoadTaxonomyAsync();
        await RecordAsync(world, Typed(1));
        var items = await world.MaterialAsync("document", ("zqx secao unica", new ItemStructure(0)));
        var before = await EveryScreenAsync();

        var (submitted, _) = await world.Submissions.SubmitUntilKeptAsync(SubmissionWorld.Messages(("ZQXUM", "antes ZQX-exemplo-1 depois"), ("ZQXDOIS", "antes exemplo sintético zqx um depois")));
        var after = await EveryScreenAsync();

        Assert.Equal(SubmissionState.Accepted, submitted.State);
        Assert.All(before[..4], screen => Assert.Contains(ofTheTaxonomy, screen.Page, StringComparison.Ordinal));
        Assert.All([before[0], before[1], before[4]], screen => Assert.Contains("zqx-exemplo-1", screen.Page, StringComparison.Ordinal));
        Assert.All(after, screen =>
        {
            Assert.Equal(HttpStatusCode.OK, screen.Status);
            Assert.DoesNotContain("zqx-exemplo-1", screen.Page, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(ofTheTaxonomy, screen.Page, StringComparison.OrdinalIgnoreCase);
        });
        Assert.Equal([2, 0, 0, 0, 0, 0, 0, 0], after.Select(screen => screen.Page.Split(told).Length - 1));

        // The taxonomy to the curation, to who annotates and as data, the form of an item with the glossary and the criteria beside it, and the two forms of the curation.
        async Task<Reply[]> EveryScreenAsync() =>
        [
            await world.GetAsync(ScreenPaths.Codebook),
            await world.GetAsync(ScreenPaths.Codebook, ReversalScreensWorld.Annotator),
            await world.GetAsync(CodebookEndpoint.Route, ReversalScreensWorld.Annotator),
            await world.GetAsync(ScreenPaths.MarkingItemOf(items[0]), ReversalScreensWorld.Annotator),
            await world.GetAsync(ScreenPaths.MarkingGlossaryOf(items[0]), ReversalScreensWorld.Annotator),
            await world.GetAsync(ScreenPaths.MarkingCriteriaOf(items[0]), ReversalScreensWorld.Annotator),
            await world.GetAsync(ScreenPaths.Glossary),
            await world.GetAsync(ScreenPaths.Criteria),
        ];
    }

    [DatabaseFact]
    public async Task ExampleCheckIsRecordedAsASystemRead()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        _ = await world.MaterialAsync("document", ("zqx secao unica", new ItemStructure(0)));

        await RecordAsync(world, Typed(1));

        Assert.Equal("raw_text_read:sistema,pseudonymized_text_read:sistema", await world.ScalarAsync(Readers));
    }

    [DatabaseFact]
    public async Task ItemThatDoesNotOpenRefusesTheEntryAndIsOnlyCounted()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        _ = await world.MaterialAsync("document", ("zqx secao um", new ItemStructure(0)), ("zqx secao dois", new ItemStructure(1)));
        await world.Submissions.Database.ExecuteAsSuperuserAsync(
            "ALTER TABLE content.item_text DISABLE TRIGGER USER; "
            + "UPDATE content.item_text SET raw_text = set_byte(raw_text, length(raw_text) - 1, get_byte(raw_text, length(raw_text) - 1) # 1); "
            + "ALTER TABLE content.item_text ENABLE TRIGGER USER");

        await RecordAsync(world, Typed(1));
        var refused = await world.GetAsync(ScreenPaths.Codebook);
        var form = await world.GetAsync(GlossaryCheckMark.AddressOf(1));

        Assert.Contains("2 itens do material não puderam ser abertos", refused.Page, StringComparison.Ordinal);
        Assert.Contains("zqx-contexto-1", form.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(GlossaryCheckMark.ExampleFound, refused.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx secao", refused.Page + form.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task WithTheKeyLostNothingIsRecordedAndTheTypedComesBack()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        world.LoseTheKey();

        var asked = await world.GetAsync(ScreenPaths.Glossary);
        var sent = await world.PostAsync(ScreenPaths.Glossary, Typed(1));

        Assert.Equal((HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable), (asked.Status, sent.Status));
        Assert.Contains("nada foi registrado", sent.Page, StringComparison.Ordinal);
        Assert.Contains("zqx-contexto-1", sent.Page, StringComparison.Ordinal);
        Assert.Equal("0", await world.ScalarAsync(Count));
    }

    /// <summary>The phone of the material is masked on the way in, so the example is in the text as it is kept, and not in the original.</summary>
    [DatabaseFact]
    public async Task ExampleOnlyInThePseudonymizedTextIsWithheldWhenTheMaterialArrives()
    {
        const string example = "[contato] zqx depois";
        await using var world = await ReversalScreensWorld.StartAsync();
        await world.LoadTaxonomyAsync();
        var typed = Typed(1);
        typed[GlossaryEntryScreen.ExampleField] = example;
        await RecordAsync(world, typed);
        var before = await world.GetAsync(ScreenPaths.Codebook);

        var (submitted, _) = await world.Submissions.SubmitUntilKeptAsync(SubmissionWorld.Messages(("ZQXUM", "antes (00) 90000-0000 zqx depois")));
        var after = await world.GetAsync(ScreenPaths.Codebook);

        Assert.Equal(SubmissionState.Accepted, submitted.State);
        Assert.Contains(example, before.Page, StringComparison.Ordinal);
        Assert.Contains("zqx-sentido-1", after.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(example, after.Page, StringComparison.Ordinal);
        Assert.Contains("Exemplo retirado: aparece no material.", after.Page, StringComparison.Ordinal);
    }

    // There is no material to look in, so what meets the broken chain is the recording itself.
    [DatabaseFact]
    public async Task WithTheChainBrokenNothingIsRecordedAndTheTypedComesBack()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        await RecordAsync(world, Typed(1));
        await world.BreakTheChainAsync();

        var sent = await world.PostAsync(ScreenPaths.Glossary, Typed(2));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, sent.Status);
        Assert.Contains("nada foi registrado", sent.Page, StringComparison.Ordinal);
        Assert.Contains("zqx-contexto-2", sent.Page, StringComparison.Ordinal);
        Assert.Equal("1", await world.ScalarAsync(Count));
    }

    [DatabaseFact]
    public async Task TaxonomyScreenShowsTheGlossary()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var none = await world.GetAsync(ScreenPaths.Codebook, ReversalScreensWorld.Annotator);
        await RecordAsync(world, Typed(1));
        await RecordAsync(world, Typed(2, replaces: "1"));
        var day = await world.ScalarAsync(DayOfTheFirst);

        var inForce = await world.GetAsync(ScreenPaths.Codebook, ReversalScreensWorld.Annotator);
        var every = await world.GetAsync($"{ScreenPaths.Codebook}?{GlossaryList.ReplacedKey}=true", ReversalScreensWorld.Annotator);

        Assert.Contains("Nenhum verbete registrado.", none.Page, StringComparison.Ordinal);
        Assert.Contains("zqx-sentido-2", inForce.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-sentido-1", inForce.Page, StringComparison.Ordinal);
        Assert.Matches($"Substitui o verbete de <time [^>]+>{day}", inForce.Page);
        Assert.Contains("zqx-sentido-1", every.Page, StringComparison.Ordinal);
        Assert.Matches($"Desde <time [^>]+>{day}", every.Page);
        Assert.Contains("Substituído", every.Page, StringComparison.Ordinal);
        Assert.Contains("<a href=\"#verbete-2\">verbete de <time", every.Page, StringComparison.Ordinal);
        Assert.DoesNotContain($"action=\"{ScreenPaths.Glossary}\"", every.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task SearchOfTheTaxonomyFindsByAnyTextAndLeavesTheTermOutOfAddressesAndLog()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        await RecordAsync(world, Typed(1));
        await RecordAsync(world, Typed(2));
        var search = new Dictionary<string, string>(StringComparer.Ordinal) { [GlossaryList.TermKey] = " ZQX-Contexto-2 " };

        var found = await world.PostAsync(ScreenPaths.Codebook, search, ReversalScreensWorld.Annotator);
        var byAddress = await world.GetAsync($"{ScreenPaths.Codebook}?{GlossaryList.TermKey}=zqx-contexto-2", ReversalScreensWorld.Annotator);

        Assert.Equal((HttpStatusCode.OK, null), (found.Status, found.Location));
        Assert.Contains("1 verbete com “ZQX-Contexto-2”.", found.Page, StringComparison.Ordinal);
        Assert.Contains("zqx-sentido-2", found.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-sentido-1", found.Page, StringComparison.Ordinal);
        Assert.Contains("zqx-sentido-1", byAddress.Page, StringComparison.Ordinal);
        Assert.DoesNotContain($"{GlossaryList.TermKey}=", found.Page, StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(world.Log.Lines);
        Assert.DoesNotContain(world.Log.Lines, line => line.Contains("ZQX-Contexto-2", StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task SearchLongerThanTheFieldTakesIsCut()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var search = new Dictionary<string, string>(StringComparer.Ordinal) { [GlossaryList.TermKey] = new string('z', 201) };

        var searched = await world.PostAsync(ScreenPaths.Codebook, search, ReversalScreensWorld.Annotator);

        Assert.Contains($"Nenhum verbete com “{new string('z', 200)}”.", searched.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task SearchIsNotCutInTheMiddleOfAnEmoji()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var search = new Dictionary<string, string>(StringComparer.Ordinal) { [GlossaryList.TermKey] = new string('z', 199) + "😀" };

        var searched = await world.PostAsync(ScreenPaths.Codebook, search, ReversalScreensWorld.Annotator);

        Assert.Contains($"Nenhum verbete com “{new string('z', 199)}”.", searched.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task TaxonomyLeadsOnlyTheCurationToTheFormThatRecordsAnEntry()
    {
        const string Link = "href=\"/glossario\">Registrar verbete</a>";
        await using var world = await ReversalScreensWorld.StartAsync();

        var curation = await world.GetAsync(ScreenPaths.Codebook);
        var annotator = await world.GetAsync(ScreenPaths.Codebook, ReversalScreensWorld.Annotator);
        var searched = await world.PostAsync(ScreenPaths.Codebook, new Dictionary<string, string>(StringComparer.Ordinal) { [GlossaryList.TermKey] = "zqx" });

        Assert.All([curation, searched], page => Assert.Single(page.Page.Split(Link)[1..]));
        Assert.DoesNotContain(Link, annotator.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ConsultingTheGlossaryOpensNoItemText()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        await RecordAsync(world, Typed(1));
        await RecordAsync(world, Typed(2));
        var items = await world.MaterialAsync("document", ("zqx secao unica", new ItemStructure(0)));
        var address = ScreenPaths.MarkingGlossaryOf(items[0]);

        var consulted = await world.GetAsync(address, ReversalScreensWorld.Annotator);
        var searched = await world.PostAsync(address, new Dictionary<string, string>(StringComparer.Ordinal) { [GlossaryList.TermKey] = "zqx-termo-2" }, ReversalScreensWorld.Annotator);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (consulted.Status, searched.Status));
        Assert.Contains($"href=\"{ScreenPaths.MarkingItemOf(items[0])}\" data-swap=\"texto\">Voltar ao texto</a>", consulted.Page, StringComparison.Ordinal);
        Assert.Contains("zqx-sentido-1", consulted.Page, StringComparison.Ordinal);
        Assert.Contains("zqx-sentido-2", searched.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-sentido-1", searched.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx secao unica", consulted.Page + searched.Page, StringComparison.Ordinal);
        Assert.Equal("0", await world.ScalarAsync(Readings));
    }

    [DatabaseFact]
    public async Task GlossaryOfAnItemNotAssignedIsAnAddressThatDoesNotExist()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        await RecordAsync(world, Typed(1));
        var items = await world.MaterialAsync("document", ("zqx secao unica", new ItemStructure(0)));
        var outOfTheStock = await world.ItemOfAnOpenBatchAsync();
        var search = new Dictionary<string, string>(StringComparer.Ordinal) { [GlossaryList.TermKey] = "zqx" };

        Reply[] answers =
        [
            await world.GetAsync(ScreenPaths.MarkingGlossaryOf(items[0])),
            await world.PostAsync(ScreenPaths.MarkingGlossaryOf(items[0]), search),
            await world.GetAsync(ScreenPaths.MarkingGlossaryOf(outOfTheStock), ReversalScreensWorld.Annotator),
            await world.PostAsync(ScreenPaths.MarkingGlossaryOf(outOfTheStock), search, ReversalScreensWorld.Annotator),
        ];

        Assert.All(answers, answer =>
        {
            Assert.Equal(HttpStatusCode.NotFound, answer.Status);
            Assert.DoesNotContain("zqx-sentido-1", answer.Page, StringComparison.Ordinal);
        });
    }

    [DatabaseFact]
    public async Task WithTheKeyLostTheConsultationSaysSoBesideTheForm()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var items = await world.MaterialAsync("document", ("zqx secao unica", new ItemStructure(0)));
        world.LoseTheKey();

        var shown = await world.GetAsync(ScreenPaths.MarkingGlossaryOf(items[0]), ReversalScreensWorld.Annotator);
        var taxonomy = await world.GetAsync(ScreenPaths.Codebook, ReversalScreensWorld.Annotator);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (shown.Status, taxonomy.Status));
        Assert.All([shown, taxonomy], page => Assert.Contains(GlossaryList.Unread, page.Page, StringComparison.Ordinal));
        Assert.Contains("Voltar ao texto", shown.Page, StringComparison.Ordinal);
    }

    /// <summary>Records the entry by the form and checks it, as the worker of the host does after it.</summary>
    private static async Task RecordAsync(ReversalScreensWorld world, Dictionary<string, string> typed)
    {
        Assert.Equal(HttpStatusCode.SeeOther, (await world.PostAsync(ScreenPaths.Glossary, typed)).Status);
        await world.CheckGlossaryAsync();
    }

    private static Dictionary<string, string> Typed(int number, string replaces = "") => new(StringComparer.Ordinal)
    {
        [GlossaryEntryScreen.TermField] = $"zqx-termo-{number}",
        [GlossaryEntryScreen.MeaningField] = $"zqx-sentido-{number}",
        [GlossaryEntryScreen.CommonField] = $"zqx-comum-{number}",
        [GlossaryEntryScreen.DistinctionField] = $"zqx-distincao-{number}",
        [GlossaryEntryScreen.ContextField] = $"zqx-contexto-{number}",
        [GlossaryEntryScreen.ExampleField] = $"zqx-exemplo-{number}",
        [GlossaryEntryScreen.ReplacesField] = replaces,
    };
}
