using Core.Boundary.Contracts;
using Core.Host.Tests.Analysis;

namespace Core.Host.Tests.Submissions;

/// <summary>A recognizer that holds the submission in the middle, with its batch open, until the test lets it go; it then answers as the one that finds nothing.</summary>
internal sealed class WaitingRecognizer : IRecognizer
{
    private readonly AnsweringRecognizer answering = AnsweringRecognizer.Finding();
    private readonly TaskCompletionSource asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Ends when the submission is held.</summary>
    internal Task Asked => asked.Task;

    /// <summary>Lets the submission go on.</summary>
    internal void Release() => released.TrySetResult();

    public Task<RecognitionOutcome> RecognizeAsync(AnalysisRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException("The submission asks for the whole item.");

    public async Task<ItemRecognitionOutcome> RecognizeItemAsync(ItemAnalysisRequest request, CancellationToken cancellationToken)
    {
        _ = asked.TrySetResult();
        await released.Task.WaitAsync(cancellationToken);
        return await answering.RecognizeItemAsync(request, cancellationToken);
    }
}
