using Core.Boundary.Fake;
using Core.Boundary.Text;
using Core.Host.Submissions;
using Core.Host.Tests.Logging;
using Core.Host.Tests.Submissions;
using Core.Ingestion.Pseudonymizing;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Core.Host.Tests.Privacy;

/// <summary>
/// The submission of a seeded file, through the log pipeline the host composes, leaves no seeded value in the console nor in the log file (issue #107, CA-1, second part): the file is
/// kept once, then fails at the swap and at a step of the sanitization, each failure carrying the seeded text in its message. The real host grants no domain yet, so the process test
/// of the same criterion stops where the host turns the file back; here the submission runs to the end.
/// </summary>
[Collection("console")]
[Trait("Category", "Database")]
public sealed class SubmissionLogSweepTests
{
    private const string Seeded = "ZQX-FAKE-PERSON";

    private static readonly OriginConditions Conditions = OriginConditions.Of([SubmissionWorld.Strictest, "zqx_media", SubmissionWorld.Loosest]);

    [DatabaseFact]
    public async Task SubmissionLoggedThroughTheHostPipelineCarriesNoSeededValue()
    {
        var (sender, quoted) = (LogMarker.Fresh(), LogMarker.Fresh());
        await using var world = await SubmissionWorld.CreateAsync(recognizer: new FakeRecognizer());
        var intake = SubmissionWorld.Intake(1_000_000, Conditions, world.Content, world.DataSource, recognizer: new FakeRecognizer());
        SubmissionIntake[] runs =
        [
            intake,
            intake with { Swap = new PseudonymSwap(new TextBoundaries(), (_, _) => throw new InvalidOperationException($"falha ao trocar {quoted}")) },
            intake with { Cleaner = SanitizingStep.FailingAt(1).Alone() },
        ];
        using var composed = new ComposedFile();
        var kinds = new List<SubmissionKind>();

        var file = await composed.TextWrittenByAsync(async services =>
        {
            var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger<SubmissionService>();
            foreach (var (run, at) in runs.Select((run, at) => (run, at)))
            {
                var material = SubmissionWorld.Messages((sender, $"{Seeded}-{at + 1} viu {quoted}-{at}"), ($"{sender}-b", $"e {Seeded}-{at + 1} saiu"));
                var outcome = await new SubmissionService(run, world.Batches, world.DataSource, logger).SubmitAsync(SubmissionWorld.Request(material), TestContext.Current.CancellationToken);
                kinds.Add(outcome.Kind);
            }
        });

        Assert.Equal(SubmissionKind.Done, kinds[0]);
        Assert.Contains("SubmissionService[352] ", file, StringComparison.Ordinal);
        Assert.Contains("SubmissionService[351] ", file, StringComparison.Ordinal);
        Assert.Empty(new[] { Seeded, sender, quoted }.SelectMany(seed => LogSweep.Leaks(new LogEvidence(seed, composed.ConsoleText, string.Empty, composed.Path, Since: null))));
    }
}
