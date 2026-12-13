using System.Globalization;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Platform.Sessions;
using Npgsql;

namespace Core.Host.Domains;

/// <summary>
/// The rules of the grants through the screen (#601): the curation of a domain grants, renews and revokes the access of another person to it, never its own (P2), up to the longest term
/// configured, and a revocation ends every session of the person (P4). The table keeps who granted and who revoked; the list reads the history of the domain and marks each grant.
/// </summary>
internal sealed class GrantDesk
{
    private readonly DomainGrantRegistry registry;
    private readonly PersonRegistry directory;
    private readonly SessionStore sessions;
    private readonly GrantLimits limits;
    private readonly TimeProvider clock;

    internal GrantDesk(NpgsqlDataSource source, SessionStore sessions, GrantLimits limits, TimeProvider clock)
    {
        registry = new DomainGrantRegistry(source);
        directory = new PersonRegistry(source);
        this.sessions = sessions;
        this.limits = limits;
        this.clock = clock;
    }

    /// <summary>The longest term, in days from today, which the form says.</summary>
    internal int MaximumDays => limits.MaximumDays;

    /// <summary>How many days before its end a grant in force is marked as ending soon.</summary>
    internal int NoticeLeadDays => limits.NoticeLeadDays;

    /// <summary>The last day a grant made today may reach.</summary>
    internal DateOnly LastDay => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(limits.MaximumDays);

    /// <summary>The desk of the root; none when no database was declared, and the screens then say it is the host that cannot.</summary>
    /// <param name="provider">The container of the host.</param>
    /// <param name="values">The configuration in force, judged at the start.</param>
    internal static GrantDesk Of(IServiceProvider provider, IReadOnlyDictionary<string, string> values) =>
        provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source
            ? CompositionRoot.GrantDeskOf(source, provider.GetRequiredService<SessionStore>(), GrantLimitsConfiguration.Of(values), provider.GetRequiredService<TimeProvider>())
            : null!;

    /// <summary>The grants of the domain to people other than the curator, those in force first, the one that ends first at the top, then the expired and the revoked.</summary>
    internal async Task<IReadOnlyList<GrantLine>> ListAsync(string domain, long curator, CancellationToken cancellationToken) =>
        (await registry.HistoryAsync(domain, curator, cancellationToken).ConfigureAwait(false)).Select(LineOf).ToList();

    /// <summary>The grant of the identifier given, if it is one of the list and in force; a renewal or a revocation asks for no other.</summary>
    internal async Task<GrantLine?> InForceAsync(string domain, long curator, long id, CancellationToken cancellationToken) =>
        (await ListAsync(domain, curator, cancellationToken).ConfigureAwait(false)).FirstOrDefault(line => line.Id == id && line.InForce);

