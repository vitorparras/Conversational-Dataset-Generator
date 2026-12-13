using System.Globalization;
using Core.Host.Operators;
using Core.Persistence.Custody;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace Core.Host.Tests.Operators;

/// <summary>
/// The links the host composes take what the installation declares: a link lasts the lifetime of the configuration and no more, and the password defined by it is derived with the work
/// factor of the configuration.
/// </summary>
[Trait("Category", "Database")]
public sealed class ResetPartsTests
{
    private const int Factor = 3;
    private const string Chosen = "zqx a password only the person knows";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task LinkLastsTheLifetimeDeclaredAndThePasswordTakesTheFactorDeclared()
    {
        await using var database = await ScratchDatabase.MigratedAsync();
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        await using var host = new ServiceCollection().AddSingleton(source).BuildServiceProvider();
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow.AddMinutes(-11));
        await using var provider = ResetParts.Add(
                new ServiceCollection().AddSingleton(host).AddSingleton<TimeProvider>(clock).AddSingleton(new PasswordDerivation(Factor)).AddLogging(),
                new Dictionary<string, string> { [PasswordConfiguration.ResetLinkLifetimePath] = "00:10:00" })
            .BuildServiceProvider();
        var links = provider.GetRequiredService<PasswordResetLinks>();
        var (older, newer) = (await NewPersonAsync(source), await NewPersonAsync(source));

        var past = await IssueAsync(links, older);
        clock.Advance(TimeSpan.FromMinutes(11));
        var current = await IssueAsync(links, newer);

        Assert.False(await links.CountsAsync(past, Token));
        Assert.Equal(PersonOutcome.Done, (await links.DefineAsync(current, Chosen, Token)).Outcome);
        Assert.Equal(
            [Factor.ToString(CultureInfo.InvariantCulture)],
            await database.FirstColumnAsOwnerAsync($"SELECT work_factor::text FROM public.person_credential WHERE person_id = {newer}"));
    }

    private static async Task<long> NewPersonAsync(NpgsqlDataSource source)
    {
        var made = await new PersonRegistry(source).CreateAsync(new NewPerson($"zqx-pessoa-{Guid.NewGuid():N}", PersonFunctions.Audit), CustodyAuthor.System, Token);
        Assert.Equal(PersonOutcome.Done, made.Outcome);
        return made.PersonId!.Value;
    }

    private static async Task<string> IssueAsync(PasswordResetLinks links, long person)
    {
        var issued = await links.IssueAsync(new LinkRequest(person, person, SessionsEnded: 0, LinkVia.Manual), Token);
        Assert.Equal(PersonOutcome.Done, issued.Result.Outcome);
        return issued.Code!;
    }
}
