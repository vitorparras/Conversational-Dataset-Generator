using Core.Persistence.Custody;
using Core.Persistence.People;
using Core.Platform.Sessions;

namespace Core.Host.Operators;

/// <summary>
/// What the people of the registry may do through the routes of a session: make a person with a password, deactivate one and set a password again. Whoever acts is the person of the session,
/// and only a person who holds the administration function acts; the function is read from the registry at each request, so that a person deactivated meanwhile no longer does.
/// </summary>
internal sealed class OperatorAdministration
{
    private const string BlankSecret = "A senha não pode ser vazia.";

    // Static, so it lives with the process and is never disposed: the host has one administration over one store of sessions.
    private static readonly SemaphoreSlim Resetting = new(1, 1);

    private readonly SessionStore sessions;

    /// <summary>The administration works over the registry and the store of passwords the entry also reads, ends sessions in the store given and lists the notices given.</summary>
    internal OperatorAdministration(PersonRegistry registry, PersonCredentials credentials, SessionStore sessions, PersonNotices notices)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(credentials);
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(notices);
        Registry = registry;
        Credentials = credentials;
        this.sessions = sessions;
        Notices = notices;
    }

    /// <summary>The registry the entry also reads.</summary>
    internal PersonRegistry Registry { get; }

    /// <summary>The store of passwords the entry also reads.</summary>
    internal PersonCredentials Credentials { get; }

    /// <summary>The notices of the people, which the screens list and mark as read.</summary>
    internal PersonNotices Notices { get; }

    /// <summary>Whether the person is active and holds the administration function.</summary>
    internal async Task<bool> IsAdministratorAsync(long subject, CancellationToken cancellationToken) =>
        await Registry.ActiveFunctionOfAsync(subject, cancellationToken).ConfigureAwait(false) == PersonFunctions.Administration;

    /// <summary>
    /// Registers a person as the route and the screen do: a blank first password is refused as an invalid password before anything is asked of the registry; otherwise the person is made
    /// and the password set, both by the author. The answer of the password is null when the person was not made. Nothing here keeps or answers back the password.
    /// </summary>
    internal Task<(PersonResult Made, PersonResult? Password)> RegisterAsync(long author, NewPerson fresh, string password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fresh);
        ArgumentNullException.ThrowIfNull(password);
        return password.Length == 0
            ? Task.FromResult<(PersonResult Made, PersonResult? Password)>((new PersonResult { Outcome = PersonOutcome.PasswordInvalid, Refusal = BlankSecret }, null))
            : CreateAsync(author, fresh, password, cancellationToken);
    }

    /// <summary>One page of the people the filter leaves, by name, with the total; it reads the name, the function and the state, nothing of any material.</summary>
    internal Task<PersonPage> ListAsync(PersonFilter filter, int page, CancellationToken cancellationToken) => Registry.ListAsync(filter, page, cancellationToken);

    /// <summary>Makes the person and then sets the password, both by the author; the answer of the password is the one returned when the person was made.</summary>
    private async Task<(PersonResult Made, PersonResult? Password)> CreateAsync(long author, NewPerson fresh, string password, CancellationToken cancellationToken)
    {
        var by = CustodyAuthor.Person(author);
        var made = await Registry.CreateAsync(fresh, by, cancellationToken).ConfigureAwait(false);
        return made.Outcome != PersonOutcome.Done
            ? (made, null)
            : (made, await Credentials.SetPasswordAsync(made.PersonId!.Value, password, by, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Deactivates the person, never the last administrator, and ends the sessions they had open.</summary>
    internal async Task<PersonResult> DeactivateAsync(long author, long subject, CancellationToken cancellationToken)
    {
        var result = await Registry.DeactivateKeepingAdministrationAsync(subject, CustodyAuthor.Person(author), cancellationToken).ConfigureAwait(false);
        if (result.Outcome == PersonOutcome.Done)
        {
            _ = sessions.CloseOf(subject);
        }

        return result;
    }

    /// <summary>Sets the password of the person again by the author, telling them how many sessions were open unless they set their own, and only once it is written ends those sessions.</summary>
    internal async Task<PersonResult> SetPasswordAsync(long author, long subject, string password, CancellationToken cancellationToken)
    {
        var by = CustodyAuthor.Person(author);

        // One at a time, so that the sessions counted are the ones ended and no two notices tell of the same session.
        await Resetting.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Not cancelled once begun: a write applied must end the sessions, whatever the caller does meanwhile.
            var result = author == subject
                ? await Credentials.SetPasswordAsync(subject, password, by, CancellationToken.None).ConfigureAwait(false)
                : await Credentials.ResetPasswordAsync(subject, password, new PasswordReset(by, sessions.ListOf(subject, currentIdentifier: null).Count), CancellationToken.None)
                    .ConfigureAwait(false);
            if (result.Outcome == PersonOutcome.Done)
            {
                _ = sessions.CloseOf(subject);
            }

            return result;
        }
        finally
        {
            _ = Resetting.Release();
        }
    }
}
