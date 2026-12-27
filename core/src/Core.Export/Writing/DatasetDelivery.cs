namespace Core.Export.Writing;

/// <summary>What is of one delivery and not of the set.</summary>
/// <param name="Mark">The mark that tells who received it.</param>
/// <param name="ChainSequence">The place of the last event of the chain of custody.</param>
/// <param name="ChainDigest">The digest of that event.</param>
public sealed record DatasetDelivery(string Mark, long ChainSequence, string ChainDigest);
