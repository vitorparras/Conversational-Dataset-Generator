using System.Net;
using Core.Host.Endpoints;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content.Writing;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Privacy;

/// <summary>
/// The item served to annotate answers the same whether another person annotated it or not: two worlds alike in all but a pending annotation of a second person serve the first the
/// same bytes, the outline and the opened block, so that nothing tells an item another annotated, or one that will get a second annotation, from one nobody did.
/// </summary>
[Trait("Category", "Database")]
public sealed class PendingAnnotationTests
{
    [DatabaseFact]
    public async Task ItemWithAndWithoutAPendingAnnotationAnswerTheSameBytes()
    {
        await using var pending = await ReversalScreensWorld.StartAsync();
        await using var none = await ReversalScreensWorld.StartAsync();
        var (annotated, alone) = (await ItemAsync(pending, annotate: true), await ItemAsync(none, annotate: false));

        Reply[] served =
        [
            await pending.GetAsync(ScreenPaths.MarkingItemOf(annotated), ReversalScreensWorld.Annotator),
            await none.GetAsync(ScreenPaths.MarkingItemOf(alone), ReversalScreensWorld.Annotator),
            await OpenAsync(pending, annotated, ReversalScreensWorld.Annotator),
            await OpenAsync(none, alone, ReversalScreensWorld.Annotator),
        ];

        Assert.Equal(annotated, alone);
        Assert.All(served, reply => Assert.Equal(HttpStatusCode.OK, reply.Status));
        Assert.Contains("zqx secao unica", served[2].Page, StringComparison.Ordinal);
        Assert.Equal((served[0].Page, served[2].Page), (served[1].Page, served[3].Page));
    }

    // The same material and the same second annotator in both worlds; only in the first does the second annotator open the item by the screen and annotate it.
    private static async Task<long> ItemAsync(ReversalScreensWorld world, bool annotate)
    {
        var database = world.Submissions.Database;
        await database.RunAsOwnerAsync("INSERT INTO public.person (name, function_name) VALUES ('zqx-anotadora-b', 'Anotação')");
        var other = long.Parse(Assert.Single(await database.FirstColumnAsOwnerAsync("SELECT id::text FROM public.person WHERE name = 'zqx-anotadora-b'")), System.Globalization.CultureInfo.InvariantCulture);
        await SeededGrants.GrantAsync(database, other, SubmissionWorld.NameOf(SubmissionWorld.Domain), "Anotação");
        await SeededAnnotations.VersionAsync(world.Submissions.DataSource, SubmissionWorld.Domain);
        var item = Assert.Single(await world.MaterialAsync("document", ("zqx secao unica", new ItemStructure(0))));
        if (annotate)
        {
            world.LetIn(other);
            var outline = await world.GetAsync(ScreenPaths.MarkingItemOf(item), other);
            var opened = await OpenAsync(world, item, other);
            Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (outline.Status, opened.Status));
            Assert.Contains("zqx secao unica", opened.Page, StringComparison.Ordinal);
            _ = await SeededAnnotations.RecordAsync(world.Submissions.DataSource, SubmissionWorld.Domain, other, item);
        }

        return item;
    }

    private static Task<Reply> OpenAsync(ReversalScreensWorld world, long item, long person) =>
        world.PostAsync(ScreenPaths.MarkingItemOf(item), new Dictionary<string, string> { ["leituras"] = "0" }, person);
}
