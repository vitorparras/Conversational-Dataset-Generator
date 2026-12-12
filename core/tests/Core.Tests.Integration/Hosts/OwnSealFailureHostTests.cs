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
/// The seal of this installation against a chain that lost its end, at the built host over a real database (#558): the route says the failure was recorded, the chain records it with the motive
/// and the log tells it as an error; a seal of another installation, or one this master key does not give, is a warning in the log and records no failure, even counting past the chain.
/// </summary>
[Trait("Category", "Database")]
public sealed class OwnSealFailureHostTests
{
    // Serializable, and locked before its snapshot, so that an append of the verification running each second is wholly before the tampering or is refused and tried again:
    // read committed let an append that read the tip before the delete link to a deleted event, and the chain was broken instead of short.
    private const string Untrusted =
        "BEGIN ISOLATION LEVEL SERIALIZABLE; LOCK TABLE public.custody_event IN ACCESS EXCLUSIVE MODE; ALTER TABLE public.custody_event DISABLE TRIGGER custody_event_never_changed; ";
    private const string Trusted = "; ALTER TABLE public.custody_event ENABLE ALWAYS TRIGGER custody_event_never_changed; COMMIT";
    private const string OneSecond = "--Custody:VerificationInterval=00:00:01";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);
    private static readonly Regex IssuedText = new("<textarea id=\"selo-texto\"[^>]*>([^<]*)</textarea>", RegexOptions.None, TimeSpan.FromSeconds(1));

    [DatabaseFact]
    public async Task OwnSealOfAChainThatLostItsEndRecordsTheFailureWithTheMotiveAndSaysSo()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await StartedAsync(cancellationToken);
        var issued = await IssueAsync(host, cancellationToken);
        await host.RunAsSuperuserAsync($"{Untrusted}DELETE FROM public.custody_event WHERE sequence >= {ChainSeal.Read(issued).Seal!.Events}{Trusted}", cancellationToken);

        var shown = await VerifyAsync(host, issued, cancellationToken);

        Assert.Equal(
            (true, true, "CountBelowSealed"),
            (shown.GetProperty("passed").GetBoolean(), shown.GetProperty("blocked").GetBoolean(), shown.GetProperty("seal").GetProperty("outcome").GetString()));
        Assert.EndsWith("a escrita fica bloqueada até a restauração de uma cópia.", shown.GetProperty("seal").GetProperty("statement").GetString(), StringComparison.Ordinal);
        Assert.Equal(
            1L,
            await host.NumberAsSuperuserAsync(
                "SELECT count(*) FROM public.custody_event WHERE step = 'verify_chain' AND reason = 'verification_failed' AND reference LIKE 'requested-by/%/seal/count-below'",
                cancellationToken));
        await LogHasAsync(host, "NÃO CONFERE (CountBelowSealed)", cancellationToken);
        var last = (await ReadAsync(host, cancellationToken)).GetProperty("last");
        var asker = await host.NumberAsSuperuserAsync($"SELECT id FROM public.person WHERE name = '{host.Name}'", cancellationToken);
        Assert.Equal(
            ("CountBelowSealed", asker, host.Name),
            (last.GetProperty("sealFailure").GetString(), last.GetProperty("requestedBy").GetInt64(), last.GetProperty("requestedByName").GetString()));
    }

    [DatabaseFact]
    public async Task PeriodicVerificationAfterTheFailureWarnsThatWritingStaysBlockedInsteadOfSayingTheChainHolds()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await StartedAsync(cancellationToken, OneSecond);
        var issued = await IssueAsync(host, cancellationToken);
        await host.RunAsSuperuserAsync($"{Untrusted}DELETE FROM public.custody_event WHERE sequence >= {ChainSeal.Read(issued).Seal!.Events}{Trusted}", cancellationToken);
        var shown = await VerifyAsync(host, issued, cancellationToken);

        Assert.Equal((true, true), (shown.GetProperty("passed").GetBoolean(), shown.GetProperty("blocked").GetBoolean()));
        // The verification that records the failure already says writing is blocked; the periodic one is told by the refused verdict.
        await LogHasAsync(host, "PassedAfterFailure", cancellationToken);

        Assert.Matches(
            new Regex(@"WARN  \S+\[339\] .*os elos conferem, \d+ eventos lidos, mas a escrita segue bloqueada .*PassedAfterFailure", RegexOptions.None, TimeSpan.FromSeconds(1)),
            host.LogText);
    }

    [DatabaseTheory]
    [InlineData(1, "22222222-2222-4222-8222-222222222222", "OtherInstallation")]
    [InlineData(5, "00000000", "NotAuthentic")]
    public async Task SealOfAnotherOriginIsAWarningInTheLogAndNotAnErrorAndRecordsNoFailure(int field, string value, string outcome)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await StartedAsync(cancellationToken);
        var parts = (await IssueAsync(host, cancellationToken)).Split('|');
        parts[field] = value;
        parts[3] = "999999";
        var body = string.Join('|', parts[..^1]);

        var shown = await VerifyAsync(host, $"{body}|{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(body)).AsSpan(0, 4))}", cancellationToken);

        Assert.False(shown.GetProperty("blocked").GetBoolean());
        await LogHasAsync(host, $"selo não comparado ({outcome})", cancellationToken);
        Assert.Matches(new Regex($@"WARN  \S+\[338\] .*selo não comparado \({outcome}\)", RegexOptions.None, TimeSpan.FromSeconds(1)), host.LogText);
        Assert.DoesNotContain("NÃO CONFERE", host.LogText, StringComparison.Ordinal);
        Assert.Equal(0L, await host.NumberAsSuperuserAsync("SELECT count(*) FROM public.custody_event WHERE reason = 'verification_failed'", cancellationToken));
    }

    private static async Task<JsonElement> ReadAsync(AuthenticatedHost host, CancellationToken cancellationToken)
    {
        using var response = await host.GetAsync("/custody/verification", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return body.RootElement.Clone();
    }

    private static async Task<string> IssueAsync(AuthenticatedHost host, CancellationToken cancellationToken)
    {
        using var empty = new FormUrlEncodedContent([]);
        using var response = await host.PostContentAsync("/custodia/selo/emitir", empty, cancellationToken);
        var issued = IssuedText.Match(await response.Content.ReadAsStringAsync(cancellationToken));
        Assert.Equal((HttpStatusCode.OK, true), (response.StatusCode, issued.Success));
        return WebUtility.HtmlDecode(issued.Groups[1].Value);
    }

    private static async Task<JsonElement> VerifyAsync(AuthenticatedHost host, string seal, CancellationToken cancellationToken)
    {
        using var response = await host.PostAsync("/custody/verification", JsonSerializer.Serialize(new { seal }), cancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return body.RootElement.Clone();
    }

    private static async Task<AuthenticatedHost> StartedAsync(CancellationToken cancellationToken, params string[] arguments)
    {
        var host = await AuthenticatedHost.StartAsync(new HostSetup { Function = PersonFunctions.Administration, WithLogFile = true, Arguments = arguments }, cancellationToken);
        await LogHasAsync(host, "Verificação da cadeia de custódia: íntegra", cancellationToken);
        return host;
    }

    private static async Task LogHasAsync(AuthenticatedHost host, string text, CancellationToken cancellationToken)
    {
        var until = DateTimeOffset.UtcNow + Patience;
        while (!host.LogText.Contains(text, StringComparison.Ordinal))
        {
            Assert.True(DateTimeOffset.UtcNow < until, $"The log never held '{text}'; it holds: {host.LogText}");
            await Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken);
        }
    }
}
