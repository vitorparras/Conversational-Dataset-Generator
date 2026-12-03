using System.Text.Json;
using Core.Boundary.Contracts;
using Core.Tests.Support.Net;

namespace Core.Boundary.Tests.Http;

/// <summary>
/// A whole item goes to the service in one request with every text and its author, and comes back with its groups only
/// when the validator accepts the answer whole (part F2 of the coreference slice).
/// </summary>
public sealed class HttpItemRecognizerTests : IDisposable
{
    private const int Hang = 60_000;

    private static readonly ItemAnalysisRequest Item = ContractFixture.ReadItemRequest("accepted/item-request.json");

    private readonly Recognition recognition = new();

    [Fact]
    public async Task OneRequestCarriesEveryTextOfTheItemWithItsAuthor()
    {
        using var service = FakeService.Answering(Reply.Fixture("accepted/item-response.json"));

        _ = await AskAsync(service.Port, Item);

        Assert.Equal(["GET /version", "POST /analyze-item"], service.Seen.Select(seen => $"{seen.Method} {seen.Path}"));
        Assert.True(ContractFixture.SameJson(ContractFixture.Text("accepted/item-request.json"), service.Seen[1].Body), service.Seen[1].Body);
    }

    [Fact]
    public async Task AnswerTheValidatorAcceptsIsAnAnalysisWithItsGroups()
    {
        using var service = FakeService.Answering(Reply.Fixture("accepted/item-response.json"));

        var outcome = await AskAsync(service.Port, Item);

        var expected = ContractFixture.ReadItemResponse("accepted/item-response.json");
        Assert.Equal(expected.Occurrences, outcome.Response!.Occurrences);
        Assert.Equal(expected.AuthorGroups, outcome.Response.AuthorGroups);
    }

    [Fact]
    public async Task AnswerWithoutGroupsIsMalformedResponse()
    {
        using var service = FakeService.Answering(Reply.Fixture("refused/item-response-without-groups.json"));

        var outcome = await AskAsync(service.Port, Item);

        Assert.Equal((null, UnavailabilityReason.MalformedResponse), (outcome.Response, outcome.Reason));
    }

    [Fact]
    public async Task AnswerWithAGroupOfMoreThanOneKindIsMalformedResponse()
    {
        const string mixed = /*lang=json,strict*/ """
            {"occurrences":[{"text_index":0,"start":2,"end":10,"kind":"PERSON","part_of_speech":"PROPN","syntactic_role":"nsubj","group":0},
                            {"text_index":1,"start":20,"end":28,"kind":"LOCATION","part_of_speech":"PROPN","syntactic_role":"obl","group":0}],
             "author_groups":[{"author":"ZQX-AUTOR-A","group":2},{"author":"ZQX-AUTOR-B","group":1}],"model_version":"zqx-model-2"}
            """;
        using var service = FakeService.Answering(Reply.Ok(mixed));

        var outcome = await AskAsync(service.Port, Item);

        Assert.Equal((null, UnavailabilityReason.MalformedResponse), (outcome.Response, outcome.Reason));
    }

    [Fact]
    public async Task ServiceDeclaringAnotherContractVersionIsNotSentTheItem()
    {
        using var service = FakeService.Answering(Reply.Version("1"), Reply.Fixture("accepted/item-response.json"));

        var outcome = await AskAsync(service.Port, Item);

        Assert.Equal(UnavailabilityReason.UnknownContractVersion, outcome.Reason);
        Assert.DoesNotContain(service.Seen, seen => seen.Path == "/analyze-item");
    }

    [Fact]
    public async Task AnalysisOfTheItemIsWrittenOnceWithTheReferenceAndTheCount()
    {
        using var service = FakeService.Answering(Reply.Fixture("accepted/item-response.json"));

        _ = await AskAsync(service.Port, Item);

        var line = Assert.Single(recognition.Log.Lines);
        Assert.Equal(("ZQX-REF-0908", "3"), (line.Fields["Reference"], line.Fields["Occurrences"]));
        Assert.DoesNotContain(recognition.Log.Lines, logged => logged.ToString().Contains("ZQX-AUTOR", StringComparison.Ordinal) || logged.ToString().Contains("ZQX-MARKER", StringComparison.Ordinal));
    }

    [Fact(Timeout = Hang)]
    public async Task ItemTheServiceNeverAnswersWithinTheLimitIsTimedOut()
    {
        using var service = FakeService.NeverAnalyzing();

        var outcome = await recognition.Of(service.Port, TimeSpan.FromMilliseconds(200)).RecognizeItemAsync(Item, TestContext.Current.CancellationToken);

        Assert.Equal((null, UnavailabilityReason.TimedOut), (outcome.Response, outcome.Reason));
    }

    [Fact]
    public async Task ItemSentToAPortWithNoListenerIsConnectionRefused()
    {
        using var closed = new ClosedPort();

        var outcome = await AskAsync(closed.Number, Item);

        Assert.Equal((null, UnavailabilityReason.ConnectionRefused), (outcome.Response, outcome.Reason));
    }

    [Fact(Timeout = Hang)]
    public async Task CallerCancellationOfAnItemIsThrownAndNotTurnedIntoAnOutcome()
    {
        using var service = FakeService.NeverAnalyzing();
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var recognizing = recognition.Of(service.Port, Recognition.Generous).RecognizeItemAsync(Item, caller.Token);

        await caller.CancelAsync();

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recognizing);
    }

    [Fact]
    public async Task MissingItemIsADefect()
    {
        var refusal = await Assert.ThrowsAsync<ArgumentNullException>(() => recognition.Of(1, Recognition.Generous).RecognizeItemAsync(null!, TestContext.Current.CancellationToken));

        Assert.Equal("request", refusal.ParamName);
    }

    [Fact]
    public void ItemRequestIsWrittenWithEveryTextInOrder()
    {
        var written = JsonSerializer.SerializeToElement(Item, ContractJson.Options);

        Assert.Equal(["ZQX-AUTOR-A", "ZQX-AUTOR-B", "ZQX-AUTOR-A"], written.GetProperty("texts").EnumerateArray().Select(text => text.GetProperty("author").GetString()));
    }

    public void Dispose() => recognition.Dispose();

    private Task<ItemRecognitionOutcome> AskAsync(int port, ItemAnalysisRequest request) =>
        recognition.Of(port, Recognition.Generous).RecognizeItemAsync(request, TestContext.Current.CancellationToken);
}
