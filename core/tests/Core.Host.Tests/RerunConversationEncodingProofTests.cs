using Core.Boundary.Text;
using Core.Ingestion.Sanitizing;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Tests.Fixtures;
using static Core.Host.Tests.ConversationRerun;

namespace Core.Host.Tests;

/// <summary>
/// Proof of the marker of a person in a rerun of a conversation whose steps in force repair the letters of the name in one message (issue 1001): one message holds the name as read
/// in the wrong encoding, the other as written, and the person comes back where the steps of the submission forgot it. Each message is shown by its outcome, its refusal and its
/// markers, so that a failure tells what the rerun gave each.
/// </summary>
[Trait("Category", "Database")]
public sealed class RerunConversationEncodingProofTests
{
    // The UTF-8 bytes of "ã" read as Windows-1252, which the repair of the encoding turns back into the name as written.
    private const string Misread = "ZqxbrÃ£o";

    private const string Written = "Zqxbrão";

    private static readonly (string, string)[] Forgotten = [(Misread, "PERSON"), (Written, "PERSON")];

    [Fact]
    public void StepsInForceRepairTheNameReadInTheWrongEncoding()
    {
        var produced = new SanitizationRerun(new Sanitizer(CompositionRoot.StepsOf(), new TextBoundaries())).Rerun(Misread, [], null);

        Assert.Equal(Written, produced.Result.Sanitized!.Text);
    }

    // The service may put the two spellings in one group or in two.
    [DatabaseTheory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(0, 2)]
    [InlineData(1, 2)]
    public async Task PersonTheRerunBringsBackInBothMessagesGetsOneMarkerInEitherOrder(int first, int writtenGroup)
    {
        await using var rerun = await CreateAsync(
            Table(PersonOf(Misread, 1), PersonOf(Written, writtenGroup)), [("ZQXANA", $"{Cut} {Misread} chegou"), ("ZQXBETO", $"{Cut} e {Written} saiu")], Forgotten);
        var before = await rerun.TextsAsync();

        var shown = await RerunFromAsync(rerun, first);

        Assert.All(before, text => Assert.Empty(MarkersOf(text)));
        Assert.Equal([shown[0], shown[0]], shown);
        Assert.Matches(@"^Replaced\|\|PESSOA_[0-9]+$", shown[0]);
    }

    // The service groups the full name, repaired in one message, with the first name of the other.
    [DatabaseTheory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task PersonWithTheFullNameRepairedInOneMessageGetsOneMarkerInEitherOrder(int first)
    {
        const string FullName = $"{Misread} Zqxli";
        await using var rerun = await CreateAsync(
            Table(PersonOf(FullName, 1), PersonOf(Written, 1)), [("ZQXANA", $"{Cut} {FullName} chegou"), ("ZQXBETO", $"{Cut} e {Written} saiu")], (FullName, "PERSON"), (Written, "PERSON"));

        var shown = await RerunFromAsync(rerun, first);

        Assert.Equal([shown[0], shown[0]], shown);
        Assert.Matches(@"^Replaced\|\|PESSOA_[0-9]+$", shown[0]);
    }

    // The message that kept the person is rewritten when the repair changes the name its sanitized text holds.
    [DatabaseTheory]
    [InlineData(0, 0, 1)]
    [InlineData(0, 1, 1)]
    [InlineData(1, 0, 1)]
    [InlineData(1, 1, 1)]
    [InlineData(0, 0, 2)]
    [InlineData(0, 1, 2)]
    [InlineData(1, 0, 2)]
    [InlineData(1, 1, 2)]
    public async Task PersonTheRerunBringsBackInOneMessageGetsTheMarkerTheOtherHolds(int cut, int first, int writtenGroup)
    {
        var kept = cut == 0 ? "Identical" : "Replaced";
        string[] texts = [$"{Misread} chegou", $"e {Written} saiu"];
        texts[cut] = $"{Cut} {texts[cut]}";
        await using var rerun = await CreateAsync(Table(PersonOf(Misread, 1), PersonOf(Written, writtenGroup)), [("ZQXANA", texts[0]), ("ZQXBETO", texts[1])], Forgotten);
        var held = MarkerOf((await rerun.TextsAsync())[1 - cut]);

        var shown = await RerunFromAsync(rerun, first);

        var expected = new string[2];
        expected[cut] = $"Replaced||{held}";
        expected[1 - cut] = $"{kept}||{held}";
        Assert.Equal(expected, shown);
    }

    /// <summary>Reruns the two messages from the one given, and shows each, in the order they came in: its outcome, its refusal and the markers its text holds.</summary>
    private static async Task<string[]> RerunFromAsync(ConversationRerun rerun, int first)
    {
        var holds = await rerun.HoldAllAsync();
        var results = new RerunResult[2];
        results[first] = await rerun.ResanitizeAsync(holds[first]);
        results[1 - first] = await rerun.ResanitizeAsync(holds[1 - first]);
        return [.. results.Zip(await rerun.TextsAsync(), (result, text) => $"{result.Outcome}|{result.Refusal}|{string.Join(',', MarkersOf(text))}")];
    }
}
