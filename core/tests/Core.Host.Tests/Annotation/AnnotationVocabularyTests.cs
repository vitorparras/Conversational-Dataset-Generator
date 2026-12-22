using System.Net;
using Core.Host.Endpoints;
using Core.Host.Tests.Submissions;
using Core.Persistence.Tests.Fixtures;
using Core.Tests.Support.Annotation;

namespace Core.Host.Tests.Annotation;

/// <summary>
/// The whole vocabulary of a rehearsal taxonomy by the route: every value of every axis is recorded under the taxonomy that declares it, and an axis or a reason of the first is refused
/// under the second, though it holds under its own.
/// </summary>
[Trait("Category", "Database")]
public sealed class AnnotationVocabularyTests
{
    private const string Labels = "SELECT coalesce(replace(axis_values, E'\\n', ','), undecided_reason) FROM content.annotation ORDER BY id";

    private const string Events = "SELECT step FROM public.custody_event WHERE item_kind = 'annotation'";

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task EveryValueOfEveryAxisIsRecorded(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var first = world.Taxonomy.First;
        var values = world.Taxonomy.EachAxisValue.ToList();

        var statuses = new List<HttpStatusCode>();
        foreach (var (axes, _) in values)
        {
            var (status, _) = await world.PostAsync(await world.AnotherItemAsync(), LabelOf(first, axes));
            statuses.Add(status);
        }

        Assert.NotEmpty(values);
        Assert.All(statuses, status => Assert.Equal(HttpStatusCode.Created, status));
        Assert.Equal(values.Select(value => value.AxisValues), await world.ReadAsync(Labels));
    }

    [DatabaseFact]
    public async Task AxisOfTheFirstIsRefusedUnderTheSecond()
    {
        await using var first = await MarkingWorld.CreateAsync(RehearsalFolders.First);
        await using var second = await MarkingWorld.CreateAsync(RehearsalFolders.Second);
        var values = first.Taxonomy.EachAxisValue.ToList();

        foreach (var (axes, _) in values)
        {
            var (recorded, _) = await first.PostAsync(await first.AnotherItemAsync(), LabelOf(first.Taxonomy.First, axes));
            var (refused, body) = await second.PostAsync(second.Item, LabelOf(second.Taxonomy.First, axes));

            Assert.Equal(HttpStatusCode.Created, recorded);
            Assert.Equal((HttpStatusCode.UnprocessableEntity, "UnknownAxis"), (refused, body.GetProperty(MarkingEndpoint.Defect).GetString()));
        }

        Assert.NotEmpty(values);
        Assert.Empty(await second.ReadAsync(Labels));
        Assert.Empty(await second.ReadAsync(Events));
    }

    [DatabaseFact]
    public async Task ReasonOfTheFirstIsRefusedUnderTheSecond()
    {
        await using var first = await MarkingWorld.CreateAsync(RehearsalFolders.First);
        await using var second = await MarkingWorld.CreateAsync(RehearsalFolders.Second);

        foreach (var label in first.Taxonomy.Reasons.Select(reason => $$"""{"undecided":"{{reason}}"}"""))
        {
            var (recorded, _) = await first.PostAsync(await first.AnotherItemAsync(), label);
            var (refused, body) = await second.PostAsync(second.Item, label);

            Assert.Equal(HttpStatusCode.Created, recorded);
            Assert.Equal((HttpStatusCode.UnprocessableEntity, "UnknownReason"), (refused, body.GetProperty(MarkingEndpoint.Defect).GetString()));
        }

        Assert.Equal(first.Taxonomy.Reasons, await first.ReadAsync(Labels));
        Assert.Empty(await second.ReadAsync(Labels));
        Assert.Empty(await second.ReadAsync(Events));
    }

    private static string LabelOf(string category, string axes) => $$"""{"categories":["{{category}}"],"principals":["{{category}}"],{{axes}}}""";
}
