using Core.Export;
using Core.Persistence.Content;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Domains;
using Core.Platform.Keys;
using Npgsql;

namespace Core.Host.Releasing;

/// <summary>Says how the shift of the dates of a domain stands for the export, which only reads it. The master key is read for each question and let go at its end.</summary>
internal sealed class DomainShifts
{
    private readonly NpgsqlDataSource source;
    private readonly IMasterKeySource key;

    internal DomainShifts(NpgsqlDataSource source, IMasterKeySource key)
    {
        this.source = source;
        this.key = key;
    }

    internal Task<ShiftStanding> OfAsync(int domainId, CancellationToken cancellationToken) =>
        WithAsync(domainId, (standing, _, _) => Task.FromResult(standing), cancellationToken);

    /// <summary>Does the work with how the shift stands, its days and what opens the texts; the last two are none without the key, and the days none without a shift that opens.</summary>
    internal async Task<T> WithAsync<T>(int domainId, Func<ShiftStanding, int?, ProtectedContent?, Task<T>> work, CancellationToken cancellationToken)
    {
        using var reading = await key.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (reading.Failure is not null)
        {
            return await work(ShiftStanding.Unread, null, null).ConfigureAwait(false);
        }

        var content = CompositionRoot.ContentOf(reading, await RegisteredLabels.ReadAsync(source, cancellationToken).ConfigureAwait(false));
        var kept = await CompositionRoot.ShiftsOf(source, content).ReadAsync(ContentActor.Of(SystemWork.Assignment), domainId, cancellationToken).ConfigureAwait(false);
        return await work(ReleaseStanding.Of(kept), kept?.Shift?.Days, content).ConfigureAwait(false);
    }
}
