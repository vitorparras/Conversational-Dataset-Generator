using Core.Tests.Architecture.CodeRules;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>The forms that carry the domain of their page post as plain forms, which is the only body the gate reads for it, with texts that break and keep the rule.</summary>
public sealed class PageDomainFormTests
{
    [Fact]
    public void FormsWithTheDomainOfTheirPagePostAsPlainForms()
    {
        var violations = PageDomainFormRules.Check(NoDomainRuleInHostRules.HostAndComponentFiles());

        Assert.Empty(violations);
    }

    // The set is affirmed whole, so a component that stops carrying the field, or a new one that carries it, is seen here and not only by the rule.
    [Fact]
    public void ComponentsCarryingTheDomainOfTheirPageAreTheKnownOnes()
    {
        var carrying = PageDomainFormRules.Carrying(NoDomainRuleInHostRules.HostAndComponentFiles());

        Assert.Equal(
            ["BlockFields.razor", "CampaignCloseScreen.razor", "CampaignFormScreen.razor", "CampaignReviewScreen.razor", "CodeScreen.razor", "CriterionScreen.razor", "DivergenceScreen.razor", "EmptyingConfirmScreen.razor", "GlossaryEntryScreen.razor", "GlossaryList.razor", "ItemScreen.razor", "MarkingForm.razor", "MaterialText.razor", "MeasurementScreen.razor", "OpinionScreen.razor", "RedistributionScreen.razor", "ReleaseConfirmScreen.razor", "ReleaseDeliveryScreen.razor", "ReleaseFindingScreen.razor", "ReleaseRequestScreen.razor", "ReportConfirmationScreen.razor", "ReportRejectionScreen.razor", "ReportScreen.razor", "RerunConfirmScreen.razor", "ReversalDecisionScreen.razor", "ReversalRequestScreen.razor", "ReversalRevealScreen.razor", "TamperingScreen.razor"],
            carrying);
    }

    [Fact]
    public void MultipartFormWithTheDomainOfItsPageIsRefused()
    {
        var component = SourceFile.FromText("Zqx.razor", "<p>zqx</p>\n<form method=\"post\" enctype=\"multipart/form-data\">\n    <PageDomain />\n</form>\n");

        var violations = PageDomainFormRules.Check([component]).ToList();

        Assert.Equal([2], violations.Select(violation => violation.Line));
    }

    [Fact]
    public void PlainFormWithTheFieldAndMultipartFormWithoutItAreAccepted()
    {
        var plain = SourceFile.FromText("Zqx.razor", "<form method=\"post\">\n    <PageDomain />\n</form>\n");
        var sending = SourceFile.FromText("Zqy.razor", "<form method=\"post\" enctype=\"multipart/form-data\">\n</form>\n");

        var violations = PageDomainFormRules.Check([plain, sending]);

        Assert.Empty(violations);
    }
}
