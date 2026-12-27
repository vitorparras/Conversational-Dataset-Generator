using Core.Export;
using Core.Export.Writing;
using Core.Persistence.Content.Exporting;

namespace Core.Host.Releasing;

/// <summary>What was gathered of a campaign as the writer of the files takes it. The numbers of the materials go along only to group the items, and what is in no file goes whole, since the writer counts it.</summary>
internal static class ReleaseContent
{
    private const string Loose = "comment";
    private const string Spoken = "conversation";

    internal static DatasetContent Of(GatheredContent gathered, ExportSelection selection, int days, string legalBasis) => new()
    {
        Domain = gathered.Domain,
        Selection = selection,
        Items = [.. gathered.Items.Select(item => ItemOf(item, gathered.Batches[item.Code]))],
        Readings = [.. gathered.Readings.Select(ReadingOf)],
        Resolutions = [.. gathered.Resolutions.Select(one => new DatasetResolution(one.Item, one.Chosen, one.Motive, one.UndecidedReason))],
        Campaign = CampaignOf(gathered.Campaign),
        Taxonomy = new DatasetTaxonomy(gathered.Campaign.Taxonomy, gathered.Campaign.Withheld),
        StaleSupports = gathered.StaleSupports,
        WholeReadingsLeftOut = gathered.WholeReadingsLeftOut,
        LegalBasis = legalBasis,
        ShiftDays = days,
    };

    // Only a message says when it was said: the moment of a text found published elsewhere would give away the shift of the whole domain.
    private static DatasetItem ItemOf(GatheredItem item, long batch) => new()
    {
        Code = item.Code,
        Conversation = item.Form == Loose ? null : batch,
        Position = item.Form == Loose ? null : item.Position,
        RepliesTo = item.Form == Loose ? null : item.RepliesTo,
        SaidAt = item.Form == Spoken ? item.SaidAt : null,
        AuthorMarker = item.AuthorMarker,
        Form = item.Form,
        Text = item.Text,
        RepeatedContent = item.RepeatedContent,
        SanitizationVersion = item.SanitizationVersion,
        ModelVersion = item.ModelVersion,
    };

    private static DatasetReading ReadingOf(GatheredReading reading) => new()
    {
        Item = reading.Item,
        Conversation = reading.Batch,
        Person = reading.Person,
        IsSecondPass = reading.IsSecondPass,
        IsIndependent = reading.IsIndependent,
        HadSuggestion = reading.HadSuggestion,
        Categories = reading.Categories,
        Principal = reading.Principal,
        IsPrincipalDerived = reading.IsPrincipalDerived,
        AxisValues = reading.AxisValues,
        UndecidedReason = reading.UndecidedReason,
        Support = [.. reading.Support.Select(span => new DatasetSupport(span.Item, span.Start, span.End))],
        IsSupportedByTheWhole = reading.IsSupportedByTheWhole,
        Scope = new DatasetScope(reading.Scope.First, reading.Scope.Last, reading.Scope.NeighbourRead, reading.Scope.ItemsRead),
    };

    private static DatasetCampaign CampaignOf(GatheredCampaign campaign) => new()
    {
        Rules = RulesOf(campaign),
        Seed = campaign.Seed,
        LaterSeeds = campaign.LaterSeeds,
        IsDrawnByCode = campaign.IsDrawnByCode,
        People = [.. campaign.People.Select(person => new DatasetPerson(person.Code, person.HasLeft))],
        Drawn = [.. campaign.Drawn.Select(item => new DatasetDrawnItem(item.Code, item.ReadBefore, item.IsRepeated))],
    };

    private static DatasetRules RulesOf(GatheredCampaign campaign) => new()
    {
        Form = campaign.Form,
        PairPercent = campaign.PairPercent,
        RepeatPercent = campaign.RepeatPercent,
        RepeatDays = campaign.RepeatDays,
        FloorPercent = campaign.FloorPercent,
        CountsCategories = campaign.CountsCategories,
        CountsPrincipal = campaign.CountsPrincipal,
        CountsAxes = campaign.CountsAxes,
        BoundaryTolerance = campaign.BoundaryTolerance,
        Credit = campaign.Credit,
        Distance = campaign.Distance,
        Arbitration = campaign.Arbitration,
        HasSuggestion = campaign.HasSuggestion,
        Stop = campaign.Stop,
    };
}
