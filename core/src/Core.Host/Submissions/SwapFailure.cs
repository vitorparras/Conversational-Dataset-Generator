namespace Core.Host.Submissions;

/// <summary>Where a swap failed, in place of its message and of the text: the step, the position of the item it failed at and the type of the failure.</summary>
/// <param name="Step">The step of the swap that failed.</param>
/// <param name="Position">The position of the item it failed at, null when it is not known; no item of its group was written.</param>
/// <param name="Reason">The type of the failure, which quotes nothing from the text.</param>
internal sealed record SwapFailure(string Step, int? Position, string Reason);
