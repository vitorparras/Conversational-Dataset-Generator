using Core.Annotation;
using Core.Persistence.Content;
using Core.Persistence.Tests.Fixtures;
using Core.Tests.Support.Annotation;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// What the database keeps of a change of the taxonomy: a digest of each category, which a version recorded without them takes once from its own file, the changes declared, with an
/// event of the chain for each, and the annotations, which stay as they were.
/// </summary>
[Trait("Category", "Database")]
public sealed class TaxonomyChangeRecordTests
{
    private const string Digests = "SELECT category_digests FROM content.taxonomy_version WHERE version = 'ensaio-1'";

    private const string Declared =
        "SELECT coalesce(string_agg(concat_ws('|', actor_system, item_kind, item_id, reason, reference), ' + ' ORDER BY sequence), '') FROM public.custody_event WHERE step = 'taxonomy_change_declared'";

    private static readonly string OfEach = $"zqx-cat-a={new string('1', 64)}\nzqx-cat-b={new string('2', 64)}";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task VersionKeepsADigestOfEachCategory()
    {
        await using var world = await ContentWorld.CreateAsync();
        var rehearsal = new RehearsalVersion(RehearsalFolders.First);
        var digests = TaxonomyComparison.DigestsOf(rehearsal.Taxonomy);

        Assert.Null(await new TaxonomyVersions(world.DataSource).RecordAsync([rehearsal.Row(1) with { CategoryDigests = digests }], Token));

        var kept = (string)(await world.InDomainAsync(1, "SELECT category_digests FROM content.taxonomy_version"))!;
        Assert.Equal(digests, kept);
        Assert.Equal(rehearsal.Taxonomy.Categories.Select(category => category.Id), kept.Split('\n').Select(line => line.Split('=')[0]));
    }

    /// <summary>The digest recorded proves the file: another file under the same version completes nothing, its own does, and what is complete does not change again.</summary>
    [DatabaseFact]
    public async Task VersionWithoutDigestsIsCompletedFromItsOwnFile()
    {
        await using var world = await ContentWorld.CreateAsync();
        var versions = new TaxonomyVersions(world.DataSource);
        Assert.Null(await versions.RecordAsync([Row("ensaio-1", 'a')], Token));

        var ofAnotherFile = await versions.RecordAsync([Row("ensaio-1", 'b') with { CategoryDigests = OfEach }], Token);
        var afterAnother = await world.InDomainAsync(1, Digests);
        var ofItsOwn = await versions.RecordAsync([Row("ensaio-1", 'a') with { CategoryDigests = OfEach }], Token);
        var again = await versions.RecordAsync([Row("ensaio-1", 'a') with { CategoryDigests = $"zqx-cat-a={new string('9', 64)}" }], Token);

        Assert.Contains("já foi carregada com outro conteúdo", ofAnotherFile, StringComparison.Ordinal);
        Assert.All<object?>([afterAnother, ofItsOwn, again], Assert.Null);
        Assert.Equal(OfEach, await world.InDomainAsync(1, Digests));
    }

    /// <summary>The completion is the one change a version takes: not together with another column, not twice and not back to none, by any session.</summary>
    [DatabaseFact]
    public async Task CompletionOfAVersionChangesNothingElseAndHappensOnce()
    {
        await using var world = await ContentWorld.CreateAsync();
        Assert.Null(await new TaxonomyVersions(world.DataSource).RecordAsync([Row("ensaio-1", 'a')], Token));

        var withAnother = await RefusedAsync(world, $"UPDATE content.taxonomy_version SET category_digests = '{OfEach}', version = 'ensaio-2'");
        var ofNothing = await RefusedAsync(world, "UPDATE content.taxonomy_version SET category_digests = NULL");
        _ = await world.OwnerInDomainAsync(1, $"UPDATE content.taxonomy_version SET category_digests = '{OfEach}'");
        var twice = await RefusedAsync(world, $"UPDATE content.taxonomy_version SET category_digests = 'zqx-cat-a={new string('9', 64)}'");
        var back = await RefusedAsync(world, "UPDATE content.taxonomy_version SET category_digests = NULL");

        Assert.Equal(["CE006", "CE006", "CE006", "CE006"], [withAnother, ofNothing, twice, back]);
        Assert.Equal(OfEach, await world.InDomainAsync(1, Digests));
    }

