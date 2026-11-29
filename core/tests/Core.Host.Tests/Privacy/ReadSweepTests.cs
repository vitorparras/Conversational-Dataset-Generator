using System.Net;
using Core.Boundary.Text;
using Core.Host.Endpoints;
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
/// an original; and a read mapped outside the inventory fails its check.
/// </summary>
[Trait("Category", "Database")]
public sealed class ReadSweepTests
{
    private const string Planted = "/zqx-plantada-0106";
    private const string Nowhere = "/zqx-sem-endereco-0106";

    /// <summary>
    /// The reads swept that refuse every address of the world, and how: no rerun is ever started there, since no step of the sanitization changed its version. Every other read answers
    /// at least one of its addresses, so that the sweep reads a page and not a refusal.
    /// </summary>
    private static readonly Dictionary<string, HttpStatusCode> Refused = new(StringComparer.Ordinal)
    {
        ["/sanitizacao/reexecucoes/{id:long}"] = HttpStatusCode.NotFound,
    };

    [DatabaseFact]
    public async Task NoReadWithoutReversalReturnsASeededValue()
    {
        await using var world = await ReadSweepWorld.StartAsync();

        var read = await ReadsAsync(world, [.. ReadInventory.Swept.SelectMany(world.AddressesOf), Nowhere]);

        Assert.Empty(Leaks(read));
        Assert.DoesNotContain(read, answer => (int)answer.Reply.Status >= 500);
        Assert.Empty(
            from pattern in ReadInventory.Swept
            let statuses = world.AddressesOf(pattern).Select(address => Answer(read, $"GET {address} (page)").Status).ToList()
            where Refused.TryGetValue(pattern, out var refused) ? statuses.Exists(status => status != refused) : statuses.TrueForAll(status => (int)status >= 400)
            select $"{pattern}: {string.Join(',', statuses)}");
        var review = Answer(read, $"GET {SampleReviewWorld.RouteOf(world.Open)} (page)");
        Assert.Equal(HttpStatusCode.OK, review.Status);
        Assert.InRange(ReadSweepWorld.Marker().Count(review.Page), 2, int.MaxValue);
        Assert.Equal(HttpStatusCode.OK, Answer(read, $"GET {SampleReviewWorld.RouteOf(world.Open)}/itens/1/achado (page)").Status);
        Assert.Contains(world.Item.ToString(System.Globalization.CultureInfo.InvariantCulture), Answer(read, "GET /reversao/meus-pedidos (page)").Page, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, Answer(read, $"GET {Nowhere} (page)").Status);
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
        var batch = (await world.Submissions.Database.FirstColumnAsOwnerAsync("SELECT max(id)::text FROM content.ingestion_batch"))[0];
        List<(string Name, Reply Reply)> read =
        [
            ("POST /ingestion/submissions", submitted),
            .. await ReadsAsync(world, [$"/ingestion/batches/{batch}", $"/lotes/{batch}", Planted]),
        ];

        Assert.Empty(Leaks(read));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, submitted.Status);
        Assert.Contains("write_failed", submitted.Page, StringComparison.Ordinal);
        Assert.Contains("write_failed", Answer(read, $"GET /ingestion/batches/{batch} (interface)").Page, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.InternalServerError, HttpStatusCode.InternalServerError), (Answer(read, $"GET {Planted} (page)").Status, Answer(read, $"GET {Planted} (interface)").Status));
    }

    [Fact]
    public void ContentReadOutsideTheInventoryFailsTheCheck()
    {
        var mapped = MappedRoutes.Read();
        var planted = MappedRoutes.Read(app => _ = app.MapGet("/lotes/{id:long}/zqx-texto", () => "zqx").WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Curation)));

        Assert.Empty(ReadInventory.Disagreements(mapped));
        Assert.Equal(["GET /lotes/{id:long}/zqx-texto is not in the inventory"], ReadInventory.Disagreements(planted));
    }

    /// <summary>Each address, read as a browser asks and as a client of the interface does, each answer named by the address and the way it was asked.</summary>
    private static async Task<List<(string Name, Reply Reply)>> ReadsAsync(ReadSweepWorld world, IEnumerable<string> addresses)
    {
        List<(string Name, Reply Reply)> read = [];
        foreach (var address in addresses)
        {
            read.Add(($"GET {address} (page)", await world.ReadAsync(address, browser: true)));
            read.Add(($"GET {address} (interface)", await world.ReadAsync(address, browser: false)));
        }

        return read;
    }

    /// <summary>Each seeded original an answer holds, in its body or in the address it leads to, named by the read and the original.</summary>
    private static List<string> Leaks(IEnumerable<(string Name, Reply Reply)> read) =>
        [.. from answer in read
            from seeded in ReadSweepWorld.Seeded
            where (answer.Reply.Page + answer.Reply.Location).Contains(seeded, StringComparison.Ordinal)
            select $"{answer.Name}: {seeded}"];

    private static Reply Answer(IEnumerable<(string Name, Reply Reply)> read, string name) => read.Single(answer => answer.Name == name).Reply;

    private static string SeededMessage() => $"falha ao trocar {ReadSweepWorld.Mention}-1 de ZQXREMETENTEUM";

    private static IResult Fail() => throw new InvalidOperationException(SeededMessage());
}
