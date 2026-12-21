using Core.Ingestion.Contracts.Reversal;
using Core.Persistence.Custody;

namespace Core.Persistence.Tests.Custody;

/// <summary>
/// The events about a person's own access (#1308): a route refused keeps the template without its keys, a reading of the counts names the grant and the batch, a reading names
/// the grant it happened under, a reset names the sessions ended and the way, and a reversal refused by its scope names the scope; each refuses what is no person first.
/// </summary>
public sealed class CustodyAccessRefusedEventTests
{
    [Theory]
    [InlineData(CustodyReason.RouteNotReached)]
    [InlineData(CustodyReason.NoAccessDeclared)]
    public void RouteRefusedIsThePersonsAboutThemselvesWithTheTemplateWithoutItsKeys(CustodyReason reason)
    {
        var refused = CustodyEvent.AccessRefused(7, reason, "/lotes/{id:long}/revisao/{*resto}/{pagina=1}/{filtro?}");

        Assert.Equal(
            (CustodyAuthor.Person(7), new CustodyItem(CustodyItemKind.Person, 7), CustodyStep.AccessRefused, reason, "lotes/id/revisao/resto/pagina/filtro", null),
            (refused.Author, refused.Item, refused.Step, refused.Reason, refused.Reference, refused.Corrects));
    }

    [Fact]
    public void SegmentThatIsNoKeyKeepsItsSignsAsWritten() =>
        Assert.Equal("zqx:a/*zqx/id", CustodyEvent.AccessRefused(7, CustodyReason.RouteNotReached, "/zqx:a/*zqx/{id}").Reference);

    [Theory]
    [InlineData(CustodyReason.AdministrativeAct)]
    [InlineData(CustodyReason.ContentRead)]
    public void RouteRefusedForAnyOtherReasonIsRefusedByTheReasonParameter(CustodyReason reason)
    {
        var refused = Assert.Throws<ArgumentException>(() => CustodyEvent.AccessRefused(7, reason, "/lotes"));

        Assert.Equal("reason", refused.ParamName);
        Assert.Contains("not reached", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RouteRefusedToNoPersonIsRefusedByThePersonBeforeTheTemplate() =>
        Assert.Equal("personId", Assert.Throws<ArgumentOutOfRangeException>(() => CustodyEvent.AccessRefused(0, CustodyReason.RouteNotReached, " ")).ParamName);

    [Fact]
    public void RouteRefusedWithoutATemplateIsRefusedByTheTemplateParameter() =>
        Assert.Equal("routeTemplate", Assert.Throws<ArgumentException>(() => CustodyEvent.AccessRefused(7, CustodyReason.RouteNotReached, " ")).ParamName);

    [Fact]
    public void ReadingOfTheCountsOfTheWholeDomainNamesTheGrantAlone()
    {
        var read = CustodyEvent.MetricsRead(7, 2, 5, batchId: null);

        Assert.Equal(
            (CustodyAuthor.Person(7), new CustodyItem(CustodyItemKind.Domain, 2), CustodyStep.MetricsRead, CustodyReason.CountsRead, "concessao/5"),
            (read.Author, read.Item, read.Step, read.Reason, read.Reference));
    }

    [Fact]
    public void ReadingOfTheCountsOfOneBatchNamesTheGrantAndTheBatch() =>
        Assert.Equal("concessao/5/lote/3", CustodyEvent.MetricsRead(7, 2, 5, 3).Reference);

    [Fact]
    public void ReadingOfTheMeasurementsOfACampaignNamesTheGrantAndTheCampaign()
    {
        var read = CustodyEvent.MeasurementsRead(7, 2, 5, 3);

        Assert.Equal(
            (CustodyAuthor.Person(7), new CustodyItem(CustodyItemKind.Domain, 2), CustodyStep.MetricsRead, CustodyReason.CountsRead, "concessao/5/campanha/3"),
            (read.Author, read.Item, read.Step, read.Reason, read.Reference));
        Assert.Equal("campaignId", Assert.Throws<ArgumentOutOfRangeException>(() => CustodyEvent.MeasurementsRead(7, 2, 5, 0)).ParamName);
    }

    [Theory]
    [InlineData(0, 0, 0, "personId")]
    [InlineData(7, 0, 0, "domainId")]
    [InlineData(7, 2, 0, "grantId")]
    public void ReadingOfTheCountsIsRefusedByTheFirstNumberThatIsNotPositive(long personId, int domainId, long grantId, string parameter) =>
        Assert.Equal(parameter, Assert.Throws<ArgumentOutOfRangeException>(() => CustodyEvent.MetricsRead(personId, domainId, grantId, null)).ParamName);

    [Fact]
    public void ReadingUnderAGrantNamesTheGrantAsTheReference()
    {
        var read = CustodyEvent.Of(CustodyAuthor.Person(7), new CustodyItem(CustodyItemKind.ItemText, 9), CustodyStep.RawTextRead, CustodyReason.ContentRead);

        Assert.Equal("concessao/41", read.UnderGrant(41).Reference);
    }

    [Fact]
    public void ReadingUnderAGrantThatIsNoNumberIsRefused()
    {
        var read = CustodyEvent.Of(CustodyAuthor.Person(7), new CustodyItem(CustodyItemKind.ItemText, 9), CustodyStep.RawTextRead, CustodyReason.ContentRead);

        Assert.Equal("grantId", Assert.Throws<ArgumentOutOfRangeException>(() => read.UnderGrant(0)).ParamName);
    }

    [Fact]
    public void ResetOfAPasswordIsTheAdministratorsAboutThePersonWithTheSessionsAndTheWay()
    {
        var reset = CustodyEvent.PasswordResetIssued(3, 7, 2, "email");

        Assert.Equal(
            (CustodyAuthor.Person(3), new CustodyItem(CustodyItemKind.Person, 7), CustodyStep.PasswordResetIssued, CustodyReason.AdministrativeAct, "sessions/2/via/email"),
            (reset.Author, reset.Item, reset.Step, reset.Reason, reset.Reference));
    }

    [Fact]
    public void ResetThatEndedANegativeNumberOfSessionsIsRefusedBeforeTheAuthor() =>
        Assert.Equal("sessionsEnded", Assert.Throws<ArgumentOutOfRangeException>(() => CustodyEvent.PasswordResetIssued(0, 7, -1, "email")).ParamName);

    [Theory]
    [InlineData(ReversalScope.Domain, "dominio")]
    [InlineData(ReversalScope.ManyItems, "varios-itens")]
    [InlineData(ReversalScope.ManyMarkers, "varios-marcadores")]
    public void ReversalRefusedByItsScopeNamesTheScope(ReversalScope scope, string reference)
    {
        var refused = CustodyEvent.ReversalRequestRefusedByScope(7, 2, scope);

        Assert.Equal(
            (CustodyAuthor.Person(7), new CustodyItem(CustodyItemKind.Domain, 2), CustodyStep.ReversalRequestRefused, CustodyReason.ReversalScope, reference),
            (refused.Author, refused.Item, refused.Step, refused.Reason, refused.Reference));
    }

    [Fact]
    public void ReversalRefusedByAScopeThatIsNoneOfTheThreeIsRefused()
    {
        var refused = Assert.Throws<ArgumentOutOfRangeException>(() => CustodyEvent.ReversalRequestRefusedByScope(7, 2, (ReversalScope)99));

        Assert.Equal("scope", refused.ParamName);
        Assert.Contains("many markers", refused.Message, StringComparison.Ordinal);
    }
}