    /// <summary>A writing, even of no row, is refused while the chain is broken, so the same file of a complete version must write nothing to start.</summary>
    [DatabaseFact]
    public async Task CompleteVersionStartsWhileTheChainIsBroken()
    {
        await using var world = await ContentWorld.CreateAsync();
        var versions = new TaxonomyVersions(world.DataSource);
        Assert.Null(await versions.RecordAsync([Row("ensaio-1", 'a') with { CategoryDigests = OfEach }], Token));
        await world.BreakTheChainAsync();

        Assert.Null(await versions.RecordAsync([Row("ensaio-1", 'a') with { CategoryDigests = OfEach }], Token));
    }

    [DatabaseFact]
    public async Task AnnotationsStayUnderTheirVersion()
    {
        const string annotations = "SELECT string_agg(to_jsonb(a)::text, ' + ' ORDER BY id) FROM content.annotation a";
        await using var world = await ContentWorld.CreateAsync();
        await AnnotateAsync(world);
        var before = await world.InDomainAsync(1, annotations);

        var recorded = await new TaxonomyVersions(world.DataSource).RecordAsync(
            [Row("ensaio-2", 'b') with { Categories = "zqx-cat-b", CategoryDigests = OfEach.Split('\n')[1], DeclaredChanges = "removed/zqx-cat-a" }], Token);

        Assert.Null(recorded);
        Assert.Equal(before, await world.InDomainAsync(1, annotations));
        Assert.Equal("ensaio-1|zqx-cat-a", await world.InDomainAsync(1, "SELECT taxonomy_version || '|' || principal FROM content.annotation"));
    }

    /// <summary>One event for each category, in the transaction of the version and only when it is written: the same file at the next start adds none.</summary>
    [DatabaseFact]
    public async Task EachDeclaredChangeHasItsEventOnceWithTheKindAndTheCategory()
    {
        var longest = new string('z', 64);
        await using var world = await ContentWorld.CreateAsync();
        var versions = new TaxonomyVersions(world.DataSource);
        var changed = Row("ensaio-2", 'b') with { DeclaredChanges = $"removed/zqx-cat-a\nclarified/zqx-cat-b\nsplit/zqx-cat-c\nredefined/{longest}" };
        var refused = await versions.RecordAsync([changed, Row("ensaio-1", 'a') with { DomainId = 2 }, Row("ensaio-1", 'b') with { DomainId = 2 }], Token);
        var afterTheRefusal = await world.ScalarAsync(Declared);

        Assert.Null(await versions.RecordAsync([changed], Token));
        Assert.Null(await versions.RecordAsync([changed], Token));

        Assert.NotNull(refused);
        Assert.Equal("", afterTheRefusal);
        Assert.Equal(
            string.Join(" + ", new[] { "removed/zqx-cat-a", "clarified/zqx-cat-b", "split/zqx-cat-c", "redefined/" + longest }.Select(change => "t|domain|1|administrative_act|" + change)),
            await world.ScalarAsync(Declared));
        Assert.Equal(changed.DeclaredChanges, await world.InDomainAsync(1, "SELECT declared_changes FROM content.taxonomy_version"));
    }

