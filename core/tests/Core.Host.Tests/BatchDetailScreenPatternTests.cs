using System.Text.RegularExpressions;
using Core.Host.Screens;
using Core.Persistence.Ingestion;

namespace Core.Host.Tests;

/// <summary>
/// The detail of a batch in the pattern of decision 0058 (issue 870): the state is a mark on the line under the title, the review in front of the counts, who sent and when folded, the
/// rules folded under "Como funciona", no section in a box, and the declared loss told as a fact of the batch, never as a notice.
/// </summary>
public sealed class BatchDetailScreenPatternTests
{
    private static readonly BatchDetailScreen.Detail Accepted = new(7, "zqx-dominio-a", BatchState.Accepted, null, "zqx-ana", new DateTimeOffset(2026, 11, 9, 10, 0, 0, TimeSpan.Zero), true)
    {
        Forms = [new("conversation", 12)],
        Replicas = new BatchDetailScreen.ReplicaCount(3, 1),
    };

    [Fact]
    public async Task TheStateIsAMarkUnderTheTitleAndTheReviewComesBeforeTheCounts()
    {
        var page = await RenderAsync(Accepted);

        ScreenPattern.HasNoLead(page);
        Assert.Matches(new Regex(@"</h1>\s*<p class=""status""><span class=""mark mark--good"">", RegexOptions.None, TimeSpan.FromSeconds(1)), page);
        Assert.InRange(page.IndexOf("id=\"revisar-amostra\"", StringComparison.Ordinal), 0, page.IndexOf("<h2", StringComparison.Ordinal));
        Assert.Equal(1, Regex.Count(page, "button--primary", RegexOptions.None, TimeSpan.FromSeconds(1)));
        Assert.Equal(0, ScreenPattern.Panels(page));
    }

    [Fact]
    public async Task WhoSentAndWhenAndTheRulesAreFolded()
    {
        var page = await RenderAsync(Accepted with { StepsVersion = "zqx-v1", Steps = [new("destinos", 1, 1)], Items = 1, VersionedItems = 1, WithheldItems = 1 });

        ScreenPattern.IsFoldedUnder(page, "Quem enviou e quando", "zqx-ana");
        Assert.DoesNotContain("<dt>Enviado por</dt>", page, StringComparison.Ordinal);
        ScreenPattern.IsFolded(page, "Nenhum texto do material aparece aqui.");
        ScreenPattern.IsFolded(page, "Nada replicado é removido nem fundido: cada réplica fica marcada e aponta para a primeira ocorrência.");
        ScreenPattern.IsFolded(page, BatchDetailTexts.StepsNote);
        ScreenPattern.IsFolded(page, BatchDetailTexts.WithheldNote);
        ScreenPattern.IsFolded(page, BatchDetailTexts.CountNote);
    }

    [Fact]
    public async Task TheDeclaredLossIsAFactOfTheBatchAndNotANotice()
    {
        var page = await RenderAsync(Accepted with { Accommodation = new BatchDetailScreen.Accommodated("conversation", "document", 12, ["author"]) });

        Assert.DoesNotContain("class=\"notice", page, StringComparison.Ordinal);
        Assert.Contains("O material veio como uma conversa e foi acomodado como um documento, em 12 itens.", page, StringComparison.Ordinal);
    }

    private static Task<string> RenderAsync(BatchDetailScreen.Detail batch) =>
        ScreenPattern.RenderAsync(typeof(BatchDetailScreen), new Dictionary<string, object?> { ["Batch"] = batch, ["ListAddress"] = "/lotes" });
}
