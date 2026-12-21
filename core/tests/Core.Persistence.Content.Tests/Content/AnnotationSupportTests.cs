using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The support of an annotation (requirement 024) is of that annotation, never of the item: each person marks their own, nobody reaches the one of another before the item is closed, and
/// who marked none says so. It is written with its annotation, all or none, and nothing of it is changed after.
/// </summary>
[Trait("Category", "Database")]
public sealed class AnnotationSupportTests
{
    private const string OutsideTheRules = "CE007";
    private const string WrittenOnce = "CE006";

    private const string Spans =
        "SELECT coalesce(string_agg(concat_ws(':', s.annotation_id, s.item_id, s.span_start, s.span_end, s.span_unit), ',' ORDER BY s.id), '') FROM content.annotation_support s";

    private const string Labelled =
        "SELECT string_agg(concat_ws(':', a.id, a.principal, s.span_start, s.span_end), ',' ORDER BY s.id) "
        + "FROM content.annotation_support s JOIN content.annotation a ON a.id = s.annotation_id";

    private const string Wholes = "SELECT coalesce(string_agg(a.support_whole::text, ',' ORDER BY a.id), '') FROM content.annotation a";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task SupportBelongsToTheAnnotation()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);

        var ofFirst = await RecordedAsync(world, world.First, item, (0, 6), (7, 10));
        var ofSecond = await RecordedAsync(world, world.Second, item, (0, 6));

        Assert.Equal(
            $"{ofFirst}:{item}:0:6:code-point,{ofFirst}:{item}:7:10:code-point,{ofSecond}:{item}:0:6:code-point", await world.Content.AsSuperuserInDomainAsync(1, Spans));
    }

    [DatabaseFact]
    public async Task SupportOfAnotherIsInvisibleBeforeClosing()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        var annotation = await RecordedAsync(world, world.First, item, (0, 6));

        var seen = new List<object?>();
        foreach (var person in new[] { world.First, world.Second, world.Arbiter, world.Curator })
        {
            seen.Add(await world.AsAsync(ContentActor.Person(person), Spans));
        }

        Assert.Equal([$"{annotation}:{item}:0:6:code-point", string.Empty, string.Empty, string.Empty], seen);
    }

    [DatabaseFact]
    public async Task ArbitrationSeesTheSupportAfterClosing()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        var first = await RecordedAsync(world, world.First, item, (0, 6));
        var second = await RecordedAsync(world, world.Second, item, (7, 10));

        var byArbiter = await world.AsAsync(ContentActor.Person(world.Arbiter), Spans);
        var bySecond = await world.AsAsync(ContentActor.Person(world.Second), Spans);

        Assert.Equal(($"{first}:{item}:0:6:code-point,{second}:{item}:7:10:code-point", $"{second}:{item}:7:10:code-point"), ((string?)byArbiter, (string?)bySecond));
        Assert.Equal($"{first}:zqx-cat-a:0:6,{second}:zqx-cat-a:7:10", await world.AsAsync(ContentActor.Person(world.Arbiter), Labelled));
    }

    [DatabaseFact]
    public async Task WholeAsSupportIsRecordedExplicitly()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);

        _ = await RecordedAsync(world, world.First, item);
        _ = await RecordedAsync(world, world.Second, item, (0, 6));
        var unsaid = await world.RefusalAsync(ContentActor.Person(world.First), Insert(world.First, item, "NULL"));

        Assert.Equal("true,false", await world.Content.AsSuperuserInDomainAsync(1, Wholes));
        Assert.Equal($"{PostgresErrorCodes.CheckViolation}:annotation_support_required", unsaid);
    }

    [DatabaseFact]
    public async Task AnnotationThatSaysItHasSpansHasThem()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);

        var refused = await world.RefusalAsync(ContentActor.Person(world.First), Insert(world.First, item, "false"));

        Assert.Equal($"{OutsideTheRules}:annotation_support_has_spans", refused);
    }

    [DatabaseFact]
    public async Task WhoDidNotDecideMarksNoSupport()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        var undecided = SeededAnnotations.Row(1, world.First, item) with
        {
            UndecidedReason = "contexto-insuficiente",
            Categories = null,
            Principal = null,
            PrincipalDerived = null,
            AxisValues = null,
            Support = await SupportAsync(world, world.First, item, (0, 6)),
        };

        var refused = await Assert.ThrowsAsync<PostgresException>(() => SeededAnnotations.TryRecordAsync(world.Content.DataSource, undecided));

        Assert.Equal((PostgresErrorCodes.CheckViolation, "annotation_support_of_a_decision"), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseFact]
    public async Task WholeMaterialIsSupportedByAnyOfItsMessagesAndNoOther()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (batch, items) = await world.MaterialAsync("conversation", 2);
        var outside = await AssignedAsync(world);
        _ = await world.AssignAsync(items[0], world.First);
        _ = await world.AssignAsync(items[1], world.First);
        var ofBoth = $"{await SupportAsync(world, world.First, items[0], (0, 6))}\n{await SupportAsync(world, world.First, items[1], (7, 10))}";
        var whole = SeededAnnotations.Row(1, world.First, item: null) with { BatchId = batch };

        var recorded = await SeededAnnotations.TryRecordAsync(world.Content.DataSource, whole with { Support = ofBoth });
        var ofWhole = await RefusedAsync(world, whole with { Support = await SupportAsync(world, world.First, outside, (0, 6)) });
        var ofItem = await RefusedAsync(world, SeededAnnotations.Row(1, world.First, items[0]) with { Support = ofBoth });

        Assert.Equal(($"{OutsideTheRules}:annotation_support_of_its_target", $"{OutsideTheRules}:annotation_support_of_its_target"), (ofWhole, ofItem));
        Assert.Equal($"{recorded.Id}:{items[0]}:0:6:code-point,{recorded.Id}:{items[1]}:7:10:code-point", await world.Content.AsSuperuserInDomainAsync(1, Spans));
    }

    [DatabaseFact]
    public async Task SpanOfATextSinceChangedRecordsNothing()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        var current = AnnotationSupport.Of(await SupportAsync(world, world.First, item, (0, 6)))[0];
        var changed = AnnotationSupport.LinesOf([current, current with { Start = 7, End = 10, Clearance = current.Clearance + 1000 }]);

        var refused = await SeededAnnotations.TryRecordAsync(world.Content.DataSource, SeededAnnotations.Row(1, world.First, item) with { Support = changed });

        Assert.Equal((AnnotationOutcome.TextChanged, null), (refused.Outcome, refused.Id));
        Assert.Equal((string.Empty, string.Empty), ((string?)await world.Content.AsSuperuserInDomainAsync(1, Wholes), (string?)await world.Content.AsSuperuserInDomainAsync(1, Spans)));
    }

    [DatabaseTheory]
    [InlineData("(0, 6), (0, 6)", PostgresErrorCodes.UniqueViolation + ":annotation_support_once")]
    [InlineData("(-1, 6)", PostgresErrorCodes.CheckViolation + ":annotation_support_limits")]
    [InlineData("(6, 6)", PostgresErrorCodes.CheckViolation + ":annotation_support_limits")]
    public async Task DatabaseRefusesASpanRepeatedOrWithoutLimits(string spans, string refusal)
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        var supported = Insert(world.First, item, "false") + "; INSERT INTO content.annotation_support (domain_id, annotation_id, item_id, span_start, span_end, span_unit) "
            + $"SELECT 1, a.id, a.item_id, v.first, v.last, 'code-point' FROM content.annotation a CROSS JOIN (VALUES {spans}) AS v (first, last)";

        Assert.Equal(refusal, await world.RefusalAsync(ContentActor.Person(world.First), supported));
    }

    [DatabaseFact]
    public async Task ClearancesAreReadAtOnceAndAnItemWithNoTextToReadIsNotThere()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (item, other, emptied) = (await AssignedAsync(world), await AssignedAsync(world), await AssignedAsync(world));
        _ = await world.Content.Emptier.EmptyAsync(new ItemEmptying(ContentActor.Person(world.Curator), 1, emptied, EmptyingMotive.ContractRequirement, "PROT-2026/0042"), Token);
        var annotations = new Annotations(world.Content.DataSource, TimeProvider.System, SeededAnnotations.Alike);

        var read = await annotations.ClearancesOfAsync(world.First, 1, [item, other, emptied, item], Token);

        var expected = new Dictionary<long, long>
        {
            [item] = Assert.NotNull(await annotations.ClearanceOfAsync(world.First, 1, item, Token)),
            [other] = Assert.NotNull(await annotations.ClearanceOfAsync(world.First, 1, other, Token)),
        };
        Assert.Equal(expected, read);
    }

    [DatabaseFact]
    public async Task SupportIsNotAddedToAnAnnotationAlreadyRecorded()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        var annotation = await RecordedAsync(world, world.First, item, (0, 6));
        var later = string.Create(
            CultureInfo.InvariantCulture,
            $"INSERT INTO content.annotation_support (domain_id, annotation_id, item_id, span_start, span_end, span_unit) VALUES (1, {annotation}, {item}, 7, 10, 'code-point')");

        var refused = await world.RefusalAsync(ContentActor.Person(world.First), later);

        Assert.Equal($"{OutsideTheRules}:annotation_support_of_its_target", refused);
    }

    [DatabaseTheory]
    [InlineData("UPDATE content.annotation_support SET stale_at = now()")]
    [InlineData("UPDATE content.annotation_support SET span_end = 5")]
    [InlineData("DELETE FROM content.annotation_support")]
    [InlineData("INSERT INTO content.annotation_support (domain_id, annotation_id, item_id, span_start, span_end, span_unit, stale_at) "
        + "SELECT 1, annotation_id, item_id, 7, 10, 'code-point', now() FROM content.annotation_support")]
    public async Task ApplicationNeverChangesTheSupportNorMarksIt(string statement)
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        _ = await RecordedAsync(world, world.First, item, (0, 6));

        var refused = await world.RefusalAsync(ContentActor.Person(world.First), statement);

        Assert.Equal($"{PostgresErrorCodes.InsufficientPrivilege}:", refused);
    }

    [DatabaseTheory]
    [InlineData("UPDATE content.annotation_support SET span_end = 5")]
    [InlineData("UPDATE content.annotation_support SET stale_at = now(), span_end = 5")]
    [InlineData("UPDATE content.annotation_support SET stale_at = now(); UPDATE content.annotation_support SET stale_at = now()")]
    [InlineData("DELETE FROM content.annotation_support")]
    [InlineData("TRUNCATE content.annotation_support")]
    public async Task NoRoleChangesTheSupportBesidesMarkingItOnce(string statement)
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        _ = await RecordedAsync(world, world.First, item, (0, 6));

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.Content.AsSuperuserInDomainAsync(1, statement));

        Assert.Equal(WrittenOnce, refused.SqlState);
    }

    private static async Task<long> AssignedAsync(AssignmentWorld world)
    {
        var item = await world.ItemAsync();
        _ = await world.AssignAsync(item, world.First);
        _ = await world.AssignAsync(item, world.Second);
        return item;
    }

    private static async Task<long> RecordedAsync(AssignmentWorld world, long author, long item, params (int Start, int End)[] spans)
    {
        var row = SeededAnnotations.Row(1, author, item) with { Support = await SupportAsync(world, author, item, spans) };
        return Assert.NotNull((await SeededAnnotations.TryRecordAsync(world.Content.DataSource, row)).Id);
    }

    private static async Task<string?> SupportAsync(AssignmentWorld world, long author, long item, params (int Start, int End)[] spans)
    {
        var clearance = Assert.NotNull(await new Annotations(world.Content.DataSource, TimeProvider.System, SeededAnnotations.Alike).ClearanceOfAsync(author, 1, item, Token));
        return AnnotationSupport.LinesOf(spans.Select((span, at) => new AnnotationSupport(item, at + 1, span.Start, span.End, clearance)));
    }

    private static async Task<string> RefusedAsync(AssignmentWorld world, AnnotationRow row)
    {
        var refused = await Assert.ThrowsAsync<PostgresException>(() => SeededAnnotations.TryRecordAsync(world.Content.DataSource, row));
        return $"{refused.SqlState}:{refused.ConstraintName}";
    }

    // The annotation and its event, so that only what is said of the support is left to refuse.
    private static string Insert(long author, long item, string whole) => string.Create(
        CultureInfo.InvariantCulture,
        $"INSERT INTO content.annotation (domain_id, author_id, taxonomy_version, target_kind, item_id, outcome, categories, principal, principal_derived, axis_values, provenance, "
        + $"scope_first_item, scope_last_item, scope_neighbour_read, scope_items_read, support_whole, campaign_id) VALUES (1, {author}, '{SeededAnnotations.Version}', 'item', {item}, 'decided', "
        + $"'zqx-cat-a', 'zqx-cat-a', false, 'zqx-eixo/alto', 'created', {item}, {item}, false, 1, {whole}, {SeededAnnotations.OpenCampaign}); "
        + $"INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason) "
        + $"SELECT {author}, 'annotation', max(id), 'annotation_recorded', 'administrative_act' FROM content.annotation");
}
