using Core.Persistence.Custody;

namespace Core.Persistence.Tests.Custody;

/// <summary>
/// The events of a grant of a domain: the system's, about the grant by its number, for an administrative act; the grant carries the reference to the term and its revocation none,
/// and the purpose, free text, never reaches the chain.
/// </summary>
public sealed class CustodyDomainGrantEventTests
{
    [Fact]
    public void AGrantIsTheSystemsAboutTheGrantForAnAdministrativeActWithTheTermAsTheReference()
    {
        var custodyEvent = CustodyEvent.DomainGranted(CustodyAuthor.System, 41, "zqx-termo/7");

        Assert.Equal(
            (CustodyAuthor.System, new CustodyItem(CustodyItemKind.DomainGrant, 41), CustodyStep.DomainGranted, CustodyReason.AdministrativeAct, "zqx-termo/7", null),
            (custodyEvent.Author, custodyEvent.Item, custodyEvent.Step, custodyEvent.Reason, custodyEvent.Reference, custodyEvent.Corrects));
    }

    [Fact]
    public void ARevocationIsTheSystemsAboutTheGrantForAnAdministrativeActWithNoReference()
    {
        var custodyEvent = CustodyEvent.DomainGrantRevoked(CustodyAuthor.System, 41);

        Assert.Equal(
            (CustodyAuthor.System, new CustodyItem(CustodyItemKind.DomainGrant, 41), CustodyStep.DomainGrantRevoked, CustodyReason.AdministrativeAct, null, null),
            (custodyEvent.Author, custodyEvent.Item, custodyEvent.Step, custodyEvent.Reason, custodyEvent.Reference, custodyEvent.Corrects));
    }

    [Fact]
    public void AGrantThroughTheScreenIsThePersonsWhoGranted()
    {
        var custodyEvent = CustodyEvent.DomainGranted(CustodyAuthor.Person(7), 41, "zqx-termo/7");

        Assert.Equal((CustodyAuthor.Person(7), CustodyStep.DomainGranted), (custodyEvent.Author, custodyEvent.Step));
    }

    [Theory]
    [InlineData("")]
    [InlineData("termo com espaço")]
    [InlineData("zqx-termo;1")]
    [InlineData("zqx-termo-com-mais-de-sessenta-e-quatro-caracteres-0123456789abcdef")]
    public void AGrantWhoseTermIsNoProtocolNumberIsRefused(string term) =>
        _ = Assert.Throws<ArgumentException>(() => CustodyEvent.DomainGranted(CustodyAuthor.System, 41, term));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AGrantWithoutAPositiveNumberIsRefused(long grantId) =>
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => CustodyEvent.DomainGranted(CustodyAuthor.System, grantId, "zqx-termo-1"));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ARevocationWithoutAPositiveNumberIsRefused(long grantId) =>
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => CustodyEvent.DomainGrantRevoked(CustodyAuthor.System, grantId));

    [Fact]
    public void TheKindAndTheStepsAreWrittenUnderTheirNames() =>
        Assert.Equal(
            ("domain_grant", "domain_granted", "domain_grant_revoked"),
            (CustodyNames.Of(CustodyItemKind.DomainGrant), CustodyNames.Of(CustodyStep.DomainGranted), CustodyNames.Of(CustodyStep.DomainGrantRevoked)));
}
