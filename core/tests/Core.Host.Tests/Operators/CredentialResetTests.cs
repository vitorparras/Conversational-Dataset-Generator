using System.Net.Mail;
using Core.Host.Operators;
using Core.Persistence.Custody;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Sessions;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Core.Host.Tests.Operators;

/// <summary>
/// The reset of a password by whoever administers (issues 110 and 600, decision 0035): the password in force stops, every session of the person ends and the person is told how many,
/// and the link goes by e-mail, never back to the screen, or by hand when no e-mail can go or the sending fails, with the log carrying the type of the failure alone. Whoever resets never
/// chooses nor sees the password the person defines.
/// </summary>
[Trait("Category", "Database")]
public sealed class CredentialResetTests
{
    private const string Page = "https://zqx-nucleo.example.test/senha/definir?codigo=";
    private const string Address = "zqx-pessoa@example.test";
    private const string Old = "the old secret, long enough";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ResetEndsEverySessionOfThePerson()
    {
        await using var world = await World.OpenAsync(Server());
        var (author, subject) = (await world.NewPersonAsync(), await world.NewPersonAsync());
        var kept = new[] { world.Sessions.Open(subject), world.Sessions.Open(subject) };

        var reset = await world.ResetAsync(author, subject);

        Assert.Equal((PersonOutcome.Done, 2), (reset.Result.Outcome, reset.SessionsEnded));
        Assert.All(kept, identifier => Assert.Null(world.Sessions.Resolve(identifier)));
        Assert.NotEqual(PasswordOutcome.Accepted, await world.Credentials.VerifyAsync(subject, Old, Token));
        var notice = Assert.Single(await world.Notices.UnreadAsync(subject, Token));
        Assert.Equal((NoticeCode.PasswordReset, 2), (notice.Code, notice.SessionsEnded));
    }

    [DatabaseFact]
    public async Task TheServiceRefusesTheResetOfTheOwnPasswordAndChangesNothing()
    {
        await using var world = await World.OpenAsync(Server());
        var person = await world.NewPersonAsync();
        var kept = world.Sessions.Open(person);

        _ = await Assert.ThrowsAsync<ArgumentException>(() => world.Reset.ResetAsync(person, person, 0, Token));

        Assert.NotNull(world.Sessions.Resolve(kept));
        Assert.Equal(PasswordOutcome.Accepted, await world.Credentials.VerifyAsync(person, Old, Token));
        Assert.Equal((0L, 0), (await world.Reset.IssuedOfAsync(person, Token), (await world.Notices.UnreadAsync(person, Token)).Count));
    }

    [DatabaseFact]
    public async Task TwoResetsAtOnceFromOnePageResetOnceAndTellOfTheSessionOnce()
    {
        await using var world = await World.OpenAsync(Server());
        var (author, subject) = (await world.NewPersonAsync(), await world.NewPersonAsync());
        _ = world.Sessions.Open(subject);

        var results = await Task.WhenAll(world.Reset.ResetAsync(author, subject, 0, Token), world.Reset.ResetAsync(author, subject, 0, Token));

        var notices = await world.Notices.UnreadAsync(subject, Token);
        Assert.Equal(PersonOutcome.Done, Assert.Single(results, result => result is not null)!.Result.Outcome);
        Assert.Equal((1, 1), (notices.Count, notices.Sum(notice => notice.SessionsEnded)));
    }

    [DatabaseFact]
    public async Task AResetAskedFromAPageShownBeforeAnotherResetDoesNothing()
    {
        await using var world = await World.OpenAsync(Server());
        var (author, subject) = (await world.NewPersonAsync(), await world.NewPersonAsync());
        var seen = await world.Reset.IssuedOfAsync(subject, Token);
        _ = await world.Reset.ResetAsync(author, subject, seen, Token);
        var opened = world.Sessions.Open(subject);

        var again = await world.Reset.ResetAsync(author, subject, seen, Token);

        Assert.Null(again);
        Assert.Equal(seen + 1, await world.Reset.IssuedOfAsync(subject, Token));
        Assert.NotNull(world.Sessions.Resolve(opened));
        Assert.Single(await world.Notices.UnreadAsync(subject, Token));
    }

    [DatabaseFact]
    public async Task AResetOfAPersonWithNoSessionIsToldWithZero()
    {
        await using var world = await World.OpenAsync(Server());
        var (author, subject) = (await world.NewPersonAsync(), await world.NewPersonAsync());

        _ = await world.ResetAsync(author, subject);

        Assert.Equal(0, Assert.Single(await world.Notices.UnreadAsync(subject, Token)).SessionsEnded);
    }