    /// <summary>Grants as the form asks; returns the refusal, at its field when it has one, or none when the grant was written.</summary>
    internal async Task<GrantRefusal?> GrantAsync(long by, string domain, GrantRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (FieldRefusalOf(request) is { } refused)
        {
            return refused;
        }

        var terms = new DomainGrantTerms(DayOf(request.Until)!.Value, request.Purpose, request.Term, request.Function);
        return RefusalOf(GrantRefusal.Granting, await registry.GrantAsync(by, request.Grantee.Trim(), domain, terms, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Renews the grant given until the day typed: a new grant, and the one in force revoked, in one transaction.</summary>
    internal async Task<GrantRefusal?> RenewAsync(long by, string domain, GrantLine line, string until, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (UntilRefusalOf(GrantRefusal.Renewing, until) is { } refused)
        {
            return refused;
        }

        return RefusalOf(GrantRefusal.Renewing, await registry.RenewAsync(by, line.Grantee, domain, DayOf(until)!.Value, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Revokes the grant given and ends every session of the person; returns how many sessions ended, or none when nothing was revoked.</summary>
    internal async Task<int?> RevokeAsync(long by, string domain, GrantLine line, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (await registry.RevokeAsync(by, line.Id, line.Grantee, domain, cancellationToken).ConfigureAwait(false) != DomainGrantOutcome.Revoked)
        {
            return null;
        }

        return await directory.IdOfAsync(line.Grantee, cancellationToken).ConfigureAwait(false) is { } person ? sessions.CloseOf(person) : 0;
    }

    private static DateOnly? DayOf(string? typed) =>
        DateOnly.TryParseExact(typed, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    private static GrantRefusal? RefusalOf(string lead, DomainGrantOutcome outcome) => outcome switch
    {
        DomainGrantOutcome.Granted or DomainGrantOutcome.Renewed => null,
        DomainGrantOutcome.ToSelf => GrantRefusal.At(GrantRefusal.GranteeField, lead, "ninguém concede acesso a si."),
        DomainGrantOutcome.PersonUnknown => GrantRefusal.At(GrantRefusal.GranteeField, lead, "nenhuma pessoa ativa tem esse nome de uso."),
        DomainGrantOutcome.FunctionWithoutDomain => GrantRefusal.At(GrantRefusal.GranteeField, lead, "a função desta pessoa no cadastro não trabalha em domínio."),
        DomainGrantOutcome.AlreadyGranted => GrantRefusal.At(GrantRefusal.GranteeField, lead, "a pessoa já tem acesso vigente a este domínio; para mudar o fim, renove pela lista.", conflict: true),
        DomainGrantOutcome.DayPast => GrantRefusal.At(GrantRefusal.UntilField, lead, "o dia escolhido já passou."),
        DomainGrantOutcome.NotGranted => GrantRefusal.At(field: null, lead, "a concessão já não está vigente.", conflict: true),
        _ => GrantRefusal.At(field: null, lead, "a gravação não se completou. Tente de novo.", conflict: true),
    };

    private GrantLine LineOf(DomainGrantRecord record)
    {
        var now = clock.GetUtcNow();
        var situation = record switch
        {
            { RevokedAt: not null, Renewed: true } => GrantSituation.Renewed,
            { RevokedAt: not null } => GrantSituation.Revoked,
            _ when record.ExpiresAt <= now => GrantSituation.Expired,
            _ when record.ExpiresAt - now <= TimeSpan.FromDays(limits.NoticeLeadDays) => GrantSituation.EndsSoon,
            _ => GrantSituation.InForce,
        };
        var revokedOn = record.RevokedAt is { } revoked ? DateOnly.FromDateTime(revoked.UtcDateTime) : (DateOnly?)null;
        return new GrantLine(record.Id, record.Person, record.Function, GrantLine.LastDayOf(record.ExpiresAt), situation, revokedOn, record.Purpose, record.TermReference);
    }

    private GrantRefusal? FieldRefusalOf(GrantRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Grantee))
        {
            return GrantRefusal.At(GrantRefusal.GranteeField, GrantRefusal.Granting, "diga o nome de uso da pessoa.");
        }

        if (!PersonFunctions.HoldsADomain(request.Function))
        {
            return GrantRefusal.At(GrantRefusal.FunctionField, GrantRefusal.Granting, "escolha a função neste domínio.");
        }

        if (UntilRefusalOf(GrantRefusal.Granting, request.Until) is { } until)
        {
            return until;
        }

        if (!DomainGrantTerms.PurposeHolds(request.Purpose))
        {
            return GrantRefusal.At(GrantRefusal.PurposeField, GrantRefusal.Granting, "escreva a finalidade, em até 500 caracteres.");
        }

        return DomainGrantTerms.TermHolds(request.Term)
            ? null
            : GrantRefusal.At(GrantRefusal.TermField, GrantRefusal.Granting, "o termo leva letras, dígitos e . _ / -, até 64 caracteres.");
    }

    private GrantRefusal? UntilRefusalOf(string lead, string? typed) => DayOf(typed) switch
    {
        null => GrantRefusal.At(GrantRefusal.UntilField, lead, "escolha o último dia."),
        { } day when day > LastDay => GrantRefusal.At(GrantRefusal.UntilField, lead, $"o prazo vai no máximo até {GrantLine.Shown(LastDay)}."),
        _ => null,
    };
}
