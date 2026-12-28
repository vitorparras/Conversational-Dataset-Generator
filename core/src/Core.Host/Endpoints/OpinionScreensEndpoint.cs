using System.Globalization;
using Core.Host.Campaigning;
using Core.Host.Marking;
using Core.Host.Screens;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Content.Opinions;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>The screen of the opinion on the set of the last campaign of the domain of work: the evaluation asks for it and reads the counts, and the curation, which arrives by the campaign, reads the items too.</summary>
internal static class OpinionScreensEndpoint
{
    private const int Place = 34;

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        _ = endpoints.MapGet(ScreenPaths.Opinion, ShowAsync).WithMetadata(ScreenAccess.OfFunction(OpinionScreen.Title, Place, ProgressScreen.Evaluation).AndUnlisted(PersonFunctions.Curation));
        _ = endpoints.MapPost(ScreenPaths.OpinionNew, IssueAsync).WithMetadata(ScreenAccess.WithoutEntry(ProgressScreen.Evaluation));
    }

    private static Task<IResult> ShowAsync(HttpContext context, [AsParameters] OpinionSources sources) => ActingAsync(context, sources, async acting =>
    {
        var read = await acting.Opinions.LatestAsync(acting.Act, context.RequestAborted);
        switch (read.Outcome)
        {
            case OpinionOutcome.NotFound:
                return ScreenResult.Of(context, typeof(OpinionScreen), OpinionScreen.Title);
            case OpinionOutcome.NotRecorded:
                return ScreenResult.Unavailable(context);
            case OpinionOutcome.WithoutFunction:
                return ScreenResult.NotFound(context);
        }

        var view = OpinionView.Of(read, acting.Limit) with { InForce = sources.Marking?.InForce.Of(acting.Act.DomainId)?.Taxonomy };
        if (read is { IsCurrent: true, ByTheEvaluation: true, Campaign: { } campaign } && view.Given is { IsReady: true })
        {
            // The measurement is part of the set, so the last one is the one the opinion was given over.
            var series = await acting.Measurements.OfCampaignAsync(acting.Act, campaign.Id, context.RequestAborted);
            if (series.Outcome is not SeriesOutcome.Read)
            {
                return ScreenResult.Unavailable(context);
            }

            view = view with { Measured = ToldMeasurement.Of(series.Measurements, acting.Limit) is [var last, ..] ? last.Shown : null };
        }

        return ScreenResult.Of(context, typeof(OpinionScreen), OpinionScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal) { [nameof(OpinionScreen.View)] = view, [nameof(OpinionScreen.Wait)] = Repetition.WaitOf(context, sources.Limits!.Issuing) });
    });

    private static Task<IResult> IssueAsync(HttpContext context, [AsParameters] OpinionSources sources)
    {
        ScreenResult.TryAgainAt(context, ScreenPaths.Opinion);
        return ActingAsync(context, sources, async acting =>
        {
            var typed = (await RequestReader.FormAsync(context))?[OpinionScreen.CampaignField].ToString();
            return !long.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out var campaign)
                ? ScreenResult.NotFound(context)
                : Repetition.Refused(context, sources.Limits!.Issuing, ScreenPaths.Opinion) ?? await acting.Opinions.IssueAsync(acting.Act, campaign, acting.Limit, context.RequestAborted) switch
                {
                    OpinionOutcome.Done => PageRedirect.Of(context, ScreenPaths.Opinion),
                    OpinionOutcome.NotRecorded => ScreenResult.Unavailable(context),
                    _ => ScreenResult.NotFound(context),
                };
        });
    }

    /// <summary>The act of who entered in the domain of work; unavailable without a database and in a domain with no limit declared, where nothing can be shown.</summary>
    private static async Task<IResult> ActingAsync(HttpContext context, OpinionSources sources, Func<Acting, Task<IResult>> step)
    {
        if (sources is not { Opinions: { } opinions, Measurements: { } measurements, Listing: { } listing, Limits: { } limits })
        {
            return ScreenResult.Unavailable(context);
        }

        if (RequestReader.SessionOf(context) is not { } person || await ActiveDomain.OfAsync(context, (name, token) => GrantedDomains.IdOfAsync(listing, name, token)) is not { } domain)
        {
            return ScreenResult.NotFound(context);
        }

        return limits.SmallSlice.TryGetValue(domain.Name, out var limit) ? await step(new Acting(opinions, measurements, new CampaignAct(domain.Id, person), limit)) : ScreenResult.Unavailable(context);
    }

    /// <summary>What the screen of the opinion is answered with; without a database there are neither opinions nor measurements.</summary>
    internal sealed record OpinionSources(
        [FromServices] ReadinessOpinions? Opinions, [FromServices] Measurements? Measurements, [FromServices] DomainListing? Listing, [FromServices] MarkingDesk? Marking, [FromServices] MeasurementLimits? Limits);

    private sealed record Acting(ReadinessOpinions Opinions, Measurements Measurements, CampaignAct Act, int Limit);
}
