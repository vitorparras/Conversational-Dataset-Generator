using System.Net;
using Core.Annotation.Suggesting;
using Core.Host.Endpoints;
using Core.Host.Marking;
using Core.Host.Tests.Submissions;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Annotation;

/// <summary>
/// The provenance of the label, derived in the core from what the load of the form served: the form marks nothing, the label equal to the suggestion is accepted, the one with a part
/// of it corrected, any other created by the person; what the client says of it is ignored, and a load the core does not know refuses the label rather than call it created.
/// </summary>
[Trait("Category", "Database")]
public sealed class AnnotationProvenanceTests
{
    private const string Provenances = "SELECT concat_ws('|', provenance, coalesce(suggestion_version, '-')) FROM content.annotation ORDER BY id";

    private const string Suggested = """{"categories":["zqx-cat-a"],"principals":["zqx-cat-a"],"axes":{"zqx-eixo":"alto"}}""";

    private const string Own = """{"categories":["zqx-cat-b"],"principals":["zqx-cat-b"],"axes":{"zqx-eixo":"alto"}}""";

    [DatabaseFact]
    public async Task NothingComesPreselected()
    {
        await using var world = await MarkingWorld.CreateAsync();
        world.Mechanism = SuggestionMechanism.Exercise;

        var (opened, form) = await world.OpenAsync(world.Item);
        var (sent, refused) = await world.PostWithAsync(world.Item, """{"categories":[],"axes":{"zqx-eixo":"alto"}}""", form.GetProperty("load").GetString());

        Assert.Equal(HttpStatusCode.OK, opened);
        Assert.Equal(["load", "suggestion"], form.EnumerateObject().Select(member => member.Name));
        Assert.Equal(["zqx-cat-a"], form.GetProperty("suggestion").GetProperty("categories").EnumerateArray().Select(category => category.GetString()));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "NoCategory"), (sent, refused.GetProperty(MarkingEndpoint.Defect).GetString()));
        Assert.Empty(await world.ReadAsync(Provenances));
    }

    [DatabaseFact]
    public async Task EqualIsAcceptedPartIsCorrectedNothingIsCreated()
    {
        await using var world = await MarkingWorld.CreateAsync();
        world.Mechanism = SuggestionMechanism.Exercise;

        var (equal, _) = await world.PostAsync(world.Item, Suggested);
        var (part, _) = await world.PostAsync(world.Item, """{"categories":["zqx-cat-b","zqx-cat-a"],"principals":["zqx-cat-b"],"axes":{"zqx-eixo":"alto"}}""");
        var (nothing, _) = await world.PostAsync(world.Item, Own);
        world.Mechanism = SuggestionMechanism.None;
        var (unserved, _) = await world.PostAsync(world.Item, Suggested);

        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Created, HttpStatusCode.Created, HttpStatusCode.Created], [equal, part, nothing, unserved]);
        Assert.Equal(["accepted|exercicio-1", "corrected|exercicio-1", "created|-", "created|-"], await world.ReadAsync(Provenances));
    }

    [DatabaseFact]
    public async Task ProvenanceSentByTheClientIsIgnored()
    {
        await using var world = await MarkingWorld.CreateAsync();

        var (unserved, _) = await world.PostAsync(world.Item, Own[..^1] + ""","provenance":"accepted"}""");
        world.Mechanism = SuggestionMechanism.Exercise;
        var (equal, _) = await world.PostAsync(world.Item, Suggested[..^1] + ""","provenance":"created"}""");

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Created), (unserved, equal));
        Assert.Equal(["created|-", "accepted|exercicio-1"], await world.ReadAsync(Provenances));
    }

    [DatabaseFact]
    public async Task IgnoredSuggestionLeavesNoTrace()
    {
        await using var world = await MarkingWorld.CreateAsync();
        world.Mechanism = SuggestionMechanism.Exercise;

        var (status, _) = await world.PostAsync(world.Item, Own);

        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal(
            ["created|-|zqx-cat-b|zqx-cat-b|zqx-eixo/alto"],
            await world.ReadAsync(
                "SELECT concat_ws('|', provenance, coalesce(suggestion_version, '-'), categories, principal, axis_values) FROM content.annotation ORDER BY id"));
    }

    [DatabaseFact]
    public async Task MechanismChangeRewritesNothing()
    {
        await using var world = await MarkingWorld.CreateAsync();
        const string Whole = "SELECT concat_ws('|', id, provenance, coalesce(suggestion_version, '-'), categories, principal, recorded_at) FROM content.annotation ORDER BY id";
        world.Mechanism = SuggestionMechanism.Exercise;
        _ = await world.PostAsync(world.Item, Suggested);
        var before = await world.ReadAsync(Whole);

        world.Mechanism = SuggestionMechanism.None;
        var (status, _) = await world.PostAsync(world.Item, Suggested);

        Assert.Equal(HttpStatusCode.Created, status);
        var after = await world.ReadAsync(Whole);
        Assert.Equal(before, after.Take(1));
        Assert.Equal(["accepted|exercicio-1", "created|-"], await world.ReadAsync(Provenances));
    }

    [DatabaseFact]
    public async Task UnknownExpiredOrForeignTokenIsRefused()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, form) = await world.OpenAsync(world.Item);
        string?[] loads =
        [
            null,
            "zqx-ficha-desconhecida",
            world.Forms.Issue(new ServedForm(SubmissionWorld.Person + 1, SubmissionWorld.Domain, world.Item)),
            world.Forms.Issue(new ServedForm(SubmissionWorld.Person, SubmissionWorld.OtherDomain, world.Item)),
            world.Forms.Issue(new ServedForm(SubmissionWorld.Person, SubmissionWorld.Domain, world.OtherItem)),
        ];

        foreach (var load in loads)
        {
            await AssertRefusedAsync(load);
        }

        world.Clock.Advance(TimeSpan.FromHours(8));
        await AssertRefusedAsync(form.GetProperty("load").GetString());
        Assert.Empty(await world.ReadAsync(Provenances));

        async Task AssertRefusedAsync(string? load)
        {
            var (status, body) = await world.PostWithAsync(world.Item, Own, load);

            Assert.Equal((HttpStatusCode.UnprocessableEntity, "LoadRefused"), (status, body.GetProperty(MarkingEndpoint.Defect).GetString()));
        }
    }

    [DatabaseFact]
    public async Task TokenLostInARestartIsRefusedNeverCreated()
    {
        await using var world = await MarkingWorld.CreateAsync();
        world.Mechanism = SuggestionMechanism.Exercise;
        var (_, form) = await world.OpenAsync(world.Item);

        world.Restart();
        var (status, body) = await world.PostWithAsync(world.Item, Own, form.GetProperty("load").GetString());

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "LoadRefused"), (status, body.GetProperty(MarkingEndpoint.Defect).GetString()));
        Assert.Empty(await world.ReadAsync(Provenances));
    }

    [DatabaseFact]
    public async Task FormOfAnItemOfAnotherDomainIsAnAddressThatDoesNotExist()
    {
        await using var world = await MarkingWorld.CreateAsync();

        var (status, _) = await world.OpenAsync(world.OtherItem);

        Assert.Equal(HttpStatusCode.NotFound, status);
    }
}
