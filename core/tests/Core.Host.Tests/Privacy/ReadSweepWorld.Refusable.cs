namespace Core.Host.Tests.Privacy;

/// <summary>The batches of the sweep whose sample can be refused, so that the confirmation of each refusal is a page the sweep reads.</summary>
internal sealed partial class ReadSweepWorld
{
    /// <summary>The open batches whose first item of the sample is withheld, in the first, and without the pseudonymized text, in the second.</summary>
    internal IReadOnlyList<long> Refusable { get; private set; } = [];

    /// <summary>A batch submitted and drawn, with the change given made to the first item of its sample.</summary>
    private async Task<long> RefusableAsync(string verb, string change)
    {
        var batch = await SubmittedAsync(Submissions, verb);
        await ReviewAsync(batch, 0, approve: false);
        await Submissions.Database.ExecuteAsSuperuserAsync(change, ("id", batch), ("place", 1));
        return batch;
    }
}
