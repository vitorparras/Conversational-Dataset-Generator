using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Core.Host.Tests.Submissions;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Annotation;

/// <summary>Annotating in the second of the two domains loaded, whose taxonomy has other categories and no axis, by a person granted only that one.</summary>
[Trait("Category", "Database")]
public sealed class SecondDomainRouteTests
{
    private const string OfTheFirst = "zqx-cat-a";

    private const string OfTheSecond = "zqx-cat-c";

    private static readonly string Domain = SubmissionWorld.NameOf(SubmissionWorld.OtherDomain);

    [DatabaseFact]
    public async Task CategoryOfTheFirstIsRefusedNamingTheSecondAndTheCategory()
    {
        await using var world = await InTheSecondAsync();

        var (status, body) = await world.PostAsync(world.OtherItem, LabelOf(OfTheFirst));

        Assert.Contains(OfTheFirst, world.Taxonomy.Categories);
        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, $"a categoria '{OfTheFirst}' não está na taxonomia em vigor do domínio '{Domain}'; nada foi gravado"),
            (status, body.GetProperty("detail").GetString()));
        Assert.Empty(await StoredAsync(world, "SELECT id::text FROM content.annotation"));
    }

    // The two files say the same version, so only the digest tells which of them the annotation was made under.
    [DatabaseFact]
    public async Task AnnotationWithNoAxisIsRecordedUnderTheFileOfTheSecond()
    {
        await using var world = await InTheSecondAsync();
        var file = await File.ReadAllBytesAsync(Path.Combine(world.Taxonomy.Folder, Domain + ".json"), TestContext.Current.CancellationToken);

        var (status, _) = await world.PostAsync(world.OtherItem, LabelOf(OfTheSecond));

        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal(
            [$"{SubmissionWorld.OtherDomain}|{OfTheSecond}|{world.Taxonomy.Version}|{Convert.ToHexStringLower(SHA256.HashData(file))}"],
            await StoredAsync(
                world,
                "SELECT concat_ws('|', a.domain_id, a.principal, v.version, v.digest) FROM content.annotation a "
                + "JOIN content.taxonomy_version v ON v.domain_id = a.domain_id AND v.version = a.taxonomy_version"));
    }

    private static async Task<MarkingWorld> InTheSecondAsync()
    {
        var world = await MarkingWorld.CreateAsync(withTheNeighbour: true);
        var database = world.Submissions.Database;
        await SeededGrants.RevokeAsync(database, SubmissionWorld.Person, SubmissionWorld.NameOf(SubmissionWorld.Domain));
        await SeededGrants.GrantAsync(database, SubmissionWorld.Person, Domain, "Anotação");
        await SeededAssignments.EveryoneAsync(database, SubmissionWorld.OtherDomain);
        world.EnterAgain();
        return world;
    }

    private static string LabelOf(string category) => JsonSerializer.Serialize(new { categories = new[] { category }, principals = new[] { category } });

    private static Task<IReadOnlyList<string>> StoredAsync(MarkingWorld world, string select) => world.Submissions.StoredAsync(select, SubmissionWorld.OtherDomain);
}
