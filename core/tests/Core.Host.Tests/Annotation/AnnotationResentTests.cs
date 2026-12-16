using System.Net;
using System.Text.Json;
using Core.Host.Marking;
using Core.Host.Tests.Submissions;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Annotation;

/// <summary>
/// What POST /annotations makes of a request sent again or by whom it is not for: the same annotation with the same load is one, whoever comes first, another content or another load is
/// another annotation, a provenance of any type is ignored, and who does not annotate is refused at the gate.
/// </summary>
[Trait("Category", "Database")]
public sealed class AnnotationResentTests
{
    private const string Ids = "SELECT id::text FROM content.annotation ORDER BY id";

    private const string Events = "SELECT item_id::text FROM public.custody_event WHERE step = 'annotation_recorded' ORDER BY sequence";

    [DatabaseFact]
    public async Task SameAnnotationSentTwiceAtOnceIsRecordedOnce()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (label, load) = (world.Taxonomy.Label(world.Taxonomy.First), await LoadAsync(world));

        Task<(HttpStatusCode Status, JsonElement Body)>? second = null;

        // The second is sent with the first stopped in the middle of its recording, and is still waiting when the first is let go.
        var first = await SubmissionContention.WhilePendingAsync(
            world.Submissions,
            () => world.PostWithAsync(world.Item, label, load),
            async () =>
            {
                second = world.PostWithAsync(world.Item, label, load);
                _ = await Assert.ThrowsAsync<TimeoutException>(() => second.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken));
            });
        var resent = await second!;

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Created), (first.Status, resent.Status));
        var id = IdOf(first.Body);
        Assert.Equal(id, IdOf(resent.Body));
        Assert.Equal([id], await world.ReadAsync(Ids));
        Assert.Equal([id], await world.ReadAsync(Events));
    }

    [DatabaseFact]
    public async Task SameAnnotationSentAgainAnswersAsTheFirst()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (label, load) = (world.Taxonomy.Label(world.Taxonomy.First), await LoadAsync(world));

        var first = await world.PostWithAsync(world.Item, label, load);
        var again = await world.PostWithAsync(world.Item, label, load);

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Created), (first.Status, again.Status));
        Assert.Equal(first.Body.GetRawText(), again.Body.GetRawText());
        Assert.Equal([IdOf(first.Body)], await world.ReadAsync(Ids));
    }

    [DatabaseFact]
    public async Task SameAnnotationSentAgainAfterTheItemLeftThePersonAnswersAsTheFirst()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (label, load) = (world.Taxonomy.Label(world.Taxonomy.First), await LoadAsync(world));
        var first = await world.PostWithAsync(world.Item, label, load);
        await world.RemoveAssignmentAsync(world.Item);

        var again = await world.PostWithAsync(world.Item, label, load);
        var (another, _) = await world.PostWithAsync(world.Item, world.Taxonomy.Label(world.Taxonomy.Last), load);

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Created, HttpStatusCode.NotFound), (first.Status, again.Status, another));
        Assert.Equal(first.Body.GetRawText(), again.Body.GetRawText());
        Assert.Equal([IdOf(first.Body)], await world.ReadAsync(Ids));
    }

    [DatabaseFact]
    public async Task AnotherContentOrAnotherLoadIsAnotherAnnotation()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var names = world.Taxonomy;
        var load = await LoadAsync(world);

        (HttpStatusCode Status, JsonElement Body)[] answers =
        [
            await world.PostWithAsync(world.Item, names.Label(names.First), load),
            await world.PostWithAsync(world.Item, names.Label(names.Last), load),
            await world.PostAsync(world.Item, names.Label(names.First)),
        ];

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.Created, answer.Status));
        Assert.Equal(answers.Select(answer => IdOf(answer.Body)), await world.ReadAsync(Ids));
        Assert.Equal(3, answers.Select(answer => IdOf(answer.Body)).Distinct().Count());
    }

    [DatabaseTheory]
    [InlineData("7")]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("""["accepted"]""")]
    [InlineData("""{"kind":"accepted"}""")]
    public async Task ProvenanceThatIsNotTextIsIgnored(string sent)
    {
        await using var world = await MarkingWorld.CreateAsync();

        var (status, _) = await world.PostAsync(world.Item, world.Taxonomy.Label(world.Taxonomy.First)[..^1] + ",\"provenance\":" + sent + "}");

        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal(["created"], await world.ReadAsync("SELECT provenance FROM content.annotation"));
    }

    [DatabaseTheory]
    [InlineData("Curadoria do acervo")]
    [InlineData("Arbitragem")]
    [InlineData("Avaliação")]
    public async Task WhoDoesNotAnnotateIsRefusedAtTheGate(string function)
    {
        await using var world = await MarkingWorld.CreateAsync();
        var person = await world.SecondPersonAsync(function);
        var load = world.Forms.Issue(new ServedForm(person, SubmissionWorld.Domain, world.Item));

        var (status, body) = await world.PostTargetAsync($"\"item\":{world.Item}", world.Taxonomy.Label(world.Taxonomy.First), load, person);

        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Empty(body.EnumerateObject());
        Assert.Empty(await world.ReadAsync(Ids));
    }

    private static async Task<string?> LoadAsync(MarkingWorld world) => (await world.OpenAsync(world.Item)).Body.GetProperty("load").GetString();

    private static string IdOf(JsonElement body) => body.GetProperty("id").GetRawText();
}
