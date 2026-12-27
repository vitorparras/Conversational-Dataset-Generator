using Core.Boundary.Contracts;
using Core.Boundary.Text;
using Core.Host.Supervision;
using Core.Ingestion.Contracts.Sanitizing;
using Core.Ingestion.Deciding;
using Core.Ingestion.Sanitizing;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Host.Tests.Supervision;

/// <summary>
/// The synthetic set against the real language service: what it finds in each text is what the case declares, and the output is the one written. Skipped with the reason where uv cannot resolve
/// the environment of the service, and never where the service does not start.
/// </summary>
[Trait("Category", "RealService")]
public sealed class RealServiceSanitizationCasesTests : IDisposable
{
    private readonly SupervisionHarness harness = new();

    [Fact]
    public async Task EveryCaseGivesItsOutputWithTheRealService()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var interpreter = LanguageServiceInterpreter.Available;
        Assert.SkipWhen(interpreter is null, "Real service rehearsal skipped: uv could not resolve the language-service environment.");
        var supervisor = harness.SupervisorFor(interpreter);
        Assert.Equal(StartOutcome.Started, await supervisor.StartAsync(SupervisionHarness.Timeout, cancellationToken));
        using var container = RecognizerContainer.Of(RecognizerContainer.Loaded("--Recognizer:Kind=http").Values, supervisor, harness.Client);
        var recognizer = container.GetRequiredService<IRecognizer>();
        var sanitizer = new Sanitizer(CompositionRoot.StepsOf(), new TextBoundaries());

        foreach (var one in SanitizationCases.All)
        {
            var outcome = await recognizer.RecognizeAsync(new AnalysisRequest(one.Raw, "pt", "ZQX-REF-0170", ContractVersion.Current), cancellationToken);

            Assert.Null(outcome.Reason);
            var found = outcome.Response!.Occurrences;
            Assert.Equal(one.Occurrences, found.Select(each => new CaseOccurrence(each.Start, each.End, each.Kind, each.PartOfSpeech, each.SyntacticRole)));
            Assert.Equal(one.Sanitized, sanitizer.Sanitize(one.Raw, [.. found.Select(each => new DecidedOccurrence(each, DestinationPolicy.Of(each)))]).Sanitized?.Text);
        }
    }

    public void Dispose() => harness.Dispose();
}
