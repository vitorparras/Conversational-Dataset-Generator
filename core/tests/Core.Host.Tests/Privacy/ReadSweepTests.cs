using System.Net;
using System.Text.RegularExpressions;
using Core.Boundary.Text;
using Core.Host.Campaigning;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Ingestion.Pseudonymizing;
using Core.Persistence.Content;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Core.Host.Tests.Privacy;

/// <summary>
/// The map is the only way back (issue #106): with material seeded and processed, no read of the inventory returns an original to a person with no authorization of reversal, asked as a
/// browser asks and as a client of the interface does; a read that returns the sanitized text is caught and named; a failure in the middle of the processing reaches the reader without
/// an original; the record of access of the whole flow holds no original and names the purpose of the reading of the text; and a read mapped outside the inventory fails
/// its check.
/// </summary>
[Trait("Category", "Database")]
public sealed partial class ReadSweepTests
{
    private const string Planted = "/zqx-plantada-0106";
    private const string Nowhere = "/zqx-sem-endereco-0106";

    /// <summary>The record of access as the database keeps it: each event of the chain as its whole row, then the purpose of the grant its reference names, if any.</summary>
    private const string AccessRecord =
        "SELECT e::text || ' ' || e.step || '|' || coalesce(g.purpose, '') FROM public.custody_event e "
        + "LEFT JOIN public.domain_grant g ON e.reference = 'concessao/' || g.id ORDER BY e.sequence";

    /// <summary>What the name of a read followed to the address another one led to holds between the two.</summary>
    private const string Followed = " -> ";

    /// <summary>
    /// The reads swept whose every address answers the same and never a page, and how: no rerun is ever started there, since no step of the sanitization changed its version; and the
    /// revelation opens only for a request authorized, which a person with no authorization of reversal never holds, so it leads to the request, whose page is read in its place; the
    /// reading of an item to annotate answers only the annotation of the domain, and the curator who sweeps reads it as an address that does not exist, so
    /// <see cref="WhoAnnotatesReadsNoSeededValueInTheItemToAnnotate"/> reads it by who annotates; and the two readings of a divergence answer only the arbitration, so
    /// <see cref="WhoArbitratesReadsNoSeededValueInTheTwoReadings"/> reads them; and the stretch that stopped an export opens only to who approved its request, and no export is asked for
    /// here. Every other read answers a page at least at one of its addresses, so that the sweep reads a page and not a refusal nor a way to another one.
    /// </summary>
    private static readonly Dictionary<string, HttpStatusCode> Fixed = new(StringComparer.Ordinal)
    {
        ["/sanitizacao/reexecucoes/{id:long}"] = HttpStatusCode.NotFound,
        ["/reversao/meus-pedidos/{id:long}/revelar"] = HttpStatusCode.SeeOther,
        ["/anotar/itens/{id:long}"] = HttpStatusCode.NotFound,
        ["/anotar/itens/{id:long}/criterios"] = HttpStatusCode.NotFound,
        ["/anotar/itens/{id:long}/glossario"] = HttpStatusCode.NotFound,
        ["/arbitragem/{id:long}"] = HttpStatusCode.NotFound,
        ["/exportacoes/{id:long}/liberar/{finding:long}"] = HttpStatusCode.NotFound,
    };

    /// <summary>
    /// What a page would carry of the annotation swept: its category and its axis, of a version of their own, since the taxonomy of the domain shows its labels to whoever annotates.
    /// </summary>
    private static readonly string[] AnnotationLabels = ["zqx-varrida", "zqx-giro"];

