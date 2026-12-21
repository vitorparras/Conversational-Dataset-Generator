using Core.Boundary.Contracts;

namespace Core.Host.Tests.Browser.Fixtures;

/// <summary>A recognizer that finds a person in each text that has <see cref="Name"/>, and nothing in any other.</summary>
internal sealed class NamedPersonRecognizer : IRecognizer
{
    /// <summary>The synthetic word taken for the name of a person.</summary>
    public const string Name = "zqx-semeado-5731";

    public Task<RecognitionOutcome> RecognizeAsync(AnalysisRequest request, CancellationToken cancellationToken) => throw new NotSupportedException("The free text is asked for as an item.");

    public Task<ItemRecognitionOutcome> RecognizeItemAsync(ItemAnalysisRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(ItemRecognitionOutcome.Analyzed(new ItemAnalysisResponse(
            [
                .. request.Texts.Select((text, index) => (Start: text.Text.IndexOf(Name, StringComparison.Ordinal), Index: index)).Where(found => found.Start >= 0)
                    .Select(found => new GroupedOccurrence(found.Index, found.Start, found.Start + Name.Length, OccurrenceKinds.Person, "PROPN", "nsubj", found.Index)),
            ],
            [],
            "zqx-model-named")));
}
