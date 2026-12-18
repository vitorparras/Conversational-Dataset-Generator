using Core.Persistence.Content;
using Core.Persistence.Tests.Fixtures;
using Core.Tests.Support.Annotation;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The table of the annotations (#122) holds what the core judges before it writes, for a label that comes by any other way: the label inside the version it names, the
/// principal inside the set, each annotation written once with its event, and a correction pointing to the previous and never independent. Every case runs under each
/// rehearsal taxonomy, so that no rule of the database depends on an identifier.
/// </summary>
[Trait("Category", "Database")]
public sealed class AnnotationTableTests
{
    private const string OutsideTheRules = "CE007";
    private const string WrittenOnce = "CE006";
    private const string WithoutEvent = "CE005";

    private const string ScopeColumns = "scope_first_item, scope_last_item, scope_neighbour_read, scope_items_read, support_whole, campaign_id) ";
    private const string ScopeValues = "@item, @item, false, 1, true, " + SeededAnnotations.OpenCampaign + ") ";

    private const string Decided =
        "INSERT INTO content.annotation (domain_id, author_id, taxonomy_version, target_kind, item_id, outcome, categories, principal, principal_derived, axis_values, provenance, "
        + ScopeColumns + "VALUES (1, @author, @version, 'item', @item, 'decided', @categories, @principal, @derived, @axes, 'created', " + ScopeValues + "RETURNING id";

    private const string Undecided =
        "INSERT INTO content.annotation (domain_id, author_id, taxonomy_version, target_kind, item_id, outcome, undecided_reason, provenance, "
        + ScopeColumns + "VALUES (1, @author, @version, 'item', @item, 'undecided', @reason, 'created', " + ScopeValues + "RETURNING id";

    private const string Correcting =
        "INSERT INTO content.annotation (domain_id, author_id, taxonomy_version, target_kind, item_id, outcome, categories, principal, principal_derived, axis_values, provenance, "
        + "corrects, not_independent, " + ScopeColumns + "VALUES (1, @author, @version, 'item', @item, 'decided', @category, @category, false, @axes, 'created', @corrects, @independent, "
        + ScopeValues + "RETURNING id";

    private const string EventOfTheLast =
        "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason) "
        + "SELECT @eventAuthor, 'annotation', max(id), 'annotation_recorded', 'administrative_act' FROM content.annotation";

    private const string Count = "SELECT count(*) FROM content.annotation";

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task LabelOutsideTheVersionIsRefusedByTheDatabase(string rehearsal)
    {
        var names = new RehearsalVersion(rehearsal);
        await using var world = await WorldAsync(names);
        var (author, item) = (await world.PersonAsync("zqx-active"), await ItemAsync(world));

        string[] refusals =
        [
            await DecidedRefusedAsync(world, names, author, item, ("zqx-cat-x", "zqx-cat-x", names.Axes)),
            await DecidedRefusedAsync(world, names, author, item, (names.Last + "\n" + names.First, names.First, names.Axes)),
            await DecidedRefusedAsync(world, names, author, item, (names.First + "\n" + names.First, names.First, names.Axes)),
            await DecidedRefusedAsync(world, names, author, item, (names.First, names.First, names.Axes.Replace(names.Axis + "/", names.Axis + "/zqx-", StringComparison.Ordinal))),
            await DecidedRefusedAsync(world, names, author, item, (names.First, names.First, names.OtherValue + "\n" + names.Axes)),
            await DecidedRefusedAsync(world, names, author, item, (names.First, names.First, null)),
            await DecidedRefusedAsync(world, names, author, item, (names.First, names.First, names.Axes + "\nzqx-outro/alto")),
            ConstraintOf(await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAsync(1, Undecided, ("author", author), ("version", names.Version), ("item", item), ("reason", "zqx-motivo")))),
        ];

        Assert.Equal(
            [
                $"{OutsideTheRules}:annotation_category_of_the_version", $"{OutsideTheRules}:annotation_categories_in_order", $"{OutsideTheRules}:annotation_categories_in_order",
                $"{OutsideTheRules}:annotation_one_value_per_axis", $"{OutsideTheRules}:annotation_one_value_per_axis", $"{OutsideTheRules}:annotation_one_value_per_axis",
                $"{OutsideTheRules}:annotation_one_value_per_axis", $"{OutsideTheRules}:annotation_reason_of_the_version",
            ],
            refusals);
        Assert.Equal(0L, (long)(await world.InDomainAsync(1, Count))!);
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task PrincipalOutsideTheSetIsRefusedByTheDatabase(string rehearsal)
    {
        var names = new RehearsalVersion(rehearsal);
        await using var world = await WorldAsync(names);
        var (author, item) = (await world.PersonAsync("zqx-active"), await ItemAsync(world));

        string[] refusals =
        [
            await DecidedRefusedAsync(world, names, author, item, (names.First, names.Last, names.Axes)),
            await DecidedRefusedAsync(world, names, author, item, (names.First + "\n" + names.Last, names.Last, names.Axes), derived: true),
            await DecidedRefusedAsync(world, names, author, item, (names.First, names.First, names.Axes), derived: true),
        ];

        Assert.Equal(
            [$"{PostgresErrorCodes.CheckViolation}:annotation_principal_in_the_set", $"{PostgresErrorCodes.CheckViolation}:annotation_derived_principal",
                $"{PostgresErrorCodes.CheckViolation}:annotation_derived_principal"],
            refusals);
        Assert.Equal(0L, (long)(await world.InDomainAsync(1, Count))!);
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task AnnotationCannotBeChangedNorRemoved(string rehearsal)
    {
        var names = new RehearsalVersion(rehearsal);
        await using var world = await WorldAsync(names);
        var author = await world.PersonAsync("zqx-active");
        var recorded = await RecordAsync(world, RowOf(names, author, await ItemAsync(world)));
        const string Change = "UPDATE content.annotation SET principal = @category, categories = @category";
        const string Remove = "DELETE FROM content.annotation";

        var changedByOwner = await Assert.ThrowsAsync<PostgresException>(() => world.OwnerInDomainAsync(1, Change, ("category", names.Last)));
        var removedByOwner = await Assert.ThrowsAsync<PostgresException>(() => world.OwnerInDomainAsync(1, Remove));
        var truncatedByOwner = await Assert.ThrowsAsync<PostgresException>(() => world.ScalarAsync("TRUNCATE content.annotation CASCADE"));
        var changedByApplication = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAsync(1, Change, ("category", names.Last)));
        var removedByApplication = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAsync(1, Remove));

        Assert.Equal(
            (WrittenOnce, WrittenOnce, WrittenOnce, PostgresErrorCodes.InsufficientPrivilege, PostgresErrorCodes.InsufficientPrivilege),
            (changedByOwner.SqlState, removedByOwner.SqlState, truncatedByOwner.SqlState, changedByApplication.SqlState, removedByApplication.SqlState));
        Assert.Equal(names.First, await world.InDomainAsync(1, "SELECT principal FROM content.annotation WHERE id = @id", ("id", recorded)));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task AnnotationWithoutItsEventIsRefused(string rehearsal)
    {
        var names = new RehearsalVersion(rehearsal);
        await using var world = await WorldAsync(names);
        var (author, other, item) = (await world.PersonAsync("zqx-active"), await world.PersonAsync("zqx-curator"), await ItemAsync(world));
        (string, object)[] values =
        [
            ("author", author), ("version", names.Version), ("item", item), ("categories", names.First), ("principal", names.First), ("derived", false), ("axes", names.Axes),
        ];

        var alone = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAsync(1, Decided, values));
        var byAnother = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAfterAsync(Decided, 1, EventOfTheLast, [.. values, ("eventAuthor", other)]));
        _ = await world.InDomainAfterAsync(Decided, 1, EventOfTheLast, [.. values, ("eventAuthor", author)]);

        Assert.Equal((WithoutEvent, WithoutEvent), (alone.SqlState, byAnother.SqlState));
        Assert.Equal(1L, (long)(await world.InDomainAsync(1, Count))!);
        Assert.Equal(
            "annotation_recorded:administrative_act:-",
            await world.ScalarAsync("SELECT step || ':' || reason || ':' || coalesce(reference, '-') FROM public.custody_event WHERE item_kind = 'annotation'"));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task CorrectionPointsToThePreviousAndIsNotIndependent(string rehearsal)
    {
        var names = new RehearsalVersion(rehearsal);
        await using var world = await WorldAsync(names);
        var (author, other, item) = (await world.PersonAsync("zqx-active"), await world.PersonAsync("zqx-curator"), await ItemAsync(world));
        var annotations = new Annotations(world.DataSource, TimeProvider.System);
        var first = RowOf(names, author, item);
        var previous = await RecordAsync(world, first);

        var correction = await RecordAsync(world, first with { Categories = names.Last, Principal = names.Last, Corrects = previous });
        var again = await annotations.RecordAsync(first with { Corrects = previous }, TestContext.Current.CancellationToken);
        (string, object)[] label = [("version", names.Version), ("item", item), ("category", names.Last), ("axes", names.Axes), ("corrects", correction)];
        var independent = await Assert.ThrowsAsync<PostgresException>(
            () => world.InDomainAsync(1, Correcting, [.. label, ("author", author), ("independent", false)]));
        var ofAnother = await Assert.ThrowsAsync<PostgresException>(
            () => world.InDomainAsync(ContentActor.Person(other), 1, Correcting, [.. label, ("author", other), ("independent", true)]));
        var missing = await annotations.RecordAsync(first with { Corrects = correction + 100 }, TestContext.Current.CancellationToken);

        Assert.Equal(
            $"{previous}:True",
            await world.InDomainAsync(1, "SELECT corrects || ':' || (CASE WHEN not_independent THEN 'True' ELSE 'False' END) FROM content.annotation WHERE id = @id", ("id", correction)));
        Assert.Equal(
            (AnnotationOutcome.AlreadyCorrected, $"{PostgresErrorCodes.CheckViolation}:annotation_correction_not_independent", $"{OutsideTheRules}:annotation_correction_of_the_same",
                AnnotationOutcome.CorrectedNotFound),
            (again.Outcome, ConstraintOf(independent), ConstraintOf(ofAnother), missing.Outcome));
        Assert.Equal(2L, (long)(await world.InDomainAsync(1, Count))!);
    }

    private static async Task<ContentWorld> WorldAsync(RehearsalVersion names)
    {
        var world = await ContentWorld.CreateAsync();
        var refused = await new TaxonomyVersions(world.DataSource).RecordAsync([names.Row(1)], TestContext.Current.CancellationToken);
        Assert.Null(refused);
        return world;
    }

    private static AnnotationRow RowOf(RehearsalVersion names, long author, long item) =>
        new(1, author, names.Version, item)
        {
            Categories = names.First,
            Principal = names.First,
            PrincipalDerived = false,
            AxisValues = names.Axes,
            Scope = SeededAnnotations.ScopeOf(item),
        };

    /// <summary>An item assigned to who annotates in the domain, which an annotation of it asks for.</summary>
    private static async Task<long> ItemAsync(ContentWorld world)
    {
        var item = await world.Writer.AddPseudonymizedItemAsync(
            1, ItemTexts.PseudonymizedItem("texto bruto zqx", "texto sanitizado zqx", "texto pseudonimizado zqx"), TestContext.Current.CancellationToken);
        await SeededAssignments.EveryoneAsync(world.Database, 1);
        return item;
    }

    private static async Task<long> RecordAsync(ContentWorld world, AnnotationRow row)
    {
        var result = await new Annotations(world.DataSource, TimeProvider.System).RecordAsync(row, TestContext.Current.CancellationToken);
        Assert.Equal(AnnotationOutcome.Recorded, result.Outcome);
        return result.Id!.Value;
    }

    private static async Task<string> DecidedRefusedAsync(
        ContentWorld world, RehearsalVersion names, long author, long item, (string Categories, string Principal, string? Axes) label, bool derived = false)
    {
        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAsync(
            1, Decided, ("author", author), ("version", names.Version), ("item", item), ("categories", label.Categories), ("principal", label.Principal), ("derived", derived),
            ("axes", (object?)label.Axes ?? DBNull.Value)));
        return ConstraintOf(refused);
    }

    private static string ConstraintOf(PostgresException refused) => refused.SqlState + ":" + refused.ConstraintName;
}
