using System.Net;
using Core.Annotation.Suggesting;
using Core.Host.Endpoints;
using Core.Host.Marking;
using Core.Host.Tests.Submissions;
using Core.Persistence.Tests.Fixtures;
using Core.Tests.Support.Annotation;

namespace Core.Host.Tests.Annotation;

/// <summary>
/// The provenance of the label, derived in the core from what the load of the form served: the form marks nothing, the label equal to the suggestion is accepted, the one with a part
/// of it corrected, any other created by the person; what the client says of it is ignored, and a load the core does not know refuses the label rather than call it created. Every
/// case runs under each rehearsal taxonomy, whose first category is the one suggested.
/// </summary>
[Trait("Category", "Database")]
public sealed class AnnotationProvenanceTests
{
    private const string Provenances = "SELECT concat_ws('|', provenance, coalesce(suggestion_version, '-')) FROM content.annotation ORDER BY id";

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task NothingComesPreselected(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var names = world.Taxonomy;
        world.Mechanism = SuggestionMechanism.Exercise;

        var (opened, form) = await world.OpenAsync(world.Item);
        var (sent, refused) = await world.PostWithAsync(world.Item, $$"""{"categories":[],{{names.Axes}}}""", form.GetProperty("load").GetString());

        Assert.Equal(HttpStatusCode.OK, opened);
        Assert.Equal(["load", "suggestion"], form.EnumerateObject().Select(member => member.Name));
        Assert.Equal([names.First], form.GetProperty("suggestion").GetProperty("categories").EnumerateArray().Select(category => category.GetString()));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "NoCategory"), (sent, refused.GetProperty(MarkingEndpoint.Defect).GetString()));
        Assert.Empty(await world.ReadAsync(Provenances));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task EqualIsAcceptedPartIsCorrectedNothingIsCreated(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var names = world.Taxonomy;
        world.Mechanism = SuggestionMechanism.Exercise;

        var (equal, _) = await world.PostAsync(world.Item, names.Label(names.First));
        var (part, _) = await world.PostAsync(await world.AnotherItemAsync(), names.Label(names.Last, names.First));
        var (nothing, _) = await world.PostAsync(await world.AnotherItemAsync(), names.Label(names.Last));
        world.Mechanism = SuggestionMechanism.None;
        var (unserved, _) = await world.PostAsync(await world.AnotherItemAsync(), names.Label(names.First));

        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Created, HttpStatusCode.Created, HttpStatusCode.Created], [equal, part, nothing, unserved]);
        Assert.Equal(["accepted|exercicio-1", "corrected|exercicio-1", "created|-", "created|-"], await world.ReadAsync(Provenances));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task ProvenanceSentByTheClientIsIgnored(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var names = world.Taxonomy;

        var (unserved, _) = await world.PostAsync(world.Item, names.Label(names.Last)[..^1] + ""","provenance":"accepted"}""");
        world.Mechanism = SuggestionMechanism.Exercise;
        var (equal, _) = await world.PostAsync(await world.AnotherItemAsync(), names.Label(names.First)[..^1] + ""","provenance":"created"}""");

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Created), (unserved, equal));
        Assert.Equal(["created|-", "accepted|exercicio-1"], await world.ReadAsync(Provenances));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task IgnoredSuggestionLeavesNoTrace(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var names = world.Taxonomy;
        world.Mechanism = SuggestionMechanism.Exercise;

        var (status, _) = await world.PostAsync(world.Item, names.Label(names.Last));

        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal(
            [$"created|-|{names.Last}|{names.Last}|{names.AxisValues}"],
            await world.ReadAsync(
                "SELECT concat_ws('|', provenance, coalesce(suggestion_version, '-'), categories, principal, replace(axis_values, E'\\n', ',')) FROM content.annotation ORDER BY id"));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task MechanismChangeRewritesNothing(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var names = world.Taxonomy;
        const string Whole = "SELECT concat_ws('|', id, provenance, coalesce(suggestion_version, '-'), categories, principal, recorded_at) FROM content.annotation ORDER BY id";
        world.Mechanism = SuggestionMechanism.Exercise;
        _ = await world.PostAsync(world.Item, names.Label(names.First));
        var before = await world.ReadAsync(Whole);

        world.Mechanism = SuggestionMechanism.None;
        var (status, _) = await world.PostAsync(await world.AnotherItemAsync(), names.Label(names.First));

        Assert.Equal(HttpStatusCode.Created, status);
        var after = await world.ReadAsync(Whole);
        Assert.Equal(before, after.Take(1));
        Assert.Equal(["accepted|exercicio-1", "created|-"], await world.ReadAsync(Provenances));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task UnknownExpiredOrForeignTokenIsRefused(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var names = world.Taxonomy;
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
            var (status, body) = await world.PostWithAsync(world.Item, names.Label(names.Last), load);

            Assert.Equal((HttpStatusCode.UnprocessableEntity, "LoadRefused"), (status, body.GetProperty(MarkingEndpoint.Defect).GetString()));
        }
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task TokenLostInARestartIsRefusedNeverCreated(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var names = world.Taxonomy;
        world.Mechanism = SuggestionMechanism.Exercise;
        var (_, form) = await world.OpenAsync(world.Item);

        world.Restart();
        var (status, body) = await world.PostWithAsync(world.Item, names.Label(names.Last), form.GetProperty("load").GetString());

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "LoadRefused"), (status, body.GetProperty(MarkingEndpoint.Defect).GetString()));
        Assert.Empty(await world.ReadAsync(Provenances));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task FormOfAnItemOfAnotherDomainIsAnAddressThatDoesNotExist(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);

        var (status, _) = await world.OpenAsync(world.OtherItem);

        Assert.Equal(HttpStatusCode.NotFound, status);
    }
}
