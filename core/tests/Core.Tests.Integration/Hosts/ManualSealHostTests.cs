using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Core.Persistence.Custody.Verification;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;

namespace Core.Tests.Integration.Hosts;

/// <summary>
/// The seal of the manual situation at the built host over a real database (issue #62, part B2b), through the screen of the seal: issuing the seal writes nothing, confirming it records the
/// event in the name of the person of the session and only for a seal the chain has, a seal altered or of a sequence the chain does not have comes back beside the field with the reason and
/// nothing written, the screen offers neither in the situations that send the seal themselves, a body above the limit is 413 on both routes that receive a seal, and the status carries the
/// warning of the manual situation only (the ages of 8 and 6 days are in SealAgeTests and SealWarningTests).
/// </summary>
[Trait("Category", "Database")]
public sealed class ManualSealHostTests
{
    private const string Installation = "11111111-1111-4111-8111-111111111111";
    private const string Issue = "/custodia/selo/emitir";
    private const string Confirm = "/custodia/selo/confirmar";
    private const string ConfirmedPage = "^/custodia/selo\\?registrado=[0-9a-f]{64}$";
    private const string Verify = "/custody/verification";
    private const string Count = "SELECT count(*) FROM public.custody_event";
    private const string Recorded = "SELECT count(*) FROM public.custody_event WHERE step = 'seal_recorded'";
    private const string NotOfTheChain = "O selo não é desta cadeia";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);
    private static readonly Regex IssuedText = new("<textarea id=\"selo-texto\"[^>]*>([^<]*)</textarea>", RegexOptions.None, TimeSpan.FromSeconds(1));
    private static readonly Regex RefusalBesideTheField = new("<p id=\"selo-guardado-erro\"[^>]*>([^<]*)</p>", RegexOptions.None, TimeSpan.FromSeconds(1));

    [DatabaseFact]
    public async Task TheSealIssuedThenConfirmedRecordsTheEventInTheNameOfThePersonAndTheChainVerifiesAndTheSealHolds()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await StartedAsync(new HostSetup { Function = PersonFunctions.Administration }, cancellationToken);
        var before = await host.NumberAsSuperuserAsync(Count, cancellationToken);

        var issued = await IssueAsync(host, cancellationToken);
        var afterIssue = await host.NumberAsSuperuserAsync(Count, cancellationToken);
        using var confirmed = await ConfirmAsync(host, issued, cancellationToken);

        Assert.Equal(before, afterIssue);
        AssertConfirmed(confirmed);
        Assert.Equal(1L, await host.NumberAsSuperuserAsync(Recorded, cancellationToken));
        Assert.Equal(
            1L,
            await host.NumberAsSuperuserAsync(
                "SELECT count(*) FROM public.custody_event e JOIN public.person p ON p.id = e.actor_person_id WHERE e.step = 'seal_recorded' AND NOT e.actor_system", cancellationToken));
        var shown = await VerifyAsync(host, issued, cancellationToken);
        Assert.Equal((true, true), (shown.GetProperty("passed").GetBoolean(), shown.GetProperty("seal").GetProperty("holds").GetBoolean()));
    }

    [DatabaseFact]
    public async Task TheSealIssuedCarriesTheIdentifierDeclaredAndOneOfAnotherInstallationIsToldSoWithNoFailureRecorded()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await StartedAsync(new HostSetup { Function = PersonFunctions.Administration }, cancellationToken);
        var issued = await IssueAsync(host, cancellationToken);
        var body = issued[..issued.LastIndexOf('|')].Replace(Installation, "22222222-2222-4222-8222-222222222222", StringComparison.Ordinal);
        var other = $"{body}|{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(body)).AsSpan(0, 4))}";

        var shown = await VerifyAsync(host, other, cancellationToken);

        Assert.Equal(Installation, ChainSeal.Read(issued).Seal!.Installation);
        Assert.Equal((true, "OtherInstallation"), (shown.GetProperty("passed").GetBoolean(), shown.GetProperty("seal").GetProperty("outcome").GetString()));
        Assert.Equal(0L, await host.NumberAsSuperuserAsync("SELECT count(*) FROM public.custody_event WHERE reason = 'verification_failed'", cancellationToken));
    }

    [DatabaseTheory]
    [InlineData(1, "22222222-2222-4222-8222-222222222222", "OtherInstallation", "O selo é de outra instalação")]
    [InlineData(5, "00000000", "NotAuthentic", "O selo não é autêntico")]
    public async Task ASealOfAnotherOriginIsRefusedBesideTheFieldWithTheWordsAndTheWarningOfTheVerificationAndNothingIsWritten(int field, string value, string outcome, string words)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await StartedAsync(new HostSetup { Function = PersonFunctions.Administration, WithLogFile = true }, cancellationToken);
        var parts = (await IssueAsync(host, cancellationToken)).Split('|');
        parts[field] = value;
        var body = string.Join('|', parts[..^1]);
        var before = await host.NumberAsSuperuserAsync(Count, cancellationToken);

        using var refused = await ConfirmAsync(host, $"{body}|{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(body)).AsSpan(0, 4))}", cancellationToken);

        Assert.StartsWith(words, await RefusalAsync(refused, cancellationToken), StringComparison.Ordinal);
        Assert.Equal(before, await host.NumberAsSuperuserAsync(Count, cancellationToken));
        Assert.Matches(new Regex($@"WARN  \S+\[338\] .*selo não comparado \({outcome}\)", RegexOptions.None, TimeSpan.FromSeconds(1)), host.LogText);
    }

    [DatabaseFact]
    public async Task TheSameSealConfirmedTwiceIsConfirmedBothTimesWithTheOneRecord()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await StartedAsync(new HostSetup { Function = PersonFunctions.Administration }, cancellationToken);
        var issued = await IssueAsync(host, cancellationToken);

        using var first = await ConfirmAsync(host, issued, cancellationToken);
        using var again = await ConfirmAsync(host, issued, cancellationToken);

        AssertConfirmed(first);
        AssertConfirmed(again);
        Assert.Equal(1L, await host.NumberAsSuperuserAsync(Recorded, cancellationToken));
    }

    [DatabaseFact]
    public async Task TheSameSealConfirmedTwiceAtOnceIsConfirmedBothTimesWithTheOneRecord()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await StartedAsync(new HostSetup { Function = PersonFunctions.Administration }, cancellationToken);
        var issued = await IssueAsync(host, cancellationToken);

        var both = await Task.WhenAll(ConfirmAsync(host, issued, cancellationToken), ConfirmAsync(host, issued, cancellationToken));

        using var first = both[0];
        using var second = both[1];
        AssertConfirmed(first);
        AssertConfirmed(second);
        Assert.Equal(1L, await host.NumberAsSuperuserAsync(Recorded, cancellationToken));
    }

    [DatabaseFact]
    public async Task ASealAlteredIsRefusedBesideTheFieldWithTheReasonAndNothingIsWritten()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await StartedAsync(new HostSetup { Function = PersonFunctions.Administration }, cancellationToken);
        var altered = ChainSeal.Of(DateTimeOffset.UtcNow, ChainSealCount(await IssueAsync(host, cancellationToken)), new byte[32]).ToText();
        var before = await host.NumberAsSuperuserAsync(Count, cancellationToken);

        using var refused = await ConfirmAsync(host, altered, cancellationToken);

        Assert.StartsWith(NotOfTheChain, await RefusalAsync(refused, cancellationToken), StringComparison.Ordinal);
        Assert.Equal(before, await host.NumberAsSuperuserAsync(Count, cancellationToken));
    }

    [DatabaseFact]
    public async Task ASealOfASequenceTheChainDoesNotHaveIsRefusedBesideTheFieldWithTheReasonAndNothingIsWritten()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await StartedAsync(new HostSetup { Function = PersonFunctions.Administration }, cancellationToken);
        var last = await host.NumberAsSuperuserAsync("SELECT max(sequence) FROM public.custody_event", cancellationToken);
        var before = await host.NumberAsSuperuserAsync(Count, cancellationToken);

        using var refused = await ConfirmAsync(host, ChainSeal.Of(DateTimeOffset.UtcNow, last + 500, new byte[32]).ToText(), cancellationToken);

        Assert.StartsWith(NotOfTheChain, await RefusalAsync(refused, cancellationToken), StringComparison.Ordinal);
        Assert.Equal(before, await host.NumberAsSuperuserAsync(Count, cancellationToken));
    }

    [DatabaseTheory]
    [InlineData("", "O texto do selo está vazio")]
    [InlineData("zqx", "O texto não é um selo")]
    public async Task ATextThatIsNotASealIsRefusedBesideTheFieldWithTheReasonAndNothingIsWritten(string text, string words)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await StartedAsync(new HostSetup { Function = PersonFunctions.Administration }, cancellationToken);
        var before = await host.NumberAsSuperuserAsync(Count, cancellationToken);

        using var refused = await ConfirmAsync(host, text, cancellationToken);

        Assert.StartsWith(words, await RefusalAsync(refused, cancellationToken), StringComparison.Ordinal);
        Assert.Equal(before, await host.NumberAsSuperuserAsync(Count, cancellationToken));
    }

    [DatabaseFact]
    public async Task TheRetiredRoutesOfTheSealAre404ForASessionThatReachesTheScreenOfTheSeal()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await StartedAsync(new HostSetup { Function = PersonFunctions.Administration }, cancellationToken);

        using var screen = await host.GetAsync("/custodia/selo", cancellationToken);
        using var issue = await host.GetAsync("/custody/seal", cancellationToken);
        using var confirm = await host.PostAsync("/custody/seal/confirmation", Body(ChainSeal.Of(DateTimeOffset.UtcNow, 1, new byte[32]).ToText()), cancellationToken);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.NotFound, HttpStatusCode.NotFound), (screen.StatusCode, issue.StatusCode, confirm.StatusCode));
    }

    [DatabaseTheory]
    [InlineData("External")]
    [InlineData("Internal")]
    public async Task TheSituationsThatSendTheSealThemselvesNeitherIssueNorConfirmAndWriteNothing(string situation)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var setup = new HostSetup { Function = PersonFunctions.Administration, Arguments = [$"--Custody:SealSituation={situation}", "--Custody:SealDestination=https://zqx-vault.example.test/selos"] };
        await using var host = await StartedAsync(setup, cancellationToken);
        var before = await host.NumberAsSuperuserAsync(Count, cancellationToken);

        using var issue = await IssuePageAsync(host, cancellationToken);
        using var confirm = await ConfirmAsync(host, ChainSeal.Of(DateTimeOffset.UtcNow, 1, new byte[32]).ToText(), cancellationToken);

        foreach (var answer in new[] { issue, confirm })
        {
            var page = await answer.Content.ReadAsStringAsync(cancellationToken);
            Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
            Assert.Contains("o núcleo envia o selo sozinho", page, StringComparison.Ordinal);
            Assert.DoesNotContain("CDG-SELO", page, StringComparison.Ordinal);
        }

        Assert.Equal(before, await host.NumberAsSuperuserAsync(Count, cancellationToken));
    }

    [DatabaseTheory]
    [InlineData(Confirm)]
    [InlineData(Verify)]
    public async Task ABodyAboveTheLimitIsRefusedWith413OnBothRoutesThatReceiveASeal(string route)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await StartedAsync(new HostSetup { Function = PersonFunctions.Administration }, cancellationToken);
        var before = await host.NumberAsSuperuserAsync(Count, cancellationToken);

        using var refused = await host.PostAsync(route, Body(new string('z', 4096)), cancellationToken);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, refused.StatusCode);
        Assert.Equal(before, await host.NumberAsSuperuserAsync(Count, cancellationToken));
    }

    [DatabaseFact]
    public async Task TheVerificationWarnsWhenNoSealWasEverRecordedAndStopsWarningOnceOneIsRecorded()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await StartedAsync(new HostSetup { Function = PersonFunctions.Administration }, cancellationToken);
        var none = await ReadAsync(host, cancellationToken);
        using var confirmed = await ConfirmAsync(host, await IssueAsync(host, cancellationToken), cancellationToken);
        var recent = await ReadAsync(host, cancellationToken);

        Assert.Contains("Nenhum selo", none.GetProperty("warning").GetString(), StringComparison.Ordinal);
        AssertConfirmed(confirmed);
        Assert.Equal(JsonValueKind.Null, recent.GetProperty("warning").ValueKind);
    }

    private static long ChainSealCount(string seal) => ChainSeal.Read(seal).Seal!.Events;

    [DatabaseTheory]
    [InlineData("Manual", true)]
    [InlineData("External", false)]
    public async Task TheStatusCarriesOnlyTheWarningOfTheManualSituationAndNeverTheDateOrTheSeal(string situation, bool warns)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        IReadOnlyList<string> arguments = situation == "Manual" ? [] : ["--Custody:SealSituation=External", "--Custody:SealDestination=https://zqx-vault.example.test/selos"];
        var setup = new HostSetup { Function = PersonFunctions.Administration, Arguments = arguments };
        await using var host = await StartedAsync(setup, cancellationToken);

        var status = await StatusAsync(host, cancellationToken);

        Assert.Equal(warns, status.GetProperty("sealWarning").ValueKind == JsonValueKind.String);
        Assert.DoesNotContain("lastSeal", status.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("CDG-SELO", status.ToString(), StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task TheStatusStopsWarningAsSoonAsTheSealIsConfirmed()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await StartedAsync(new HostSetup { Function = PersonFunctions.Administration }, cancellationToken);
        var before = await StatusAsync(host, cancellationToken);

        using var confirmed = await ConfirmAsync(host, await IssueAsync(host, cancellationToken), cancellationToken);
        var after = await StatusAsync(host, cancellationToken);

        AssertConfirmed(confirmed);
        Assert.Equal((JsonValueKind.String, JsonValueKind.Null), (before.GetProperty("sealWarning").ValueKind, after.GetProperty("sealWarning").ValueKind));
    }

    private static async Task<JsonElement> StatusAsync(AuthenticatedHost host, CancellationToken cancellationToken)
    {
        using var response = await host.GetAsync("/status", cancellationToken);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return body.RootElement.Clone();
    }

    private static string Body(string seal) => JsonSerializer.Serialize(new { seal });

    /// <summary>The seal kept, posted as the form of the screen sends it; a record done is followed to the screen that says so.</summary>
    private static async Task<HttpResponseMessage> ConfirmAsync(AuthenticatedHost host, string seal, CancellationToken cancellationToken)
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["selo-guardado"] = seal });
        return await host.PostContentAsync(Confirm, form, cancellationToken);
    }

    private static void AssertConfirmed(HttpResponseMessage confirmed)
    {
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        Assert.Matches(ConfirmedPage, confirmed.RequestMessage!.RequestUri!.PathAndQuery);
    }

    /// <summary>The reason the screen writes beside the field of the seal kept, on the page that refused it and did not leave the screen.</summary>
    private static async Task<string> RefusalAsync(HttpResponseMessage refused, CancellationToken cancellationToken)
    {
        var page = await refused.Content.ReadAsStringAsync(cancellationToken);
        var reason = RefusalBesideTheField.Match(page);
        Assert.Equal((HttpStatusCode.OK, Confirm, true), (refused.StatusCode, refused.RequestMessage!.RequestUri!.PathAndQuery, reason.Success));
        return WebUtility.HtmlDecode(reason.Groups[1].Value);
    }

    private static async Task<HttpResponseMessage> IssuePageAsync(AuthenticatedHost host, CancellationToken cancellationToken)
    {
        using var empty = new FormUrlEncodedContent([]);
        return await host.PostContentAsync(Issue, empty, cancellationToken);
    }

    private static async Task<string> IssueAsync(AuthenticatedHost host, CancellationToken cancellationToken)
    {
        using var response = await IssuePageAsync(host, cancellationToken);
        var issued = IssuedText.Match(await response.Content.ReadAsStringAsync(cancellationToken));
        Assert.Equal((HttpStatusCode.OK, true), (response.StatusCode, issued.Success));
        return WebUtility.HtmlDecode(issued.Groups[1].Value);
    }

    private static async Task<JsonElement> VerifyAsync(AuthenticatedHost host, string seal, CancellationToken cancellationToken)
    {
        using var response = await host.PostAsync(Verify, Body(seal), cancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return body.RootElement.Clone();
    }

    private static async Task<JsonElement> ReadAsync(AuthenticatedHost host, CancellationToken cancellationToken)
    {
        using var response = await host.GetAsync(Verify, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return body.RootElement.Clone();
    }

    private static async Task<AuthenticatedHost> StartedAsync(HostSetup setup, CancellationToken cancellationToken)
    {
        var host = await AuthenticatedHost.StartAsync(setup with { Function = PersonFunctions.Administration }, cancellationToken);
        var until = DateTimeOffset.UtcNow + Patience;
        while ((await ReadAsync(host, cancellationToken)).GetProperty("last").ValueKind != JsonValueKind.Object)
        {
            Assert.True(DateTimeOffset.UtcNow < until, "The host never recorded its first verification.");
            await Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken);
        }

        return host;
    }
}
