using Core.Persistence.Content.Rerun;
using Core.Persistence.Tests.Fixtures;
using static Core.Host.Tests.ConversationRerun;

namespace Core.Host.Tests;

/// <summary>
/// Proof of the marker of a person in a rerun of a conversation whose steps in force repair the letters of the name in one message (issue 1001): one message holds the name as read
/// in the wrong encoding, the other as written, the service puts both in one group, and the person comes back where the steps of the submission forgot it. Each message is shown by
/// its outcome, its refusal and its markers, so that a failure tells what the rerun gave each.
/// </summary>
public sealed class RerunConversationEncodingProofTests
{
    // The UTF-8 bytes of "ã" read as Windows-1252, which the repair of the encoding turns back into the name as written.
    private const string Misread = "ZqxbrÃ£o";

    private const string Written = "Zqxbrão";

    private static readonly (string, string)[] Forgotten = [(Misread, "PERSON"), (Written, "PERSON")];

    [DatabaseTheory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    public async Task PersonTheRerunBringsBackInBothMessagesGetsOneMarkerInEitherOrder(int first, int second)
    {
        await using var rerun = await CreateAsync(Table(PersonOf(Misread, 1), PersonOf(Written, 1)), [("ZQXANA", $"{Cut} {Misread} chegou"), ("ZQXBETO", $"{Cut} e {Written} saiu")], Forgotten);
        var holds = await rerun.HoldAllAsync();

        var results = new RerunResult[2];
        results[first] = await rerun.ResanitizeAsync(holds[first]);
        results[second] = await rerun.ResanitizeAsync(holds[second]);

        var shown = Shown(results, await rerun.TextsAsync());
        Assert.Equal([shown[0], shown[0]], shown);
        Assert.Matches("^Replaced\\|\\|PESSOA_[0-9]+$", shown[0]);
    }

    // The message the person comes back in reruns first, as the other one, whose steps in force repair its name, is read by its raw text; that one is rewritten by the repair.
    [DatabaseTheory]
    [InlineData($"{Cut} {Misread} chegou", $"e {Written} saiu", 0, "Identical")]
    [InlineData($"{Misread} chegou", $"{Cut} e {Written} saiu", 1, "Replaced")]
    public async Task PersonTheRerunBringsBackInOneMessageGetsTheMarkerTheOtherHolds(string text, string other, int cut, string kept)
    {
        await using var rerun = await CreateAsync(Table(PersonOf(Misread, 1), PersonOf(Written, 1)), [("ZQXANA", text), ("ZQXBETO", other)], Forgotten);
        var (before, holds) = (await rerun.TextsAsync(), await rerun.HoldAllAsync());
        var held = MarkerOf(before[1 - cut]);

        var results = new RerunResult[2];
        results[cut] = await rerun.ResanitizeAsync(holds[cut]);
        results[1 - cut] = await rerun.ResanitizeAsync(holds[1 - cut]);

        var expected = new string[2];
        expected[cut] = $"Replaced||{held}";
        expected[1 - cut] = $"{kept}||{held}";
        Assert.Equal(expected, Shown(results, await rerun.TextsAsync()));
    }

    /// <summary>Each message as the rerun left it: its outcome, its refusal and the markers its text holds, in the order the messages came in.</summary>
    private static string[] Shown(RerunResult[] results, string[] texts) =>
        [.. results.Zip(texts, (result, text) => $"{result.Outcome}|{result.Refusal}|{string.Join(',', MarkersOf(text))}")];
}