    [DatabaseTheory]
    [InlineData(null)]
    [InlineData("removed")]
    [InlineData("removida/zqx-cat-a")]
    [InlineData("removed/Zqx texto")]
    public async Task EventOfAChangeOfAnotherFormIsRefusedByTheDatabase(string? reference)
    {
        await using var world = await ContentWorld.CreateAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.ScalarAsync(
            "INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason, reference) VALUES (true, 'domain', 1, 'taxonomy_change_declared', 'administrative_act', @reference)",
            ("reference", (object?)reference ?? DBNull.Value)));

        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
    }

    /// <summary>A new version is compared with every one its domain has, the last first; one already recorded, or the first of a domain, is compared with none, and a defect writes nothing.</summary>
    [DatabaseFact]
    public async Task NewVersionIsComparedWithEveryOneOfItsDomainTheLastFirst()
    {
        await using var world = await ContentWorld.CreateAsync();
        await AnnotateAsync(world);

        var withoutDigests = await ComparedWithAsync(world, Row("ensaio-9", 'd'));
        Assert.Null(await new TaxonomyVersions(world.DataSource).RecordAsync([Row("ensaio-2", 'b') with { CategoryDigests = OfEach }], Token));
        var ofTwo = await ComparedWithAsync(world, Row("ensaio-9", 'd'));
        var alreadyRecorded = await ComparedWithAsync(world, Row("ensaio-1", 'a'));
        var first = await ComparedWithAsync(world, Row("ensaio-7", 'c') with { DomainId = 2 });
        var ofADomainNotAnnotated = await ComparedWithAsync(world, Row("ensaio-9", 'd') with { DomainId = 2 });

        Assert.Equal([new PreviousTaxonomyVersion("ensaio-1", null, true)], withoutDigests);
        Assert.Equal([new PreviousTaxonomyVersion("ensaio-2", OfEach, true), new PreviousTaxonomyVersion("ensaio-1", null, true)], ofTwo);
        Assert.Empty(alreadyRecorded);
        Assert.Empty(first);
        Assert.Equal([new PreviousTaxonomyVersion("ensaio-7", null, false)], ofADomainNotAnnotated);
    }

    /// <summary>The first annotation of the domain, still being recorded when the start asks for the versions, is waited for and seen by the comparison.</summary>
    [DatabaseFact]
    public async Task FirstAnnotationBeingRecordedIsWaitedForAndSeen()
    {
        await using var world = await ContentWorld.CreateAsync();
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        var (author, item) = (await world.PersonAsync("zqx-active"), await world.AssignedItemAsync());
        await SeededCampaigns.CoverAsync(world.Database.AppConnectionString, 1);
        await using var annotating = await ContentTransaction.BeginAsync(world.DataSource, ContentActor.Person(author), 1, Token);
        _ = await SeededAnnotations.WriteAsync(annotating, 1, author, item);

        var comparing = ComparedWithAsync(world, Row("ensaio-2", 'b'));
        await Contention.UntilSomeoneWaitsAsync(world, writing: comparing);
        await annotating.CommitAsync(Token);

        Assert.Equal([new PreviousTaxonomyVersion("ensaio-1", null, true)], await comparing);
    }

    /// <summary>With the comparison made and the version still being written, no campaign opens in the domain, and with none open nothing is annotated: what was compared is what is recorded.</summary>
    [DatabaseFact]
    public async Task CampaignWaitsForTheVersionBeingRecorded()
    {
        await using var world = await ContentWorld.CreateAsync();
        var versions = new TaxonomyVersions(world.DataSource);
        Assert.Null(await versions.RecordAsync([Row("ensaio-1", 'a')], Token));
        Task<string?> recording;
        Task opening;

        await using (var another = await ContentTransaction.BeginAsync(world.DataSource, ContentActor.Of(SystemWork.Taxonomy), 1, Token))
        {
            await using var insert = another.CreateCommand(
                "INSERT INTO content.taxonomy_version (domain_id, version, digest, categories, undecided_reasons) SELECT domain_id, 'ensaio-2', repeat('c', 64), categories, undecided_reasons FROM content.taxonomy_version");
            Assert.Equal(1, await insert.ExecuteNonQueryAsync(Token));
            recording = versions.RecordAsync([Row("ensaio-2", 'b')], Token);
            await Contention.UntilSomeoneWaitsAsync(world, writing: recording);
            opening = SeededCampaigns.CoverAsync(world.Database.AppConnectionString, 1);
            await Contention.UntilSomeoneWaitsAsync(world, sessions: 2, opening);
        }

        Assert.Null(await recording);
        await opening;
        Assert.Equal("ensaio-1,ensaio-2", await world.InDomainAsync(1, "SELECT string_agg(version, ',' ORDER BY id) FROM content.taxonomy_version"));
    }

    private static TaxonomyVersionRow Row(string version, char digest) =>
        new(1, "zqx-dominio-1", version, new string(digest, 64), "zqx-cat-a\nzqx-cat-b", "zqx-eixo/baixo\nzqx-eixo/alto", "contexto-insuficiente");

    /// <summary>The versions the one given is compared with, none when it is not compared; a defect is found in every comparison, and the recording answers it.</summary>
    private static async Task<IReadOnlyList<PreviousTaxonomyVersion>> ComparedWithAsync(ContentWorld world, TaxonomyVersionRow row)
    {
        IReadOnlyList<PreviousTaxonomyVersion> before = [];
        var refused = await new TaxonomyVersions(world.DataSource).RecordAsync(
            [row],
            (compared, recorded) =>
            {
                Assert.Equal(row, compared);
                before = recorded;
                return ["zqx-defeito"];
            },
            Token);
        Assert.Equal(before.Count > 0 ? "zqx-defeito" : null, refused);
        return before;
    }

    /// <summary>One annotation under the first version, with the campaign it was made in closed, since an open one holds the version.</summary>
    private static async Task AnnotateAsync(ContentWorld world)
    {
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        _ = await SeededAnnotations.RecordAsync(world.DataSource, 1, await world.PersonAsync("zqx-active"), await world.AssignedItemAsync());
        await SeededCampaigns.CloseAsync(world.Database.AppConnectionString, 1);
    }

    private static async Task<string> RefusedAsync(ContentWorld world, string statement) =>
        (await Assert.ThrowsAsync<PostgresException>(() => world.OwnerInDomainAsync(1, statement))).SqlState;
}
