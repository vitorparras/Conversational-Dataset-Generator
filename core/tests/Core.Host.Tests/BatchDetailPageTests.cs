using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.Ingestion;

namespace Core.Host.Tests;

/// <summary>The detail the page hands the screen (issue 913), without a browser: each count of the database reaches the screen as it was counted.</summary>
public sealed class BatchDetailPageTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    private static readonly BatchEntry Entry = new() { Id = 12, DomainId = 1, State = BatchState.Accepted, SubmittedBy = 9, SubmittedAt = At, OriginState = "declared" };

    private static readonly BatchDetailCounts Nothing = new() { Forms = [], Destinations = [], Accommodations = [], Marked = 0, Firsts = 0 };

    [Fact]
    public void DetailCarriesHowManyItemsAreWithheldAsCounted()
    {
        var detail = BatchDetailPage.DetailOf(Entry, ("zqx-dominio", "zqx-curadora"), Nothing with { Items = 3, WithheldItems = 2 });

        Assert.Equal((2L, 3L), (detail.WithheldItems, detail.Items));
    }

    [Fact]
    public void DetailCarriesTheMarkersTheStepsTheReplicasAndTheVersionAsCounted()
    {
        var numbers = Nothing with
        {
            Forms = [new BatchCount("texto", 5)],
            Destinations = [new BatchCount("remove", 0), new BatchCount("pseudonymize", 8)],
            Marked = 3,
            Firsts = 2,
            SanitizedItems = 4,
            Items = 5,
            SanitizationVersion = "zqx-versao",
            Steps = [new BatchStepCount("identificadores", 6, 4) { Untreated = 1 }],
            Markers = [new BatchMarkerCount("person", 7, 3), new BatchMarkerCount("zqx", 1, 1)],
        };

        var detail = BatchDetailPage.DetailOf(Entry with { PreviousBatch = 11 }, ("zqx-dominio", "zqx-curadora"), numbers);

        Assert.Equal((12L, "zqx-dominio", BatchState.Accepted, "zqx-curadora", At, true), (detail.Id, detail.Domain, detail.State, detail.SubmittedBy, detail.SubmittedAt, detail.OriginDeclared));
        Assert.Equal([new BatchDetailScreen.MarkerCount("person", 7, 3), new BatchDetailScreen.MarkerCount("zqx", 1, 1)], detail.Markers);
        Assert.Equal([new BatchDetailScreen.StepCount("identificadores", 6, 4) { Untreated = 1 }], detail.Steps);
        Assert.Equal(new BatchDetailScreen.ReplicaCount(3, 2), detail.Replicas);
        Assert.Equal(("zqx-versao", 4L, 5L), (detail.StepsVersion, detail.VersionedItems, detail.Items));
        Assert.Equal([new BatchDetailScreen.FormCount("texto", 5)], detail.Forms);
        Assert.Equal([new BatchDetailScreen.DestinationCount("remove", 0), new BatchDetailScreen.DestinationCount("pseudonymize", 8)], detail.Destinations!);
        Assert.Equal(new BatchDetailScreen.Recognition(11, "/lotes/11"), detail.Recognized);
    }

    // The accommodation counts the items of every loss and says each loss once, under the form the format carries, and the warning of the receipt reaches the screen.
    [Fact]
    public void AccommodationSumsTheItemsAndSaysEachLossOnceUnderTheFormReceived()
    {
        var numbers = Nothing with { Accommodations = [new BatchCount("texto:zqx_perda_a,zqx_perda_b", 2), new BatchCount("texto:zqx_perda_b", 1)] };
        var entry = Entry with { SourceForm = "zqx_html", Receipt = new SubmissionReceipt("zqx-envio", 10, new string('0', 64), "zqx-aviso") };

        var detail = BatchDetailPage.DetailOf(entry, ("zqx-dominio", "zqx-curadora"), numbers);

        var accommodation = Assert.IsType<BatchDetailScreen.Accommodated>(detail.Accommodation);
        Assert.Equal(("zqx_html", "texto", 3), (accommodation.Source, accommodation.Into, accommodation.Items));
        Assert.Equal(["zqx_perda_a", "zqx_perda_b"], accommodation.Losses);
        Assert.Equal("zqx-aviso", detail.Warning);
    }

    // A batch opened before the format was kept has no form of the format, and the accommodation goes under the form of its first count.
    [Fact]
    public void AccommodationOfABatchWithNoFormKeptGoesUnderTheFormOfTheFirstCount()
    {
        var numbers = Nothing with { Accommodations = [new BatchCount("texto:zqx_perda_a", 1)] };

        var detail = BatchDetailPage.DetailOf(Entry, ("zqx-dominio", "zqx-curadora"), numbers);

        Assert.Equal(("texto", "texto"), (detail.Accommodation?.Source, detail.Accommodation?.Into));
        Assert.Null(detail.Warning);
    }

    [Fact]
    public void BatchWithNothingCountedHasNoDestinationsNoMarkersAndNoAccommodation()
    {
        var numbers = Nothing with { Destinations = [new BatchCount("remove", 0), new BatchCount("pseudonymize", 0)] };

        var detail = BatchDetailPage.DetailOf(Entry with { OriginState = "pending", State = BatchState.Rejected, Reason = "no_units" }, ("zqx-dominio", "zqx-curadora"), numbers);

        Assert.Equal((BatchState.Rejected, "no_units", false), (detail.State, detail.Motive, detail.OriginDeclared));
        Assert.Null(detail.Destinations);
        Assert.Empty(detail.Markers);
        Assert.Empty(detail.Steps);
        Assert.Equal(BatchDetailScreen.ReplicaCount.None, detail.Replicas);
        Assert.Null(detail.StepsVersion);
        Assert.Null(detail.Accommodation);
        Assert.Null(detail.Recognized);
    }
}
