namespace Core.Host.Submissions;

/// <summary>What writes the pseudonymized items of a submission: the swap and the writer, and the log that says where a swap failed.</summary>
/// <param name="Intake">Holds the swap and the writer.</param>
/// <param name="Logger">Says at which step and at which item the swap failed.</param>
internal sealed record SwapWriting(SubmissionIntake Intake, ILogger Logger)
{
    /// <summary>Says that the swap of the batch failed: the step, the position of the item it failed at and the type of the failure, never its message nor the text.</summary>
    /// <param name="batch">The batch.</param>
    /// <param name="step">The step of the swap that failed.</param>
    /// <param name="position">The position of the item it failed at; null when it is not known.</param>
    /// <param name="failure">The failure, of which only the type is written.</param>
    internal void Failed(long batch, string step, int? position, Exception failure) => Logger.SwapFailed(batch, new SwapFailure(step, position, failure.GetType().Name));
}