    [DatabaseFact]
    public async Task AResetOfAPersonNobodyRegisteredEndsNoSessionAndGivesNoLink()
    {
        await using var world = await World.OpenAsync(Server());
        var author = await world.NewPersonAsync();
        var session = world.Sessions.Open(987_654);

        var reset = await world.ResetAsync(author, 987_654);

        Assert.Equal((PersonOutcome.NotFound, null), (reset.Result.Outcome, reset.Link));
        Assert.Equal(987_654, world.Sessions.Resolve(session));
        Assert.Empty(world.Sent);
    }

    [DatabaseFact]
    public async Task ANoticeThatCannotBeWrittenLeavesThePasswordAndTheSessionsAsTheyWere()
    {
        await using var world = await World.OpenAsync(Server());
        var (author, subject) = (await world.NewPersonAsync(), await world.NewPersonAsync());
        var session = world.Sessions.Open(subject);
        await world.RefuseNoticesAsync();

        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => world.ResetAsync(author, subject));

        Assert.Equal(PasswordOutcome.Accepted, await world.Credentials.VerifyAsync(subject, Old, Token));
        Assert.Equal(subject, world.Sessions.Resolve(session));
        Assert.Empty(world.Sent);
    }

    [DatabaseFact]
    public async Task LinkGoesByMailAndTheScreenDoesNotShowIt()
    {
        await using var world = await World.OpenAsync(Server());
        var (author, subject) = (await world.NewPersonAsync(), await world.NewPersonAsync(Address));

        var reset = await world.ResetAsync(author, subject);

        Assert.Equal((ResetChannel.Mailed, null), (reset.Channel, reset.Link));
        var (from, to, subjectLine, body) = Assert.Single(world.Sent);
        Assert.Equal(("zqx@example.test", Address, ResetMail.Subject), (from, to, subjectLine));
        Assert.True(await world.Links.CountsAsync(CodeIn(body), Token));
        Assert.Equal(["sessions/0/via/email"], await world.IssuedReferencesAsync());
    }

    [DatabaseFact]
    public async Task WithoutMailTheLinkIsHandedOverAndNothingIsSent()
    {
        await using var noServer = await World.OpenAsync(server: null);
        await using var overTls = await World.OpenAsync(Server() with { Transport = MailTransport.Tls });
        await using var noAddress = await World.OpenAsync(Server());

        foreach (var world in new[] { noServer, overTls, noAddress })
        {
            var (author, subject) = (await world.NewPersonAsync(), await world.NewPersonAsync(world == noAddress ? null : Address));

            var reset = await world.ResetAsync(author, subject);

            Assert.Equal(ResetChannel.ByHand, reset.Channel);
            Assert.True(await world.Links.CountsAsync(CodeIn(reset.Link!), Token));
            Assert.Empty(world.Sent);
            Assert.Equal(["sessions/0/via/manual"], await world.IssuedReferencesAsync());
        }

        Assert.False(noServer.Reset.Mails);
        Assert.False(overTls.Reset.Mails);
    }

    [DatabaseFact]
    public async Task FailedSendingOffersManualDeliveryAndLogsNoAddressNorLink()
    {
        await using var world = await World.OpenAsync(Server(), failing: true);
        var (author, subject) = (await world.NewPersonAsync(), await world.NewPersonAsync(Address));

        var reset = await world.ResetAsync(author, subject);

        Assert.Equal(ResetChannel.ByHandAfterMailFailed, reset.Channel);
        var code = CodeIn(reset.Link!);
        Assert.True(await world.Links.CountsAsync(code, Token));
        var line = Assert.Single(world.Log.Lines);
        Assert.Equal(
            "Warning: O link de reposição de senha não foi enviado por e-mail, falha SmtpException; a tela da reposição o mostrou para a entrega em mão", line);
        Assert.DoesNotContain(Address, line, StringComparison.Ordinal);
        Assert.DoesNotContain(code, line, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task AdministratorNeverSeesThePasswordDefined()
    {
        await using var world = await World.OpenAsync(server: null);
        var (author, subject) = (await world.NewPersonAsync(), await world.NewPersonAsync());
        const string Chosen = "zqx a password only the person knows";

        var reset = await world.ResetAsync(author, subject);
        var defined = await world.Links.DefineAsync(CodeIn(reset.Link!), Chosen, Token);

        Assert.Equal(PersonOutcome.Done, defined.Outcome);
        Assert.All(await world.PasswordTracesAsync(), row => Assert.DoesNotContain(Chosen, row, StringComparison.Ordinal));
        Assert.Equal(PasswordOutcome.Accepted, await world.Credentials.VerifyAsync(subject, Chosen, Token));
        Assert.False(await world.Credentials.PasswordExpiredAsync(subject, Token));
    }

    private static MailServer Server() => new("zqx-smtp.example.test", 587, "zqx@example.test", MailTransport.StartTls, User: null);

    private static string CodeIn(string text)
    {
        var start = text.IndexOf(Page, StringComparison.Ordinal);
        Assert.True(start >= 0, "The text carries no link.");
        return text.Substring(start + Page.Length, 43);
    }

    private sealed class World : IAsyncDisposable
    {
        private readonly ScratchDatabase database;
        private readonly NpgsqlDataSource source;
        private readonly LoggerFactory loggers;

        internal World(ScratchDatabase database, NpgsqlDataSource source, MailServer? server, bool failing)
        {
            this.database = database;
            this.source = source;
            loggers = new LoggerFactory([Log]);
            Sessions = new SessionStore(new SessionLifetimes(TimeSpan.FromMinutes(30), TimeSpan.FromHours(8)), TimeProvider.System);
            Credentials = new PersonCredentials(source, new PasswordDerivation(1));
            Notices = new PersonNotices(source);
            Links = new PasswordResetLinks(source, new PasswordDerivation(1), TimeSpan.FromHours(1), TimeProvider.System);
            var mail = new ResetMail(server, (message, _) => failing ? Task.FromException(new SmtpException($"ZQX-FALHA {Address}")) : Record(message), loggers);
            Reset = new CredentialReset(Links, new PersonEmails(source), Sessions, mail, Page);
        }

        internal RecordedLog Log { get; } = new();

        internal List<(string From, string To, string Subject, string Body)> Sent { get; } = [];

        internal SessionStore Sessions { get; }

        internal PersonCredentials Credentials { get; }

        internal PersonNotices Notices { get; }

        internal PasswordResetLinks Links { get; }

        internal CredentialReset Reset { get; }

        /// <summary>A reset asked from a page shown just now, which no other reset came after.</summary>
        internal async Task<LinkReset> ResetAsync(long author, long subject) => Assert.IsType<LinkReset>(await Reset.ResetAsync(author, subject, await Reset.IssuedOfAsync(subject, Token), Token));

        internal static async Task<World> OpenAsync(MailServer? server, bool failing = false)
        {
            var database = await ScratchDatabase.MigratedAsync();
            return new World(database, NpgsqlDataSource.Create(database.AppConnectionString), server, failing);
        }

        /// <summary>An active person of the administration, with a password of their own and the address given, if any.</summary>
        internal async Task<long> NewPersonAsync(string? address = null)
        {
            var made = await new PersonRegistry(source).CreateAsync(new NewPerson($"zqx-pessoa-{Guid.NewGuid():N}", PersonFunctions.Administration), CustodyAuthor.System, Token);
            Assert.Equal(PersonOutcome.Done, made.Outcome);
            var id = made.PersonId!.Value;
            await new PersonEmails(source).SetAsync(id, address, Token);
            Assert.Equal(PersonOutcome.Done, (await Credentials.SetPasswordAsync(id, Old, CustodyAuthor.Person(id), Token)).Outcome);
            return id;
        }

        /// <summary>The references of the issues of links in the chain, which carry the sessions and the channel and nothing of the link.</summary>
        internal Task<IReadOnlyList<string>> IssuedReferencesAsync() =>
            database.FirstColumnAsOwnerAsync("SELECT reference FROM public.custody_event WHERE step = 'password_reset_issued' ORDER BY sequence");

        /// <summary>Every row an administration screen reads about a person: the credential, the notices and the events of the chain.</summary>
        internal Task<IReadOnlyList<string>> PasswordTracesAsync() =>
            database.FirstColumnAsOwnerAsync(
                "SELECT row_to_json(c)::text FROM public.person_credential c UNION ALL SELECT row_to_json(n)::text FROM public.person_notice n "
                + "UNION ALL SELECT row_to_json(e)::text FROM public.custody_event e");

        /// <summary>From here on the database refuses every notice, whatever it says.</summary>
        internal Task RefuseNoticesAsync() =>
            database.RunAsOwnerAsync("ALTER TABLE public.person_notice ADD CONSTRAINT no_notice_accepted CHECK (false) NOT VALID");

        public async ValueTask DisposeAsync()
        {
            loggers.Dispose();
            Log.Dispose();
            await source.DisposeAsync();
            await database.DisposeAsync();
        }

        private Task Record(MailMessage message)
        {
            Sent.Add((message.From!.Address, Assert.Single(message.To).Address, message.Subject, message.Body));
            return Task.CompletedTask;
        }
    }
}
