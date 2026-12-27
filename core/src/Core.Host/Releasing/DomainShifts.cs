using Core.Export;
using Core.Persistence.Content;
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

    internal async Task<ShiftStanding> OfAsync(int domainId, CancellationToken cancellationToken)
    {
        using var reading = await key.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (reading.Failure is not null)
        {
            return ShiftStanding.Unread;
        }

        var content = CompositionRoot.ContentOf(reading, await RegisteredLabels.ReadAsync(source, cancellationToken).ConfigureAwait(false));
        return ReleaseStanding.Of(await CompositionRoot.ShiftsOf(source, content).ReadAsync(ContentActor.Of(SystemWork.Assignment), domainId, cancellationToken).ConfigureAwait(false));
    }
}
