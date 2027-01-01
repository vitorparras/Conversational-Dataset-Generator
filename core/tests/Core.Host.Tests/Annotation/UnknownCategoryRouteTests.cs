using System.Net;
using System.Text.Json;
using Core.Host.Tests.Submissions;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Annotation;

/// <summary>
/// What the refusal of a category outside the taxonomy in force says to who sent it: the domain of the session and the category, never that another domain has it, and never a text
/// that is no identifier.
/// </summary>
[Trait("Category", "Database")]
public sealed class UnknownCategoryRouteTests
{
    private const string Invented = "zqx-inventada";

    private static readonly string Domain = SubmissionWorld.NameOf(SubmissionWorld.Domain);

    [DatabaseFact]
    public async Task RefusalNamesTheDomainOfTheSessionAndTheCategory()
    {
        await using var world = await MarkingWorld.CreateAsync();

        var (status, body) = await world.PostAsync(world.Item, world.Taxonomy.Label(Invented));

        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, $"a categoria '{Invented}' não está na taxonomia em vigor do domínio '{Domain}'; nada foi gravado"),
            (status, body.GetProperty("detail").GetString()));
        Assert.Empty(await world.ReadAsync("SELECT id::text FROM content.annotation"));
    }

    [DatabaseFact]
    public async Task CategoryOfTheNeighbourIsRefusedAsAnInventedOne()
    {
        await using var world = await MarkingWorld.CreateAsync(withTheNeighbour: true);
        var neighbour = world.CategoriesOfTheNeighbour.Except(world.Taxonomy.Categories, StringComparer.Ordinal).First();

        var (_, ofNeighbour) = await world.PostAsync(world.Item, world.Taxonomy.Label(neighbour));
        var (_, ofNone) = await world.PostAsync(world.Item, world.Taxonomy.Label(Invented));

        Assert.Contains(neighbour, Said(ofNeighbour), StringComparison.Ordinal);
        Assert.Equal(Said(ofNone), Said(ofNeighbour).Replace(neighbour, Invented, StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task TextThatIsNoIdentifierIsNotRepeated()
    {
        await using var world = await MarkingWorld.CreateAsync();

        var (status, body) = await world.PostAsync(world.Item, world.Taxonomy.Label("ZQX texto livre"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
        Assert.Contains($"'{Domain}'", Said(body), StringComparison.Ordinal);
        Assert.DoesNotContain("texto livre", Said(body), StringComparison.OrdinalIgnoreCase);
    }

    // Every member of the answer but the trace of the request, which differs in each.
    private static string Said(JsonElement body) =>
        string.Join('\n', body.EnumerateObject().Where(member => member.Name != "traceId").Select(member => $"{member.Name}: {member.Value}"));
}
