using Core.Persistence.People;
using Core.Platform.Sessions;

namespace Core.Host.Operators;

/// <summary>
/// The reset of the password of a person by whoever administers: the password in force stops, a link of one use is issued, the sessions of the person end and the link goes by e-mail
/// when a server and an address exist, or else back to the screen, to be handed over. Whoever resets never chooses nor sees the password, and the link is never kept nor written.
/// </summary>
internal sealed class CredentialReset
{
    // Static, so it lives with the process and is never disposed: the host has one store of sessions.
    private static readonly SemaphoreSlim Resetting = new(1, 1);

    private readonly PasswordResetLinks links;
    private readonly PersonEmails emails;
    private readonly SessionStore sessions;
    private readonly ResetMail mail;
    private readonly string page;

    /// <summary>The reset over its parts; the page is the address of the definition up to the code, which every link ends with.</summary>
    internal CredentialReset(PasswordResetLinks links, PersonEmails emails, SessionStore sessions, ResetMail mail, string page)
    {
        this.links = links;
        this.emails = emails;
        this.sessions = sessions;
        this.mail = mail;
        this.page = page;
    }

    /// <summary>Whether a reset can send its link by e-mail at all.</summary>
    internal bool Mails => mail.Ready;

    /// <summary>
    /// Resets the password of the subject by the author.
    /// </summary>
    internal async Task<LinkReset> ResetAsync(long author, long subject, CancellationToken cancellationToken)
    {
        var address = mail.Ready ? await emails.AddressOfAsync(subject, cancellationToken).ConfigureAwait(false) : null;
        var (issued, ended) = await IssueAsync(new LinkRequest(subject, author, SessionsEnded: 0, address is null ? LinkVia.Manual : LinkVia.Email), cancellationToken).ConfigureAwait(false);
        if (issued.Code is not { } code)
        {
            return new LinkReset(issued.Result, 0, ResetChannel.ByHand, null);
        }

        var link = page + code;
        if (address is null)
        {
            return new LinkReset(issued.Result, ended, ResetChannel.ByHand, link);
        }

        return await mail.SendAsync(address, link, cancellationToken).ConfigureAwait(false)
            ? new LinkReset(issued.Result, ended, ResetChannel.Mailed, null)
            : new LinkReset(issued.Result, ended, ResetChannel.ByHandAfterMailFailed, link);
    }

    /// <summary>Issues the link telling the person how many sessions were open, and only once it is written ends those sessions.</summary>
    private async Task<(IssuedLink Issued, int Ended)> IssueAsync(LinkRequest request, CancellationToken cancellationToken)
    {
        // One at a time, so that the sessions counted are the ones ended and no two notices tell of the same session.
        await Resetting.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var open = sessions.ListOf(request.PersonId, currentIdentifier: null).Count;

            // Not cancelled once begun: a write applied must end the sessions, whatever the caller does meanwhile.
            var issued = await links.IssueAsync(request with { SessionsEnded = open }, CancellationToken.None).ConfigureAwait(false);
            if (issued.Result.Outcome == PersonOutcome.Done)
            {
                _ = sessions.CloseOf(request.PersonId);
            }

            return (issued, open);
        }
        finally
        {
            _ = Resetting.Release();
        }
    }
}
