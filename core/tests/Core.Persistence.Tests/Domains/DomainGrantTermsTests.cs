using Core.Persistence.Domains;
using Core.Persistence.People;
using Npgsql;

namespace Core.Persistence.Tests.Domains;

/// <summary>
/// A grant without a purpose in words, without a reference to the term in the shape of a protocol number, or without a function that works in a domain, is refused before the database: the data source here answers
/// nothing, so a refusal that reached it would fail instead. A registry, a grant or a revocation missing what it needs is a defect raised there too.
/// </summary>
public sealed class DomainGrantTermsTests
{
    // nosemgrep: secret-literal-csharp a synthetic password of a server that does not exist; the test never reaches it.
    private const string Unreachable = "Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d;Timeout=2;Pooling=false";

    [Theory]
    [InlineData("", "zqx-termo-1")]
    [InlineData("   ", "zqx-termo-1")]
    [InlineData("zqx-finalidade", "")]
    [InlineData("zqx-finalidade", "zqx termo")]
    [InlineData("zqx-finalidade", "zqx-termo-com-mais-de-sessenta-e-quatro-caracteres-0123456789abcdef")]
    public async Task AGrantWithoutAPurposeOrWithATermOutOfShapeIsRefusedBeforeTheDatabase(string purpose, string term)
    {
        await using var dataSource = NpgsqlDataSource.Create(Unreachable);

        var outcome = await new DomainGrantRegistry(dataSource).GrantAsync(
            "zqx-pessoa", "zqx-dominio", new DomainGrantTerms(new DateOnly(2099, 1, 1), purpose, term, PersonFunctions.Curation), TestContext.Current.CancellationToken);

        Assert.Equal(DomainGrantOutcome.TermsInvalid, outcome);
    }

    [Fact]
    public async Task APurposeLongerThanFiveHundredCharactersIsRefusedBeforeTheDatabase()
    {
        await using var dataSource = NpgsqlDataSource.Create(Unreachable);

        var outcome = await new DomainGrantRegistry(dataSource).GrantAsync(
            "zqx-pessoa", "zqx-dominio", new DomainGrantTerms(new DateOnly(2099, 1, 1), new string('z', 501), "zqx-termo-1", PersonFunctions.Curation), TestContext.Current.CancellationToken);

        Assert.Equal(DomainGrantOutcome.TermsInvalid, outcome);
    }

    [Fact]
    public void APurposeOfExactlyFiveHundredCharactersHolds() => Assert.True(DomainGrantTerms.PurposeHolds(new string('z', 500)));

    [Fact]
    public void ARegistryWithoutADataSourceIsADefect() => _ = Assert.Throws<ArgumentNullException>(() => new DomainGrantRegistry(null!));

    [Fact]
    public async Task AGrantWithoutTermsIsADefectRaisedBeforeTheDatabase()
    {
        await using var dataSource = NpgsqlDataSource.Create(Unreachable);

        _ = await Assert.ThrowsAsync<ArgumentNullException>(() => new DomainGrantRegistry(dataSource).GrantAsync("zqx-pessoa", "zqx-dominio", null!, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(null, "zqx-dominio")]
    [InlineData("zqx-pessoa", null)]
    public async Task ARevocationWithoutAPersonOrADomainIsADefectRaisedBeforeTheDatabase(string? person, string? domain)
    {
        await using var dataSource = NpgsqlDataSource.Create(Unreachable);

        _ = await Assert.ThrowsAsync<ArgumentNullException>(() => new DomainGrantRegistry(dataSource).RevokeAsync(person!, domain!, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Administração técnica")]
    [InlineData("Auditoria")]
    [InlineData("zqx-funcao")]
    public async Task AGrantOfAFunctionThatWorksInNoDomainIsRefusedBeforeTheDatabase(string function)
    {
        await using var dataSource = NpgsqlDataSource.Create(Unreachable);

        var outcome = await new DomainGrantRegistry(dataSource).GrantAsync(
            "zqx-pessoa", "zqx-dominio", new DomainGrantTerms(new DateOnly(2099, 1, 1), "zqx-finalidade", "zqx-termo-1", function), TestContext.Current.CancellationToken);

        Assert.Equal(DomainGrantOutcome.TermsInvalid, outcome);
    }
}
