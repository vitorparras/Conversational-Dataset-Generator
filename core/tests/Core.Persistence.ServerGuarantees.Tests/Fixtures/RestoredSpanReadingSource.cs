using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Content;
using Core.Persistence.Migrations;
using Core.Persistence.Tests.Content;

namespace Core.Persistence.Tests.Fixtures;

/// <summary>A database with a span of before there were readings, brought up to date, and then with the reading of an item by one span and the reading of another that found nothing.</summary>
[SuppressMessage("Design", "CA1515", Justification = "xunit builds the class fixture and the public test classes take it in their constructors.")]
public sealed class RestoredSpanReadingSource : IAsyncLifetime
{
    private const long Annotator = 1;

    private const string SpanOfBefore =
        "INSERT INTO content.annotation (domain_id, author_id, taxonomy_version, target_kind, item_id, span_start, span_end, span_unit, outcome, categories, principal, principal_derived, axis_values, "
        + "provenance, scope_first_item, scope_last_item, scope_neighbour_read, scope_items_read, support_whole, campaign_id) "
        + "VALUES (1, @author, '" + SeededAnnotations.Version + "', 'span', @item, 0, 5, 'code-point', 'decided', 'zqx-cat-a', 'zqx-cat-a', false, 'zqx-eixo/alto', 'created', @item, @item, false, 1, true, "
        + SeededAnnotations.OpenCampaign + ")";

    private const string ItsEvent =
        "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason) "
        + "SELECT @author, 'annotation', max(id), 'annotation_recorded', 'administrative_act' FROM content.annotation";

    private FidelityWorld? world;

    internal FidelityWorld World => world ?? throw new InvalidOperationException("The source was not started.");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        world = await FidelityWorld.CreateAsync(before: "202701011800-span-reading");
        List<long> items = [];
        foreach (var word in new[] { "um", "dois", "tres" })
        {
            items.Add(await world.Writer.AddPseudonymizedItemAsync(
                1, ItemTexts.PseudonymizedItem($"texto bruto {word} zqx", $"texto sanitizado {word} zqx", $"texto pseudonimizado {word} zqx"), Token));
        }

        await world.RunAsOwnerAsync(SeededGrants.FollowingTheRegistry);
        await world.AssignAsync(1);
        await WriteBeforeAsync(world, items[0]);
        Assert.Equal(MigrationOutcome.Applied, (await world.MigrateAsync(EmbeddedMigrations.Load())).Outcome);

        var annotations = new Annotations(world.DataSource, TimeProvider.System, SeededAnnotations.Alike);
        foreach (var (item, spanned) in new[] { (items[1], true), (items[2], false) })
        {
            var row = await SeededAnnotations.InOpenCampaignAsync(world.DataSource, SeededAnnotations.Row(1, Annotator, item));
            var clearance = Assert.NotNull(await annotations.ClearanceOfAsync(Annotator, 1, item, Token));
            AnnotationRow[] spans = spanned ? [row with { Span = new AnnotationSpan(0, 5, clearance) }] : [];
            Assert.Equal(AnnotationOutcome.Recorded, (await annotations.RecordReadingAsync(new SpanReading(SeededAnnotations.HeaderOf(row), clearance, spans), Token)).Outcome);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (world is not null)
        {
            await world.DisposeAsync();
        }
    }

    private static async Task WriteBeforeAsync(FidelityWorld world, long item)
    {
        await using var transaction = await ContentTransaction.BeginAsync(world.DataSource, ContentActor.Person(Annotator), 1, Token);
        foreach (var statement in new[] { SpanOfBefore, ItsEvent })
        {
            // nosemgrep: sql-concatenation-csharp runs the two constants of this class, never input.
            await using var command = transaction.CreateCommand(statement);
            _ = command.Parameters.AddWithValue("author", Annotator);
            _ = command.Parameters.AddWithValue("item", item);
            Assert.Equal(1, await command.ExecuteNonQueryAsync(Token));
        }

        await transaction.CommitAsync(Token);
    }
}
