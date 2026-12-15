using Core.Persistence.Content.Sealing;
using Core.Persistence.Custody;
using Npgsql;

namespace Core.Persistence.Content.Reading;

/// <summary>
/// What a reading of a sealed value is told before anything is recorded, written once for every reader of protected content:
/// the loss of the key it is sealed under, which was declared, or a label the installation does not hold.
/// </summary>
internal static class SealedValueRefusal
{
    /// <summary>The refusal for the value, or none when it can be opened.</summary>
    internal static async Task<ContentReadResult?> OfAsync(
        NpgsqlDataSource dataSource, ProtectedContent protectedContent, byte[] envelope, ContentKey key, CancellationToken cancellationToken) =>
        Of(await DeclaredKeyLoss.ScopesAsync(dataSource, cancellationToken).ConfigureAwait(false), protectedContent, envelope, key);

    /// <summary>The refusal for the value, given the losses already read, for a reader of many values at once.</summary>
    internal static ContentReadResult? Of(IReadOnlySet<string> lost, ProtectedContent protectedContent, byte[] envelope, ContentKey key)
    {
        var carried = ProtectedContent.LabelsCarried(envelope, key);
        var scope = lost.Contains(KeyLossScope.MasterText) ? KeyLossScope.MasterText : carried.FirstOrDefault(lost.Contains);
        if (scope is not null)
        {
            return new ContentReadResult { Outcome = ContentReadOutcome.KeyLossDeclared, Label = scope };
        }

        var missing = carried.FirstOrDefault(label => !protectedContent.IsLoaded(label));
        return missing is null ? null : new ContentReadResult { Outcome = ContentReadOutcome.LabelMissing, Label = missing };
    }
}
