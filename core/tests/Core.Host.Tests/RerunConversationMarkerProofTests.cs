using System.Text.RegularExpressions;
using Core.Boundary.Fake;
using Core.Boundary.Text;
using Core.Host.Tests.Submissions;
using Core.Ingestion.Sanitizing;
using Core.Persistence.Content;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests;

/// <summary>
/// Proof of the marker of a person in a rerun of a conversation pseudonymized after the coreference (requirement 006, first criterion): the steps the batch was sanitized with removed
/// the person from the messages that hold the zqx cut, as a version that removed too much, and the steps in force leave the person, who comes back in those messages. Each test asserts
/// what the criterion asks, one marker for the same person in every message of the conversation.
/// </summary>
[Trait("Category", "Database")]
public sealed class RerunConversationMarkerProofTests
{
    private const string Cut = "zqxcorta";

    private static readonly Regex Person = new("PESSOA_[0-9]+", RegexOptions.None, TimeSpan.FromSeconds(1));

    private static readonly SanitizationSteps Removing = new([new DestinationsStep(), new CutStep()]);

    [DatabaseFact]
    public async Task PersonTheRerunBringsBackInTwoMessagesGetsOneMarkerInBoth()
    {
        var request = SubmissionWorld.Request(SubmissionWorld.Messages(("ZQXANA", $"{Cut} ZQX-FAKE-PERSON-1 chegou"), ("ZQXBETO", $"{Cut} e ZQX-FAKE-PERSON-1 saiu")));
        await using var world = await RerunWorld.CreateAsync(new FakeRecognizer(), request, Removing);
        var before = await TextsAsync(world);

        var progress = await RerunAsync(world);

        var after = await TextsAsync(world);
        Assert.Equal((2L, 0L, 0L), (progress.Replaced, progress.Identical, progress.Refused));
        Assert.All(before, text => Assert.DoesNotMatch(Person, text));
        Assert.Equal(MarkerOf(after[0]), MarkerOf(after[1]));
    }

    [DatabaseFact]
    public async Task PersonTheRerunBringsBackInOneMessageGetsTheMarkerItHasInAnother()
    {
        var request = SubmissionWorld.Request(SubmissionWorld.Messages(("ZQXANA", "ZQX-FAKE-PERSON-1 chegou"), ("ZQXBETO", $"{Cut} e ZQX-FAKE-PERSON-1 saiu")));
        await using var world = await RerunWorld.CreateAsync(new FakeRecognizer(), request, Removing);
        var before = await TextsAsync(world);

        var progress = await RerunAsync(world);

        var after = await TextsAsync(world);
        Assert.Equal((1L, 1L, 0L), (progress.Replaced, progress.Identical, progress.Refused));
        Assert.Equal((before[0], false), (after[0], Person.IsMatch(before[1])));
        Assert.Equal(MarkerOf(before[0]), MarkerOf(after[1]));
    }

    // The person leaves one message in a rerun and stays in the other; the next rerun brings the person back with the marker the batch still holds.
    [DatabaseFact]
    public async Task PersonThatLeftAMessageInOneRerunComesBackWithTheSameMarker()
    {
        var removing = new SanitizationSteps([.. CompositionRoot.StepsOf().Steps, new ConversationRerun.ForgetStep("zqx_esquece", [("ZqxJoão", "PERSON")])]);
        await using var rerun = await ConversationRerun.CreateAsync(
            ConversationRerun.Table(ConversationRerun.PersonOf("ZqxJoão", 1)), [("ZQXANA", "ZqxJoão chegou"), ("ZQXBETO", $"{Cut} e ZqxJoão saiu")]);
        var before = await rerun.TextsAsync();
        var leaving = new List<RerunOutcome>();
        foreach (var hold in await rerun.HoldAllAsync(removing))
        {
            leaving.Add((await rerun.ResanitizeAsync(hold, removing)).Outcome);
        }

        var left = await rerun.TextsAsync();
        var holds = await rerun.HoldAllAsync();

        var result = await rerun.ResanitizeAsync(holds[1]);

        Assert.Equal([RerunOutcome.Identical, RerunOutcome.Replaced], leaving);
        Assert.DoesNotMatch(Person, left[1]);
        Assert.Equal(RerunOutcome.Replaced, result.Outcome);
        Assert.Equal(MarkerOf(before[1]), MarkerOf((await rerun.TextsAsync())[1]));
    }

    private static async Task<RerunProgress> RerunAsync(RerunWorld world)
    {
        var rerun = await world.RequestAsync(CompositionRoot.StepsOf());
        await world.StartAsync(new SanitizationRerun(new Sanitizer(CompositionRoot.StepsOf(), new TextBoundaries())));
        await world.IdleAsync();
        return await world.ProgressAsync(rerun);
    }

    private static Task<string[]> TextsAsync(RerunWorld world) => SealedColumns.OpenedAsync(world.Submissions, ContentColumns.PseudonymizedText, "item_text");

    private static string MarkerOf(string text) => Assert.Single(Person.Matches(text)).Value;

    /// <summary>A step of an older version that removes every occurrence left in a message holding the zqx cut.</summary>
    private sealed class CutStep : ISanitizationStep
    {
        public string Name => "zqx_corte";

        public int Version => 1;

        public StepScope? Scope { get; } = new("as ocorrências das mensagens com o corte zqx", "o resto");

        public IReadOnlyList<SanitizationEdit> Edits(StepInput input) =>
            input.Text.Contains(Cut, StringComparison.Ordinal)
                ? [.. input.Occurrences.OrderBy(decided => decided.Occurrence.Start).Select(decided => new SanitizationEdit(decided.Occurrence.Start, decided.Occurrence.End, SanitizationMarker.Data))]
                : [];
    }
}
