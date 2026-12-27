using System.Text.Json;
using Core.Boundary.Contracts;
using Core.Host.Endpoints;
using Core.Host.Tests.Privacy;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace Core.Host.Tests.Annotating;

/// <summary>
/// How many synthetic texts the check stops, by kind of text, over the answers of the model kept in core/tests/fixtures/free-text. The tests of the language service hold those answers
/// against the installed model, so that no service runs here.
/// </summary>
public sealed class FreeTextCheckMeasureTests
{
    private const string Field = "zqx-campo";

    private static readonly Lazy<IReadOnlyList<MeasuredText>> Measured = new(Read);

    [Theory]
    [InlineData("acronym", 8, 12)]
    [InlineData("slang", 10, 12)]
    [InlineData("code", 6, 12)]
    [InlineData("capitalized name", 23, 24)]
    [InlineData("lowercase name", 19, 24)]
    public async Task CheckStopsTheMeasuredCountOfEachKindOfText(string kind, int stopped, int total)
    {
        var stops = await Task.WhenAll(Measured.Value.Where(text => text.Kind == kind).Select(StopsAsync));

        Assert.Equal((stopped, total), (stops.Count(stop => stop), stops.Length));
    }

    [Fact]
    public async Task CheckStopsTwentyFourTextsWithNoNameAndMissesSixNames()
    {
        var stops = await Task.WhenAll(Measured.Value.Select(async text => (Named: text.Kind.EndsWith("name", StringComparison.Ordinal), Stopped: await StopsAsync(text))));

        Assert.Equal((24, 6), (stops.Count(text => text is { Named: false, Stopped: true }), stops.Count(text => text is { Named: true, Stopped: false })));
    }

    [Theory]
    [InlineData("zqx nav 7", true)]
    [InlineData("texto zqx nav", false)]
    public async Task CodeIsStoppedAndNameInLowercasePasses(string written, bool stopped)
    {
        var text = Assert.Single(Measured.Value, text => text.Text == written);

        Assert.Equal(stopped, await StopsAsync(text));
    }

    private static async Task<bool> StopsAsync(MeasuredText text)
    {
        var recognizer = new MeasuredRecognizer(text);
        var form = new FormCollection(new Dictionary<string, StringValues>(StringComparer.Ordinal) { [Field] = text.Text });

        var found = await new FreeTextCheck(() => recognizer, CompositionRoot.FormsOf()).OfAsync(form, [Field], TestContext.Current.CancellationToken);

        Assert.NotNull(found);
        return !found.Allows;
    }

    private static IReadOnlyList<MeasuredText> Read()
    {
        var file = Path.Combine(RepositoryFiles.Root(), "core", "tests", "fixtures", "free-text", "measured-names.json");
        return JsonSerializer.Deserialize<MeasuredFile>(File.ReadAllText(file), JsonSerializerOptions.Web)?.Texts ?? throw new InvalidOperationException($"{file} has no texts.");
    }

    private sealed record MeasuredFile(IReadOnlyList<MeasuredText> Texts);

    private sealed record MeasuredText(string Kind, string Text, IReadOnlyList<string> Found, string Sentence, IReadOnlyList<string> FoundInSentence);

    /// <summary>Gives the answers kept for a text and for its sentence, and fails on any other, which nobody measured.</summary>
    private sealed class MeasuredRecognizer(MeasuredText measured) : IRecognizer
    {
        public Task<RecognitionOutcome> RecognizeAsync(AnalysisRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ItemRecognitionOutcome> RecognizeItemAsync(ItemAnalysisRequest request, CancellationToken cancellationToken)
        {
            Assert.Equal([measured.Text, measured.Sentence], request.Texts.Select(text => text.Text));
            GroupedOccurrence[] found = [.. new[] { measured.Found, measured.FoundInSentence }
                .SelectMany((kinds, index) => kinds.Select(kind => new GroupedOccurrence(index, 0, 1, kind, "PROPN", "nsubj", 0)))];
            return Task.FromResult(ItemRecognitionOutcome.Analyzed(new ItemAnalysisResponse(found, [], ModelVersion: null)));
        }
    }
}
