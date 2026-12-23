using System.Net;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content.Writing;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Annotating;

/// <summary>
/// The decisions of criterion behind the real gates and the real routes: only the curation of the domain records one, what is missing or no longer in force comes back as typed and records
/// nothing, the taxonomy shows each decision with its date and the one that replaced it, and who annotates consults them beside an item assigned to them without opening its text.
/// </summary>
[Trait("Category", "Database")]
public sealed class CriteriaRouteTests
{
    private const string Missing = "/zqx-nao-existe-1330";
    private const string Count = "SELECT count(*)::text FROM content.criterion_decision";
    private const string Readings = "SELECT count(*)::text FROM public.custody_event WHERE step = 'pseudonymized_text_read'";
    private const string DayOfTheFirst = "SELECT to_char(decided_at AT TIME ZONE 'UTC', 'DD/MM/YYYY') FROM content.criterion_decision ORDER BY id LIMIT 1";

    [DatabaseFact]
    public async Task OnlyCurationRecordsACriterion()
    {
        await using var world = await ReversalScreensWorld.StartAsync();

        var asked = await world.GetAsync(ScreenPaths.Criteria, ReversalScreensWorld.Annotator);
        var sent = await world.PostAsync(ScreenPaths.Criteria, Typed(1), ReversalScreensWorld.Annotator);
        var missing = await world.GetAsync(Missing, ReversalScreensWorld.Annotator);
        var before = await world.ScalarAsync(Count);
        var form = await world.GetAsync(ScreenPaths.Criteria);
        var recorded = await world.PostAsync(ScreenPaths.Criteria, Typed(1));
        var after = await world.GetAsync(recorded.Location ?? Missing);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound), (missing.Status, asked.Status, sent.Status));
        Assert.Equal("0", before);
        Assert.Equal(HttpStatusCode.OK, form.Status);
        Assert.Equal(HttpStatusCode.SeeOther, recorded.Status);
        Assert.Matches($"^{ScreenPaths.Criteria}\\?registrada=[0-9a-f]{{64}}$", recorded.Location);
        Assert.Equal("1", await world.ScalarAsync(Count));
        Assert.DoesNotContain("Decisão registrada", form.Page, StringComparison.Ordinal);
        Assert.Contains("Decisão registrada", after.Page, StringComparison.Ordinal);
    }

    [DatabaseTheory]
    [InlineData(CriterionScreen.QuestionField, "Diga a pergunta que a decisão responde.")]
    [InlineData(CriterionScreen.DecisionField, "Diga o que foi decidido.")]
    [InlineData(CriterionScreen.ReasonField, "Diga por que foi decidido assim.")]
    public async Task DecisionWithAFieldMissingComesBackAsTyped(string field, string said)
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var typed = Typed(1);
        typed[field] = "  ";

        var refused = await world.PostAsync(ScreenPaths.Criteria, typed);

        Assert.Equal(HttpStatusCode.OK, refused.Status);
        Assert.Contains($"<p id=\"{field}-erro\" class=\"field__error\" role=\"alert\">{said}</p>", refused.Page, StringComparison.Ordinal);
        Assert.Single(refused.Page.Split("class=\"field__error\"")[1..]);
        Assert.All(typed.Values.Where(value => value.StartsWith("zqx", StringComparison.Ordinal)), value => Assert.Contains(value, refused.Page, StringComparison.Ordinal));
        Assert.Equal("0", await world.ScalarAsync(Count));
    }

    [DatabaseFact]
    public async Task OnlyADecisionInForceIsReplaced()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        await RecordAsync(world, Typed(1));
        var form = await world.GetAsync(ScreenPaths.Criteria);
        await RecordAsync(world, Typed(2, replaces: "1"));

        var again = await world.PostAsync(ScreenPaths.Criteria, Typed(3, replaces: "1"));
        var unreadable = await world.PostAsync(ScreenPaths.Criteria, Typed(3, replaces: "zqx"));

        Assert.Contains("<option value=\"1\">Decisão 0001 · zqx-pergunta-1</option>", form.Page, StringComparison.Ordinal);
        Assert.All([again, unreadable], refused =>
        {
            Assert.Equal(HttpStatusCode.OK, refused.Status);
            Assert.Contains("Esta decisão já não está em vigor; escolha outra ou nenhuma.", refused.Page, StringComparison.Ordinal);
            Assert.Contains("zqx-razao-3", refused.Page, StringComparison.Ordinal);
        });
        Assert.DoesNotContain("<option value=\"1\"", again.Page, StringComparison.Ordinal);
        Assert.Equal("2", await world.ScalarAsync(Count));
    }

    [DatabaseFact]
    public async Task WithTheKeyLostNothingIsRecordedAndTheTypedComesBack()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        world.LoseTheKey();

        var asked = await world.GetAsync(ScreenPaths.Criteria);
        var sent = await world.PostAsync(ScreenPaths.Criteria, Typed(1));

        Assert.Equal((HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable), (asked.Status, sent.Status));
        Assert.Contains("nada foi registrado", sent.Page, StringComparison.Ordinal);
        Assert.Contains("zqx-decisao-1", sent.Page, StringComparison.Ordinal);
        Assert.Equal("0", await world.ScalarAsync(Count));
    }

    [DatabaseFact]
    public async Task WithTheKeyLostAfterARefusalTheTypedComesBackWithTheChoiceMade()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        await RecordAsync(world, Typed(1));
        var typed = Typed(2, replaces: "1");
        typed[CriterionScreen.ReasonField] = "";
        // The refusal reads the key first, and the decisions in force read it again, when it is lost.
        world.BeforeTheNextKey(() =>
        {
            world.BeforeTheNextKey(() =>
            {
                world.LoseTheKey();
                return Task.CompletedTask;
            });
            return Task.CompletedTask;
        });

        var refused = await world.PostAsync(ScreenPaths.Criteria, typed);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.Status);
        Assert.Contains("nada foi registrado", refused.Page, StringComparison.Ordinal);
        Assert.Contains("zqx-decisao-2", refused.Page, StringComparison.Ordinal);
        Assert.Contains("<option value=\"1\" selected>Decisão 0001</option>", refused.Page, StringComparison.Ordinal);
        Assert.Equal("1", await world.ScalarAsync(Count));
    }

    [DatabaseTheory]
    [InlineData(null)]
    [InlineData("Anotação")]
    public async Task WhoLeavesTheCurationAfterTheGateIsForbiddenAndReadsNoDecision(string? nowHolds)
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        await RecordAsync(world, Typed(1));
        world.BeforeTheNextKey(() => SeededGrants.ChangeAsync(world.Submissions.Database, world.Curator, SubmissionWorld.NameOf(SubmissionWorld.Domain), nowHolds));

        var refused = await world.PostAsync(ScreenPaths.Criteria, Typed(2, replaces: "1"));

        Assert.Equal(HttpStatusCode.Forbidden, refused.Status);
        Assert.Contains("você já não é da Curadoria do acervo neste domínio, e nada foi registrado", refused.Page, StringComparison.Ordinal);
        Assert.Contains("zqx-decisao-2", refused.Page, StringComparison.Ordinal);
        Assert.Contains("<option value=\"1\" selected>Decisão 0001</option>", refused.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-pergunta-1", refused.Page, StringComparison.Ordinal);
        Assert.Equal("1", await world.ScalarAsync(Count));
    }

    [DatabaseFact]
    public async Task WithTheChainBrokenNothingIsRecordedAndTheTypedComesBack()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        _ = await world.ItemAsync();
        await world.BreakTheChainAsync();

        var sent = await world.PostAsync(ScreenPaths.Criteria, Typed(1));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, sent.Status);
        Assert.Contains("nada foi registrado", sent.Page, StringComparison.Ordinal);
        Assert.Contains("zqx-decisao-1", sent.Page, StringComparison.Ordinal);
        Assert.Equal("0", await world.ScalarAsync(Count));
    }

    [DatabaseFact]
    public async Task TaxonomyScreenShowsCriteriaWithTheirDate()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var none = await world.GetAsync(ScreenPaths.Codebook, ReversalScreensWorld.Annotator);
        await RecordAsync(world, Typed(1));
        await RecordAsync(world, Typed(2, replaces: "1"));
        var day = await world.ScalarAsync(DayOfTheFirst);

        var inForce = await world.GetAsync(ScreenPaths.Codebook, ReversalScreensWorld.Annotator);
        var every = await world.GetAsync($"{ScreenPaths.Codebook}?{CriteriaList.ReplacedKey}=true", ReversalScreensWorld.Annotator);

        Assert.Contains("Nenhuma decisão de critério registrada.", none.Page, StringComparison.Ordinal);
        Assert.Contains("zqx-razao-2", inForce.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-razao-1", inForce.Page, StringComparison.Ordinal);
        Assert.Matches($"Substitui a Decisão 0001, de <time [^>]+>{day}", inForce.Page);
        Assert.Contains("zqx-pergunta-1", every.Page, StringComparison.Ordinal);
        Assert.Matches($"Em vigor desde <time [^>]+>{day}", every.Page);
        Assert.Contains("Substituída", every.Page, StringComparison.Ordinal);
        Assert.Contains("<a href=\"#decisao-2\">Decisão 0002</a>", every.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("method=\"post\" action=\"/criterios\"", every.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ConsultingCriteriaOpensNoItemText()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var items = await world.MaterialAsync("document", ("zqx secao unica", new ItemStructure(0)));
        var address = ScreenPaths.MarkingCriteriaOf(items[0]);
        await RecordAsync(world, Typed(1));
        await RecordAsync(world, Typed(2, replaces: "1"));

        var inForce = await world.GetAsync(address, ReversalScreensWorld.Annotator);
        var every = await world.GetAsync($"{address}?{CriteriaList.ReplacedKey}=true", ReversalScreensWorld.Annotator);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (inForce.Status, every.Status));
        Assert.Contains("Em vigor em <time", inForce.Page, StringComparison.Ordinal);
        Assert.Contains("· 1 decisão", inForce.Page, StringComparison.Ordinal);
        Assert.Contains($"href=\"{ScreenPaths.MarkingItemOf(items[0])}\" data-swap=\"texto\">Voltar ao texto</a>", inForce.Page, StringComparison.Ordinal);
        Assert.Contains("zqx-decisao-2", inForce.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-decisao-1", inForce.Page, StringComparison.Ordinal);
        Assert.Contains("zqx-decisao-1", every.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx secao unica", inForce.Page + every.Page, StringComparison.Ordinal);
        Assert.Equal("0", await world.ScalarAsync(Readings));
    }

    [DatabaseFact]
    public async Task CriteriaOfAnItemNotAssignedAreAnAddressThatDoesNotExist()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var items = await world.MaterialAsync("document", ("zqx secao unica", new ItemStructure(0)));
        var outOfTheStock = await world.ItemOfAnOpenBatchAsync();
        await RecordAsync(world, Typed(1));

        var curating = await world.GetAsync(ScreenPaths.MarkingCriteriaOf(items[0]));
        var notAssigned = await world.GetAsync(ScreenPaths.MarkingCriteriaOf(outOfTheStock), ReversalScreensWorld.Annotator);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (curating.Status, notAssigned.Status));
        Assert.DoesNotContain("zqx-decisao-1", curating.Page + notAssigned.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task WithTheKeyLostTheConsultationSaysSoBesideTheForm()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var items = await world.MaterialAsync("document", ("zqx secao unica", new ItemStructure(0)));
        world.LoseTheKey();

        var shown = await world.GetAsync(ScreenPaths.MarkingCriteriaOf(items[0]), ReversalScreensWorld.Annotator);
        var taxonomy = await world.GetAsync(ScreenPaths.Codebook, ReversalScreensWorld.Annotator);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (shown.Status, taxonomy.Status));
        Assert.All([shown, taxonomy], page => Assert.Contains(CriteriaList.Unread, page.Page, StringComparison.Ordinal));
        Assert.Contains("Voltar ao texto", shown.Page, StringComparison.Ordinal);
    }

    private static async Task RecordAsync(ReversalScreensWorld world, Dictionary<string, string> typed) =>
        Assert.Equal(HttpStatusCode.SeeOther, (await world.PostAsync(ScreenPaths.Criteria, typed)).Status);

    private static Dictionary<string, string> Typed(int number, string replaces = "") => new(StringComparer.Ordinal)
    {
        [CriterionScreen.QuestionField] = $"zqx-pergunta-{number}",
        [CriterionScreen.DecisionField] = $"zqx-decisao-{number}",
        [CriterionScreen.ReasonField] = $"zqx-razao-{number}",
        [CriterionScreen.ReplacesField] = replaces,
    };
}
