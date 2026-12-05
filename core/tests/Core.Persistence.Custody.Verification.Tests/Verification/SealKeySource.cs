using Core.Platform.Keys;

namespace Core.Persistence.Tests.Verification;

/// <summary>A source whose master key is the byte given repeated, so that two sources of different bytes share no key; with no byte there is no key.</summary>
internal sealed class SealKeySource(byte? filling) : IMasterKeySource
{
    public string Origin => "fonte de teste";

    public Task<MasterKeyReading> ReadAsync(CancellationToken cancellationToken) =>
        Task.FromResult(filling is { } value
            ? MasterKeyReading.FromBytes([.. Enumerable.Repeat(value, MasterKey.Length)], DerivationLabels.None)
            : MasterKeyReading.Absent("chave de teste"));
}
