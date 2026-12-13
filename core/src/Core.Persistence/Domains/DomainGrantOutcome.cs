namespace Core.Persistence.Domains;

/// <summary>How an attempt to grant, renew or revoke a domain ended; every value but <see cref="Granted" />, <see cref="Renewed" /> and <see cref="Revoked" /> is a refusal that wrote nothing.</summary>
public enum DomainGrantOutcome
{
    /// <summary>The grant is written, valid until the end of the day given.</summary>
    Granted,

    /// <summary>The valid grant of the person in the domain is revoked.</summary>
    Revoked,

    /// <summary>The valid grant is revoked and a new one, with the same purpose, term and function, is written until the day given, both at the same instant.</summary>
    Renewed,

    /// <summary>The person is the one who acts: no one grants, renews or revokes their own access.</summary>
    ToSelf,

    /// <summary>No person has the name, or, to grant, the person is deactivated.</summary>
    PersonUnknown,

    /// <summary>The person holds the administration of the system or the audit, which hold no domain and get no grant.</summary>
    FunctionWithoutDomain,

    /// <summary>No domain has the name.</summary>
    DomainUnknown,

    /// <summary>The day given is already past, so the grant would be born expired.</summary>
    DayPast,

    /// <summary>The person already holds a valid grant in the domain; renewing is granting after it ends or is revoked.</summary>
    AlreadyGranted,

    /// <summary>The person holds no valid grant in the domain to revoke or to renew, or the grant is from before the purpose and has no terms to carry.</summary>
    NotGranted,

    /// <summary>
    /// The purpose is blank or longer than the table takes, the reference to the term is not in the shape of a protocol number, or the function is not one that works in a domain.
    /// </summary>
    TermsInvalid,

    /// <summary>The chain of custody refused the event, or kept meeting another writer at the same link, so neither the event nor the grant was written.</summary>
    ChainRefused,
}
