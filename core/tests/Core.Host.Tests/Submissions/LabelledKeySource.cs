using Core.Platform.Keys;
using Core.Tests.Support.Custody;

namespace Core.Host.Tests.Submissions;

/// <summary>The synthetic key of the host tests with only the labels given.</summary>
internal sealed class LabelledKeySource(params string[] labels) : IMasterKeySource
{
    public string Origin => "zqx-test";

    public Task<MasterKeyReading> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(MasterKeyReading.FromBytes(
        SubmissionWorld.KeyBytes(), DerivationLabels.Of(labels), CustodyEpochs.Of(new Dictionary<int, byte[]> { [1] = CustodyFiles.SyntheticEpoch(1) }), Origin));
}