    [DatabaseFact]
    public async Task NoReadWithoutReversalReturnsASeededValue()
    {
        await using var world = await ReadSweepWorld.StartAsync();

        var read = await ReadsAsync(world, [.. ReadInventory.Swept.SelectMany(world.AddressesOf), Nowhere]);
        read.Add(await TextOfTheItemAsync(world, world.Curator));

        Assert.Empty(Leaks(read));
        Assert.DoesNotContain(read, answer => (int)answer.Reply.Status >= 500);
        Assert.Empty(
            from pattern in ReadInventory.Swept
            let answers = world.AddressesOf(pattern).Select(address => Answer(read, $"GET {address} (page)")).ToList()
            where Fixed.TryGetValue(pattern, out var fixedStatus) ? answers.Exists(answer => answer.Status != fixedStatus) : !answers.Exists(answer => IsPage(answer.Status))
            select $"{pattern}: {string.Join(',', answers.Select(answer => $"{(int)answer.Status} {answer.Location}"))}");

        // Every way to another address is followed, as a browser follows it, to a page of the host, which the search of the originals above read too.
        Assert.Empty(
            from answer in read
            where (int)answer.Reply.Status is >= 300 and < 400 && !answer.Name.Contains(Followed, StringComparison.Ordinal)
            where !read.Exists(next => next.Name == $"{answer.Name}{Followed}{answer.Reply.Location}" && IsPage(next.Reply.Status))
            select $"{answer.Name}: {answer.Reply.Location}");
        Assert.Equal($"/reversao/meus-pedidos/{world.Reversal}", Answer(read, $"GET /reversao/meus-pedidos/{world.Reversal}/revelar (page)").Location);
        var review = Answer(read, $"GET {SampleReviewWorld.RouteOf(world.Open)} (page)");
        Assert.Equal(HttpStatusCode.OK, review.Status);
        Assert.All(TextsShown(review.Page, count: 2), text => Assert.Single(ReadSweepWorld.Marker().Matches(text)));
        Assert.Equal(HttpStatusCode.OK, Answer(read, $"GET {SampleReviewWorld.RouteOf(world.Open)}/itens/1/achado (page)").Status);
        Assert.Contains(world.Item.ToString(System.Globalization.CultureInfo.InvariantCulture), Answer(read, "GET /reversao/meus-pedidos (page)").Page, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, Answer(read, "GET /sanitizacao/reexecutar (page)").Status);
        Assert.Equal(HttpStatusCode.NotFound, Answer(read, $"GET {Nowhere} (page)").Status);
        var itemText = Assert.Single(TextsShown(Answer(read, $"POST {ScreenPaths.CollectionItemOf(world.Item)} (page)").Page, count: 1));
        Assert.Single(ReadSweepWorld.Marker().Matches(itemText));
        Assert.EndsWith(" viu zqxtexto", itemText, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ReadPlantedToReturnTheSanitizedTextFailsTheSweep()
    {
        SubmissionWorld? submissions = null;
        await using var world = await ReadSweepWorld.StartAsync(routes => _ = routes.MapGet(
            Planted, async () => string.Join('\n', await SealedColumns.OpenedAsync(submissions!, ContentColumns.SanitizedText, "item_text")))
            .WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Curation)));
        submissions = world.Submissions;

        var leaks = Leaks(await ReadsAsync(world, [.. ReadInventory.Swept.SelectMany(world.AddressesOf), Planted]));

        Assert.Contains($"GET {Planted} (page): {ReadSweepWorld.Mention}", leaks);
        Assert.Contains($"GET {Planted} (interface): {ReadSweepWorld.Mention}", leaks);
        Assert.All(leaks, leak => Assert.StartsWith($"GET {Planted} ", leak, StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task FailureMidProcessingShowsNoSeededValue()
    {
        await using var world = await ReadSweepWorld.StartAsync(
            routes => _ = routes.MapGet(Planted, () => Fail()).WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Curation)),
            intake => intake with { Swap = new PseudonymSwap(new TextBoundaries(), (_, _) => throw new InvalidOperationException(SeededMessage())) });

        var submitted = await world.SubmitAsync(ReadSweepWorld.Conversation("calou"));
        var batch = Assert.Single(await world.Submissions.StoredAsync("SELECT max(id)::text FROM content.ingestion_batch"));
        List<(string Name, Reply Reply)> read =
        [
            ("POST /lotes/novo", submitted),
            .. await ReadsAsync(world, [$"/lotes/{batch}", Planted]),
        ];

        Assert.Empty(Leaks(read));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, submitted.Status);
        Assert.Contains(SubmissionTexts.NotKept, submitted.Page, StringComparison.Ordinal);
        Assert.Contains("write_failed", Answer(read, $"GET /lotes/{batch} (page)").Page, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.InternalServerError, HttpStatusCode.InternalServerError), (Answer(read, $"GET {Planted} (page)").Status, Answer(read, $"GET {Planted} (interface)").Status));
    }

    [DatabaseFact]
    public async Task AccessRecordOfTheFullFlowCarriesNoSeededValueAndTheTextReadNamesThePurposeOfItsGrant()
    {
        await using var world = await ReadSweepWorld.StartAsync();
        _ = await ReadsAsync(world, [.. ReadInventory.Swept.SelectMany(world.AddressesOf)]);
        Assert.Equal(HttpStatusCode.OK, (await TextOfTheItemAsync(world, world.Curator)).Reply.Status);

        var record = await world.Submissions.StoredAsync(AccessRecord);

        Assert.Contains(record, row => row.EndsWith(" pseudonymized_text_read|zqx-finalidade: os testes", StringComparison.Ordinal));
        Assert.Empty(from row in record from seeded in ReadSweepWorld.Seeded where row.Contains(seeded, StringComparison.Ordinal) select $"{seeded}: {row}");
    }

    // The evaluation is refused at every read of the material, asked both ways, and its own screen of counts answers a page with no original of the material.
    [DatabaseFact]
    public async Task EvaluationReachesNoTextByAnyRoute()
    {
        await using var world = await ReadSweepWorld.StartAsync();
        var addresses = ReadInventory.Swept.SelectMany(world.AddressesOf).ToList();

        var refused = new List<(string Name, Reply Reply)>();
        foreach (var (address, browser) in addresses.SelectMany(address => new[] { (address, true), (address, false) }))
        {
            refused.Add(($"GET {address} ({(browser ? "page" : "interface")})", await world.ReadAsync(address, browser, world.Evaluator)));
        }

        refused.Add(await TextOfTheItemAsync(world, world.Evaluator));
        var progress = await world.ReadAsync(ScreenPaths.Progress, browser: true, world.Evaluator);

        Assert.NotEmpty(addresses);
        Assert.Empty(from answer in refused where answer.Reply.Status != HttpStatusCode.NotFound select $"{answer.Name}: {(int)answer.Reply.Status} {answer.Reply.Location}");
        Assert.Empty(Leaks(refused));
        Assert.Equal(HttpStatusCode.OK, progress.Status);
        Assert.Contains("Lotes por estado, só números", progress.Page, StringComparison.Ordinal);
        Assert.Empty(Leaks([("GET /andamento (page)", progress)]));
        Assert.Equal(0, ReadSweepWorld.Marker().Count(progress.Page));
    }

    [DatabaseFact]
    public async Task ReadSweepFindsNoAnnotationOfAnother()
    {
        await using var world = await ReadSweepWorld.StartAsync(planted: MarkingScreensEndpoint.Map);
        await AnnotatedByAnotherAsync(world);
        var marking = ScreenPaths.MarkingItemOf(world.Item);
        string[] addresses = [.. ReadInventory.Swept.SelectMany(world.AddressesOf).Union([marking])];

        var read = new List<(string Name, Reply Reply)>();
        foreach (var person in new[] { world.Curator, SubmissionWorld.Person })
        {
            foreach (var (address, browser) in addresses.SelectMany(address => new[] { (address, true), (address, false) }))
            {
                read.Add(($"GET {address} ({(browser ? "page" : "interface")}, {person})", await world.ReadAsync(address, browser, person)));
            }
        }

        var seen = SeenOnThePage().Match(Answer(read, $"GET {marking} (page, {SubmissionWorld.Person})").Page).Groups[1].Value;
        var opened = await world.PostAsAsync(SubmissionWorld.Person, marking, [(MaterialText.SeenKey, seen)]);
        read.Add(($"POST {marking} (page, {SubmissionWorld.Person})", opened));

        Assert.Equal(HttpStatusCode.OK, opened.Status);
        Assert.NotEmpty(ReadSweepWorld.Marker().Matches(opened.Page));
        Assert.Empty(LabelsIn(read));
    }

    [DatabaseFact]
    public async Task ReadPlantedToReturnTheAnnotationOfAnotherFailsTheSweep()
    {
        SubmissionWorld? submissions = null;
        await using var world = await ReadSweepWorld.StartAsync(routes => _ = routes.MapGet(
            Planted, async () => string.Join('\n', await submissions!.StoredAsync("SELECT categories || ' ' || axis_values FROM content.annotation")))
            .WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Curation)));
        submissions = world.Submissions;
        await AnnotatedByAnotherAsync(world);

        var found = LabelsIn(await ReadsAsync(world, [Planted]));

        Assert.Equal(from way in (string[])["page", "interface"] from label in AnnotationLabels select $"GET {Planted} ({way}): {label}", found);
    }

    // The curator who sweeps reads these addresses as ones that do not exist, so they are read here by who annotates, with the block opened too.
    [DatabaseFact]
    public async Task WhoAnnotatesReadsNoSeededValueInTheItemToAnnotate()
    {
        await using var world = await ReadSweepWorld.StartAsync(planted: MarkingScreensEndpoint.Map);
        await SeededAssignments.EveryoneAsync(world.Submissions.Database, SubmissionWorld.Domain);
        var marking = ScreenPaths.MarkingItemOf(world.Item);
        string[] addresses = [marking, ScreenPaths.MarkingCriteriaOf(world.Item), ScreenPaths.MarkingGlossaryOf(world.Item)];

        var read = new List<(string Name, Reply Reply)>();
        foreach (var (address, browser) in addresses.SelectMany(address => new[] { (address, true), (address, false) }))
        {
            read.Add(($"GET {address} ({(browser ? "page" : "interface")})", await world.ReadAsync(address, browser, SubmissionWorld.Person)));
        }

        var seen = SeenOnThePage().Match(Answer(read, $"GET {marking} (page)").Page).Groups[1].Value;
        var opened = await world.PostAsAsync(SubmissionWorld.Person, marking, [(MaterialText.SeenKey, seen)]);
        read.Add(($"POST {marking} (page)", opened));

        Assert.All(read, answer => Assert.Equal((answer.Name, HttpStatusCode.OK), (answer.Name, answer.Reply.Status)));
        Assert.Empty(Leaks(read));
        Assert.NotEmpty(ReadSweepWorld.Marker().Matches(opened.Page));
    }

    // The curator who sweeps reads the two readings as an address that does not exist, so who arbitrates reads them here, with the block opened too.
    [DatabaseFact]
    public async Task WhoArbitratesReadsNoSeededValueInTheTwoReadings()
    {
        await using var world = await ReadSweepWorld.StartAsync(planted: DivergenceScreensEndpoint.Map);
        var (arbiter, divergence) = await DivergedAsync(world);
        var decision = ScreenPaths.DivergenceOf(divergence);
        string[] addresses = [ScreenPaths.Divergences, decision];

        var read = new List<(string Name, Reply Reply)>();
        foreach (var (address, browser) in addresses.SelectMany(address => new[] { (address, true), (address, false) }))
        {
            read.Add(($"GET {address} ({(browser ? "page" : "interface")})", await world.ReadAsync(address, browser, arbiter)));
        }

        var seen = SeenOnThePage().Match(Answer(read, $"GET {decision} (page)").Page).Groups[1].Value;
        var opened = await world.PostAsAsync(arbiter, decision, [(MaterialText.SeenKey, seen), (MaterialText.BlockKey, "1")]);
        read.Add(($"POST {decision} (page)", opened));

        Assert.All(read, answer => Assert.Equal((answer.Name, HttpStatusCode.OK), (answer.Name, answer.Reply.Status)));
        Assert.Empty(Leaks(read));
        Assert.NotEmpty(ReadSweepWorld.Marker().Matches(opened.Page));
    }

    [Fact]
    public void ContentReadOutsideTheInventoryFailsTheCheck()
    {
        var mapped = MappedRoutes.Read();
        var planted = MappedRoutes.Read(app => _ = app.MapGet("/lotes/{id:long}/zqx-texto", () => "zqx").WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Curation)));

        Assert.Empty(ReadInventory.Disagreements(mapped));
        Assert.Equal(["GET /lotes/{id:long}/zqx-texto is not in the inventory"], ReadInventory.Disagreements(planted));
    }

    /// <summary>
    /// Each address, read as a browser asks and as a client of the interface does, each answer named by the address and the way it was asked; an answer that leads to another address of
    /// the host is followed there, asked the same way, and named by both.
    /// </summary>
    private static async Task<List<(string Name, Reply Reply)>> ReadsAsync(ReadSweepWorld world, IEnumerable<string> addresses)
    {
        List<(string Name, Reply Reply)> read = [];
        foreach (var (address, browser) in addresses.SelectMany(address => new[] { (address, true), (address, false) }))
        {
            var name = $"GET {address} ({(browser ? "page" : "interface")})";
            var reply = await world.ReadAsync(address, browser);
            read.Add((name, reply));
            if ((int)reply.Status is >= 300 and < 400 && reply.Location is { } next && next.StartsWith('/'))
            {
                read.Add(($"{name}{Followed}{next}", await world.ReadAsync(next, browser)));
            }
        }

        return read;
    }

    /// <summary>Each label of the annotation swept that an answer holds, in its body or in the address it leads to, named by the read and the label.</summary>
    private static List<string> LabelsIn(IEnumerable<(string Name, Reply Reply)> read) => Found(read, AnnotationLabels);

    /// <summary>Each seeded original an answer holds, in its body or in the address it leads to, named by the read and the original.</summary>
    private static List<string> Leaks(IEnumerable<(string Name, Reply Reply)> read) => Found(read, ReadSweepWorld.Seeded);

    private static List<string> Found(IEnumerable<(string Name, Reply Reply)> read, IEnumerable<string> sought) =>
        [.. from answer in read
            from value in sought
            where (answer.Reply.Page + answer.Reply.Location).Contains(value, StringComparison.Ordinal)
            select $"{answer.Name}: {value}"];

    /// <summary>
    /// The text of the item of the collection opened by the button of its screen, which posts and is no address the sweep reads, by the person given, with the readings the page
    /// they were shown saw; a person the screen refuses sees none.
    /// </summary>
    private static async Task<(string Name, Reply Reply)> TextOfTheItemAsync(ReadSweepWorld world, long person)
    {
        var route = ScreenPaths.CollectionItemOf(world.Item);
        var shown = await world.ReadAsync(route, browser: true, person);
        var seen = SeenOnThePage().Match(shown.Page).Groups[1].Value;
        return ($"POST {route} (page)", await world.PostAsAsync(person, route, [(ItemScreen.VersionKey, ItemScreen.OpenVersion), (ItemScreen.SeenKey, seen)]));
    }

    /// <summary>The texts a page shows, each in its quote, which must be as many as the count given.</summary>
    private static List<string> TextsShown(string page, int count)
    {
        var texts = ShownText().Matches(page).Select(found => found.Groups[1].Value).ToList();
        Assert.Equal(count, texts.Count);
        return texts;
    }

    [GeneratedRegex("<blockquote class=\"sample__text\">([^<]*)</blockquote>", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ShownText();

    [GeneratedRegex($"name=\"{ItemScreen.SeenKey}\" value=\"([0-9]+)\"", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SeenOnThePage();

    // A second annotator of the domain annotates the item of the world, which the annotator of the submissions reads; the label is the only trace of the annotation in a page.
    private static async Task AnnotatedByAnotherAsync(ReadSweepWorld world)
    {
        var database = world.Submissions.Database;
        await database.RunAsOwnerAsync("INSERT INTO public.person (name, function_name) VALUES ('zqx-anotadora-b', 'Anotação')");
        var other = long.Parse(Assert.Single(await database.FirstColumnAsOwnerAsync("SELECT id::text FROM public.person WHERE name = 'zqx-anotadora-b'")), System.Globalization.CultureInfo.InvariantCulture);
        await SeededGrants.GrantAsync(database, other, SubmissionWorld.NameOf(SubmissionWorld.Domain), PersonFunctions.Annotation);
        var source = world.Submissions.DataSource;
        Assert.Null(await new TaxonomyVersions(source).RecordAsync(
            [new TaxonomyVersionRow(SubmissionWorld.Domain, SubmissionWorld.NameOf(SubmissionWorld.Domain), "zqx-varredura-1", new string('b', 64), AnnotationLabels[0], $"{AnnotationLabels[1]}/sim", "zqx-motivo")],
            TestContext.Current.CancellationToken));
        await SeededAssignments.EveryoneAsync(database, SubmissionWorld.Domain);
        var recorded = await SeededAnnotations.TryRecordAsync(
            source,
            new AnnotationRow(SubmissionWorld.Domain, other, "zqx-varredura-1", world.Item)
            {
                Categories = AnnotationLabels[0],
                Principal = AnnotationLabels[0],
                PrincipalDerived = false,
                AxisValues = $"{AnnotationLabels[1]}/sim",
                Scope = SeededAnnotations.ScopeOf(world.Item),
            });
        Assert.Equal(AnnotationOutcome.Recorded, recorded.Outcome);
    }

    // Two people of the annotation read the item of the world into different categories, by the rule the application composes, and a third person arbitrates.
    private static async Task<(long Arbiter, long Divergence)> DivergedAsync(ReadSweepWorld world)
    {
        var (database, source) = (world.Submissions.Database, world.Submissions.DataSource);
        await database.RunAsOwnerAsync("INSERT INTO public.person (name, function_name) VALUES ('zqx-anotadora-b', 'Anotação'), ('zqx-arbitra', 'Arbitragem')");
        var people = await database.FirstColumnAsOwnerAsync("SELECT id::text FROM public.person WHERE name IN ('zqx-anotadora-b', 'zqx-arbitra') ORDER BY name");
        var (other, arbiter) = (long.Parse(people[0], System.Globalization.CultureInfo.InvariantCulture), long.Parse(people[1], System.Globalization.CultureInfo.InvariantCulture));
        await SeededGrants.GrantAsync(database, other, SubmissionWorld.NameOf(SubmissionWorld.Domain), PersonFunctions.Annotation);
        await SeededGrants.GrantAsync(database, arbiter, SubmissionWorld.NameOf(SubmissionWorld.Domain), PersonFunctions.Arbitration);
        await SeededAssignments.EveryoneAsync(database, SubmissionWorld.Domain);
        var annotations = new Annotations(source, TimeProvider.System, DivergenceReading.Compare);
        foreach (var (author, category) in new[] { (SubmissionWorld.Person, "zqx-cat-a"), (other, "zqx-cat-b") })
        {
            var row = await SeededAnnotations.InOpenCampaignAsync(source, SeededAnnotations.Row(SubmissionWorld.Domain, author, world.Item, category));
            Assert.Equal(AnnotationOutcome.Recorded, (await annotations.RecordAsync(row, TestContext.Current.CancellationToken)).Outcome);
        }

        var opened = Assert.Single(await world.Submissions.StoredAsync("SELECT id::text FROM content.divergence"));
        return (arbiter, long.Parse(opened, System.Globalization.CultureInfo.InvariantCulture));
    }

    private static Reply Answer(IEnumerable<(string Name, Reply Reply)> read, string name) => read.Single(answer => answer.Name == name).Reply;

    private static bool IsPage(HttpStatusCode status) => (int)status is >= 200 and < 300;

    private static string SeededMessage() => $"falha ao trocar {ReadSweepWorld.Mention}-1 de ZQXREMETENTEUM";

    private static IResult Fail() => throw new InvalidOperationException(SeededMessage());
}
