using Core.Boundary.Contracts;
using Core.Boundary.Text;
using Core.Host.Supervision;
using Core.Ingestion.Contracts.Sanitizing;
using Core.Ingestion.Deciding;
using Core.Ingestion.Pseudonymizing;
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
        using var container = await StartedAsync(cancellationToken);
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

    /// <summary>What the service finds in the text covers only a piece of the address, and the swap takes the whole of it.</summary>
    [Fact]
    public async Task NothingStaysOfAnAddressTheRealServiceCuts()
    {
        const string raw = "zqx@beta.rc1-x deu erro no ensaio";
        var cancellationToken = TestContext.Current.CancellationToken;
        using var container = await StartedAsync(cancellationToken);

        var outcome = await container.GetRequiredService<IRecognizer>().RecognizeAsync(new AnalysisRequest(raw, "pt", "ZQX-REF-1683", ContractVersion.Current), cancellationToken);

        Assert.Null(outcome.Reason);
        var decided = outcome.Response!.Occurrences.Select(each => new DecidedOccurrence(each, DestinationPolicy.Of(each)));
        var clean = new Sanitizer(CompositionRoot.StepsOf(), new TextBoundaries()).Sanitize(raw, [.. decided]).Sanitized!;
        var mention = Assert.Single(clean.Pseudonyms);
        Assert.InRange(mention.Occurrence.End, 1, "zqx@beta.rc1-x".Length - 1);
        var request = new SwapRequest { Sanitized = clean.Text, Occurrences = [new ReferredOccurrence(mention, Referent.Group(1))] };
        var swapped = CompositionRoot.SwapOf().Swap(request, _ => false);
        Assert.Equal("zqx@beta.rc1-x", Assert.Single(swapped.Entries).Original);
        Assert.Equal($"{swapped.Entries[0].Marker.Text} deu erro no ensaio", swapped.Text);
    }

    /// <summary>What the service finds in the text is no proper name and covers only a piece of the address, and the removal takes the whole of it.</summary>
    [Fact]
    public async Task NothingStaysOfAnAddressTheRealServiceCutsAndThePolicyRemoves()
    {
        const string raw = "zqx@exemplo.invalid2-zqx deu erro no ensaio";
        var cancellationToken = TestContext.Current.CancellationToken;
        using var container = await StartedAsync(cancellationToken);

        var outcome = await container.GetRequiredService<IRecognizer>().RecognizeAsync(new AnalysisRequest(raw, "pt", "ZQX-REF-1687", ContractVersion.Current), cancellationToken);

        Assert.Null(outcome.Reason);
        var decided = Assert.Single(outcome.Response!.Occurrences.Select(each => new DecidedOccurrence(each, DestinationPolicy.Of(each))));
        Assert.Equal(Destination.Remove, decided.Destination);
        Assert.InRange(decided.Occurrence.End, 1, "zqx@exemplo.invalid2-zqx".Length - 1);
        var clean = new Sanitizer(CompositionRoot.StepsOf(), new TextBoundaries()).Sanitize(raw, [decided]).Sanitized!;
        Assert.Equal("[dado] deu erro no ensaio", clean.Text);
        Assert.Empty(clean.Pseudonyms);
    }

    public void Dispose() => harness.Dispose();

    private async Task<ServiceProvider> StartedAsync(CancellationToken cancellationToken)
    {
        var interpreter = LanguageServiceInterpreter.Available;
        Assert.SkipWhen(interpreter is null, "Real service rehearsal skipped: uv could not resolve the language-service environment.");
        var supervisor = harness.SupervisorFor(interpreter);
        Assert.Equal(StartOutcome.Started, await supervisor.StartAsync(SupervisionHarness.Timeout, cancellationToken));
        return RecognizerContainer.Of(RecognizerContainer.Loaded("--Recognizer:Kind=http").Values, supervisor, harness.Client);
    }
}
