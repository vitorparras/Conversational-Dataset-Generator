using System.Globalization;
using Core.Persistence.Custody;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.People;
using Core.Platform.Keys;
using Npgsql;

namespace Core.Persistence.Tests.Domains;

/// <summary>What the tests of the grants share: a domain and a person made by the production pieces, the registry as the owner and as the application, and a grant already expired.</summary>
internal static class GrantsDatabase
{
    private static readonly DerivationLabels Custody = DerivationLabels.Of(Enumerable.Range(1, 400).SelectMany(DomainCreation.LabelsOf));

    internal static async Task<NpgsqlDataSource> OwnerAsync(this PeopleDatabase database) =>
        NpgsqlDataSource.Create((await database.ScratchAsync()).OwnerConnectionString);

    internal static async Task<DomainGrantRegistry> ReadingAsync(this PeopleDatabase database) => new(await database.ApplicationAsync());

    internal static async Task<string> NewDomainAsync(NpgsqlDataSource owner)
    {
        var name = $"zqx-dominio-{Guid.NewGuid():N}";
        Assert.Equal(DomainCreationOutcome.Created, (await new DomainCreation(owner).CreateAsync(name, Custody, TestContext.Current.CancellationToken)).Outcome);
        return name;
    }

    internal static async Task<(long Id, string Name)> NewCuratorAsync(this PeopleDatabase database)
    {
        var name = PeopleDatabase.NewName();
        var registry = await database.RegistryAsync();
        return (PeopleDatabase.Id(await registry.CreateAsync(new NewPerson(name, PersonFunctions.Curation), CustodyAuthor.System, TestContext.Current.CancellationToken)), name);
    }

    /// <summary>A grant whose term ended yesterday, which no production piece writes, since a grant is born valid.</summary>
    internal static async Task ExpiredGrantAsync(this PeopleDatabase database, long personId, string domain)
    {
        await using var connection = await Sql.OpenAsync((await database.ScratchAsync()).OwnerConnectionString);
        await using var command = new NpgsqlCommand(
            "INSERT INTO public.domain_grant (person_id, domain_id, granted_at, expires_at, purpose, term_reference, function_name) " +
            "SELECT @person, id, now() - interval '2 days', now() - interval '1 day', @purpose, @term, @function FROM public.domain WHERE name = @domain",
            connection);
        _ = command.Parameters.AddWithValue("person", personId);
        _ = command.Parameters.AddWithValue("domain", domain);
        _ = command.Parameters.AddWithValue("purpose", Purpose);
        _ = command.Parameters.AddWithValue("term", Term);
        _ = command.Parameters.AddWithValue("function", PersonFunctions.Curation);
        Assert.Equal(1, await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// A grant from before grants declared a purpose, valid for ten more days and with neither purpose nor term, which no production piece writes any longer. It begins on a fixed day
    /// before the migration of the purpose, since the check holds the instant that migration ran, which may be older than a day in a database copied from a published image.
    /// </summary>
    internal static async Task LegacyGrantAsync(this PeopleDatabase database, long personId, string domain)
    {
        await using var connection = await Sql.OpenAsync((await database.ScratchAsync()).OwnerConnectionString);
        await using var command = new NpgsqlCommand(
            "INSERT INTO public.domain_grant (person_id, domain_id, granted_at, expires_at, function_name) " +
            "SELECT @person, id, timestamptz '2026-01-01 00:00Z', now() + interval '10 days', @function FROM public.domain WHERE name = @domain",
            connection);
        _ = command.Parameters.AddWithValue("person", personId);
        _ = command.Parameters.AddWithValue("domain", domain);
        _ = command.Parameters.AddWithValue("function", PersonFunctions.Curation);
        Assert.Equal(1, await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>The purpose every grant of the tests declares, synthetic.</summary>
    internal const string Purpose = "zqx-finalidade: anotar o lote de teste";

    /// <summary>The reference to the term every grant of the tests carries, synthetic.</summary>
    internal const string Term = "zqx-termo/1";

    /// <summary>A grant of the curation until the day so many days from today, with the purpose and the term of the tests.</summary>
    internal static DomainGrantTerms Terms(int days) => new(Today(days), Purpose, Term, PersonFunctions.Curation);

    /// <summary>The domain as read for a person who curates there.</summary>
    internal static GrantedDomain Curating(string domain) => new(domain, PersonFunctions.Curation);

    internal static DateOnly Today(int days = 0) => DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime).AddDays(days);

    internal static string Text(DateOnly date) => date.ToString("O", CultureInfo.InvariantCulture);
}
