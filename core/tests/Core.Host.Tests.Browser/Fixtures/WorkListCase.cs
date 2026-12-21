using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Core.Agreement;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Drafting;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.Host.Tests.Browser.Fixtures;

/// <summary>
/// The case of the list of what a person has to annotate, with the real route over one domain: <see cref="Listed"/> items, one page and one more, all assigned to the person of the
/// annotation, who kept a draft of the first <see cref="Drafted"/>.
/// </summary>
internal static class WorkListCase
{
    /// <summary>The domain the person annotates in.</summary>
    public const string Granted = "zqx-dominio-lista";

    /// <summary>How many items are assigned to the person: a page of the list and one more, so the list has a second page.</summary>
    public const int Listed = WorkListScreen.Size + 1;

    /// <summary>In how many of them the person kept a draft.</summary>
    public const int Drafted = 2;

    private static readonly TimeSpan DraftLifetime = TimeSpan.FromDays(7);

    public static ScreenParts Parts() => new()
    {
        Services = (services, _) => services
            .AddSingleton<DomainGrants>(provider => new RegisteredDomainGrants(provider.GetRequiredService<NpgsqlDataSource>()))
            .AddSingleton(provider => new DomainListing(provider.GetRequiredService<NpgsqlDataSource>()))
            .AddSingleton(provider => new WorkList(provider.GetRequiredService<NpgsqlDataSource>(), DraftLifetime))
            .AddSingleton(provider => new Campaigns(
                provider.GetRequiredService<NpgsqlDataSource>(), TimeProvider.System, new CampaignDrawing(CampaignDraw.Of, CampaignDraw.Pairable, CampaignDraw.LargestShare))),
        Screens = WorkListScreensEndpoint.Map,
        Prepare = async database =>
        {
            await database.RunAsOwnerAsync([$"INSERT INTO public.domain (name) VALUES ('{Granted}')", .. SeededBatches.Statements(1)]);
            await database.RunAsOwnerAsync(ItemTexts.Rows(1, Listed));
        },
        Finish = AssignAsync,
    };

    private static async Task AssignAsync(ScreenHost started)
    {
        var found = await started.Database.FirstColumnAsOwnerAsync($"SELECT id::text FROM public.person WHERE name = '{started.Annotator}'");
        var annotator = long.Parse(found[0], CultureInfo.InvariantCulture);
        await SeededGrants.GrantAsync(started.Database, annotator, Granted, PersonFunctions.Annotation);
        await using var source = NpgsqlDataSource.Create(started.Database.AppConnectionString);
        await SeededAnnotations.VersionAsync(source, 1);
        await SeededAssignments.EveryoneAsync(started.Database, 1);
        var drafts = new AnnotationDrafts(source, DraftLifetime);
        for (var item = 1; item <= Drafted; item++)
        {
            _ = await drafts.KeepAsync(1, annotator, item, new AnnotationDraft { Categories = "zqx-cat-a", Principal = "zqx-cat-a" }, CancellationToken.None);
        }
    }
}

/// <summary>The host of the list of what a person has to annotate, started once for the tests of a class and discarded with it.</summary>
[SuppressMessage("Design", "CA1515", Justification = "xunit builds the class fixture and the public test classes take it in their constructors.")]
public sealed class WorkListHostFixture : IAsyncLifetime
{
    private ScreenHost? host;

    internal ScreenHost Host => host ?? throw new InvalidOperationException("The host of the list was not started.");

    public async ValueTask InitializeAsync() => host = await ScreenHost.StartAsync(WorkListCase.Parts(), CancellationToken.None);

    public async ValueTask DisposeAsync()
    {
        if (host is not null)
        {
            await host.DisposeAsync();
        }
    }
}
