using Core.Ingestion.Sanitizing;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Tests.Fixtures;
using static Core.Host.Tests.ConversationRerun;

namespace Core.Host.Tests;

/// <summary>
/// The steps in force in the rerun of a message of a conversation: they run once on the message, whether the rerun brings back a name new to it or not, and the answer is
/// written from what they made.
/// </summary>
[Trait("Category", "Database")]
public sealed class RerunConversationStepsTests
{
    [DatabaseTheory]
    [InlineData(Cut + " e ZqxJoão saiu", RerunOutcome.Replaced)]
    [InlineData("e ZqxJoão saiu", RerunOutcome.Identical)]
    public async Task StepsRunOnceOnTheMessageRerun(string text, RerunOutcome outcome)
    {
        var counting = new CountingStep();
        var steps = new SanitizationSteps([.. CompositionRoot.StepsOf().Steps, counting]);
        await using var rerun = await CreateAsync(Table(PersonOf("ZqxJoão", 1)), [("ZQXANA", "ZqxJoão chegou"), ("ZQXBETO", text)], ("ZqxJoão", "PERSON"));
        var holds = await rerun.HoldAllAsync(steps);

        var result = await rerun.ResanitizeAsync(holds[1], steps);

        Assert.Equal(outcome, result.Outcome);
        Assert.Equal(1, counting.Runs);
    }

    /// <summary>A step that edits nothing and counts the texts it was given.</summary>
    private sealed class CountingStep : ISanitizationStep
    {
        public string Name => "zqx_conta";

        public int Version => 1;

        public StepScope? Scope { get; } = new("nada", "o texto inteiro");

        internal int Runs { get; private set; }

        public IReadOnlyList<SanitizationEdit> Edits(StepInput input)
        {
            Runs++;
            return [];
        }
    }
}
