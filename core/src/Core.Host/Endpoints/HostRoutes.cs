using Core.Host.Screens;

namespace Core.Host.Endpoints;

/// <summary>Every route the host serves, behind what it asks of the browser on the encrypted channel and behind a session, except the entry and the status.</summary>
internal static class HostRoutes
{
    internal static void Map(WebApplication app, RecognizerKind recognizer)
    {
        TransportSecurity.Map(app);
        ScreenFailure.Use(app);
        EntryRoutes.Use(app);
        SessionGate.Use(app);
        ScreenGate.Use(app);
        SealBodyLimit.Use(app);
        ProblemBody.Use(app);
        StatusEndpoint.Map(app, recognizer);
        AnalysisEndpoint.Map(app);
        CodebookEndpoint.Map(app);
        MarkingEndpoint.Map(app);
        MarkingFormEndpoint.Map(app);
        SessionEndpoint.Map(app);
        EntryRoutes.Map(app);
        SystemScreensEndpoint.Map(app, recognizer);
        ConfigurationChangeScreensEndpoint.Map(app);
        DomainScreensEndpoint.Map(app);
        GrantScreensEndpoint.Map(app);
        ChainScreensEndpoint.Map(app);
        SealScreensEndpoint.Map(app);
        TamperingEndpoint.Map(app);
        NoticeScreensEndpoint.Map(app);
        OperatorScreensEndpoint.Map(app);
        EmptyingScreensEndpoint.Map(app);
        BatchRoutes.Map(app);
        ReportScreensEndpoint.Map(app);
        WorkListScreensEndpoint.Map(app);
        DivergenceScreensEndpoint.Map(app);
        CampaignScreensEndpoint.Map(app);
        AssignmentScreensEndpoint.Map(app);
        MarkingScreensEndpoint.Map(app);
        MarkingDraftEndpoint.Map(app);
        ProgressScreensEndpoint.Map(app);
        MeasurementScreensEndpoint.Map(app);
        OpinionScreensEndpoint.Map(app);
        ReleaseScreensEndpoint.Map(app);
        CodebookScreensEndpoint.Map(app);
        AuditEndpoint.Map(app);
        EventsScreensEndpoint.Map(app);
        ServerLogScreensEndpoint.Map(app);
        OperatorsEndpoint.Map(app);
        AccountScreensEndpoint.Map(app);
        ChainVerificationEndpoint.Map(app);
        SealVerificationEndpoint.Map(app);
        ScreenAssets.Map(app);
    }
}
