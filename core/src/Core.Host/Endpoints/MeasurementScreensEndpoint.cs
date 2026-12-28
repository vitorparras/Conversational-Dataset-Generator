using System.Globalization;
using Core.Host.Campaigning;
using Core.Host.Marking;
using Core.Host.Screens;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Domains;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The screens of the agreement, for the evaluation of the domain of work: the last measurement of a campaign, where the divergence sits, the people by code and the measurements before it, and the
/// request of another. Every one of them reads what was kept, which the chain records; only the request measures.
/// </summary>
internal static class MeasurementScreensEndpoint
{
    private const int Place = 32;

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        _ = endpoints.MapGet(ScreenPaths.Measurement, (HttpContext context, [AsParameters] MeasurementSources sources) => ShowAsync(context, sources, id: null))
            .WithMetadata(ScreenAccess.OfFunction(MeasurementScreen.Title, Place, ProgressScreen.Evaluation));
        _ = endpoints.MapGet(ScreenPaths.MeasurementCampaign, (HttpContext context, [AsParameters] MeasurementSources sources, long id) => ShowAsync(context, sources, id))
            .WithMetadata(ScreenAccess.WithoutEntry(ProgressScreen.Evaluation));
        _ = endpoints.MapPost(ScreenPaths.MeasurementNew, MeasureAsync).WithMetadata(ScreenAccess.WithoutEntry(ProgressScreen.Evaluation));
    }

    private static Task<IResult> ShowAsync(HttpContext context, MeasurementSources sources, long? id) => ActingAsync(context, sources, async acting =>
    {
        // With no campaign the reading is asked for all the same, since it is what says whether the person evaluates the domain.
        var campaign = id ?? (await acting.Campaigns.LatestAsync(acting.Act.DomainId, context.RequestAborted))?.Id ?? 0;
        var series = await acting.Measurements.OfCampaignAsync(acting.Act, campaign, context.RequestAborted);
        return series switch
        {
            { Outcome: SeriesOutcome.Read, Campaign: { } measured } => Drawn(
                context,
                new MeasurementView(measured, ToldMeasurement.Of(series.Measurements, acting.Limit), acting.Reliable) { Before = series.Before, ReadTwice = series.ReadTwice, InForce = sources.Marking?.InForce.Of(acting.Act.DomainId)?.Taxonomy },
                sources.Limits!.Measuring),
            { Outcome: SeriesOutcome.NotFound } when campaign == 0 && id is null => ScreenResult.Of(context, typeof(MeasurementScreen), MeasurementScreen.Title),
            { Outcome: SeriesOutcome.NotRecorded } => ScreenResult.Unavailable(context),
            _ => ScreenResult.NotFound(context),
        };
    });

    private static Task<IResult> MeasureAsync(HttpContext context, [AsParameters] MeasurementSources sources)
    {
        ScreenResult.TryAgainAt(context, ScreenPaths.Measurement);
        return ActingAsync(context, sources, async acting =>
        {
            var typed = (await RequestReader.FormAsync(context))?[MeasurementScreen.CampaignField].ToString();
            if (!long.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out var campaign))
            {
                return ScreenResult.NotFound(context);
            }

            ScreenResult.TryAgainAt(context, ScreenPaths.MeasurementOf(campaign));
            if (Repetition.Refused(context, sources.Limits!.Measuring, ScreenPaths.MeasurementOf(campaign)) is { } refused)
            {
                return refused;
            }

            var measured = await acting.Measurements.MeasureAsync(acting.Act, new MeasurementRequest([campaign], EveryReplicated: false, acting.Limit), context.RequestAborted);
            return measured.Outcome switch
            {
                MeasurementOutcome.Kept => PageRedirect.Of(context, $"{ScreenPaths.MeasurementOf(campaign)}?{MeasurementScreen.ResultKey}={MeasurementScreen.Measured}"),
                MeasurementOutcome.TooCloseToTheLast => PageRedirect.Of(context, $"{ScreenPaths.MeasurementOf(campaign)}?{MeasurementScreen.ResultKey}={MeasurementScreen.TooSoon}"),
                MeasurementOutcome.NotRecorded => ScreenResult.Unavailable(context),
                _ => ScreenResult.NotFound(context),
            };
        });
    }

    /// <summary>The view the address asks for; the summary, which says why, while there is no result to draw another from.</summary>
    private static RazorComponentResult<ScreenFrame> Drawn(HttpContext context, MeasurementView view, RepetitionLimit measuring)
    {
        var asked = context.Request.Query[MeasurementScreen.ViewKey].ToString();
        var parameters = new Dictionary<string, object?>(StringComparer.Ordinal) { [nameof(MeasurementScreen.View)] = view };
        var told = view.Told is [{ Shown: not null }, ..];
        switch (asked)
        {
            case MeasurementScreen.Where when told:
                return ScreenResult.Of(context, typeof(MeasurementWhereScreen), MeasurementWhereScreen.Title, parameters);
            case MeasurementScreen.Readers when told:
                return ScreenResult.Of(context, typeof(MeasurementReadersScreen), MeasurementReadersScreen.Title, parameters);
            case MeasurementScreen.Earlier when view.Told.Count > 0:
                return ScreenResult.Of(context, typeof(MeasurementSeriesScreen), MeasurementSeriesScreen.Title, parameters);
            case "" or MeasurementScreen.Where or MeasurementScreen.Readers or MeasurementScreen.Earlier:
                parameters[nameof(MeasurementScreen.Result)] = context.Request.Query[MeasurementScreen.ResultKey].ToString();
                parameters[nameof(MeasurementScreen.Wait)] = Repetition.WaitOf(context, measuring);
                return ScreenResult.Of(context, typeof(MeasurementScreen), MeasurementScreen.Title, parameters);
            default:
                return ScreenResult.NotFound(context);
        }
    }

    /// <summary>The act of who entered in the domain of work; unavailable without a database and in a domain with no limit declared, where nothing can be shown.</summary>
    private static async Task<IResult> ActingAsync(HttpContext context, MeasurementSources sources, Func<Acting, Task<IResult>> step)
    {
        if (sources is not { Campaigns: { } campaigns, Measurements: { } measurements, Listing: { } listing, Limits: { } limits })
        {
            return ScreenResult.Unavailable(context);
        }

        if (RequestReader.SessionOf(context) is not { } person || await ActiveDomain.OfAsync(context, (name, token) => GrantedDomains.IdOfAsync(listing, name, token)) is not { } domain)
        {
            return ScreenResult.NotFound(context);
        }

        return limits.SmallSlice.TryGetValue(domain.Name, out var limit)
            ? await step(new Acting(campaigns, measurements, new CampaignAct(domain.Id, person), limit, limits.ReliableOf(domain.Name)))
            : ScreenResult.Unavailable(context);
    }

    /// <summary>What the screens of the agreement are answered with; without a database there are neither campaigns nor measurements.</summary>
    internal sealed record MeasurementSources(
        [FromServices] Campaigns? Campaigns, [FromServices] Measurements? Measurements, [FromServices] DomainListing? Listing, [FromServices] MarkingDesk? Marking, [FromServices] MeasurementLimits? Limits);

    private sealed record Acting(Campaigns Campaigns, Measurements Measurements, CampaignAct Act, int Limit, int Reliable);
}
