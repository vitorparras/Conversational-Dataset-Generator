using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Core.Export.Writing;
using Core.Host.Tests;
using Core.Host.Tests.Privacy;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Tests.Support.Annotation;
using Core.Tests.Support.Custody;
using Core.Tests.Support.Net;
using DotNet.Testcontainers.Builders;

namespace Core.Tests.Integration.Hosts;

/// <summary>The built host and the real language service with no way out of the machine: the work goes from the batch to the file taken, and what is missing is said before any of it.</summary>
[Trait("Category", "Database")]
[Trait("Category", "RealService")]
public sealed class NetworkOffTests
{
    private const string Domain = "zqx-domain-a";
    private const string Administrator = "zqx-administracao";
    private const string First = "1";
    private const string Port = "5080";
    private const string Material = """
        {"formato":"cdg-conversa/1","mensagens":[
        {"id":"m1","remetente":"REMETENTE_A","instante":"2026-01-01T12:00:00Z","texto":"mande para zqxlote@exemplo.invalid quando puder"},
        {"id":"m2","remetente":"REMETENTE_B","instante":"2026-01-01T12:01:00Z","texto":"o prazo da entrega mudou"},
        {"id":"m3","remetente":"REMETENTE_A","instante":"2026-01-01T12:02:00Z","texto":"tudo certo por aqui"}]}
        """;

    private static readonly string[] Categories = ["zqx-cat-a", "zqx-cat-a1", "zqx-cat-b"];

    private static readonly string[] Limits =
        ["--Ingestion:ReviewSampleSize=3", $"--Export:MinimumItems={Domain}=2", $"--Export:MinimumPerCategory={Domain}=1", $"--Export:LargestRatio={Domain}=5"];

    private static string Chosen { get; } = $"zqx-{Guid.NewGuid():N}";
    private static string Service => $"--LanguageService:Executable={RealServiceGuard.Require(LanguageServiceInterpreter.Available)}";

    [DatabaseFact]
    public Task WholeFlowEndsWithTheNetworkOff() => WithNoWayOutAsync(withoutModel: false, async at =>
    {
        var before = await at.Host.LeavingAsync();
        await InstallAsync(at);
        using var handler = SharedTlsMaterial.PinnedHandler();
        (handler.AllowAutoRedirect, handler.UseCookies) = (false, false);
        using var client = new HttpClient(handler) { BaseAddress = new Uri($"https://{at.Address}:{Port}") };
        await ServeAsync(at);

        var file = await WorkAsync(at, client);

        Assert.Equal(before, await at.Host.LeavingAsync());
        AssertIsTheSet(file);
        await AssertStopsAsync(at.Host, "bash", "-c", "</dev/tcp/192.0.2.1/443");
        await AssertStopsAsync(at.Host, "getent", "ahosts", "zqx.example");
    });

    [DatabaseFact]
    public Task MissingResourceIsSaidAtTheStart() => WithNoWayOutAsync(withoutModel: true, async at =>
    {
        _ = await at.DoneAsync("owner", "migrate");

        var ended = await at.Host.RunAsync(at.Credential("app"), at.Serving);

        Assert.Equal(69, ended.ExitCode);
        Assert.Contains("LanguageService: o serviço encerrou com código 4 antes de responder", ended.Stdout + ended.Stderr, StringComparison.Ordinal);
        Assert.Contains("o modelo de português não pôde ser carregado", ended.Stdout + ended.Stderr, StringComparison.Ordinal);
    });

    /// <summary>A server and the host in one network with no way out, the model of the language service left out when asked.</summary>
    private static async Task WithNoWayOutAsync(bool withoutModel, Func<Installation, Task> act)
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "só Linux: contêiner sobre os programas da máquina");
        using var files = new CustodyFiles();
        var certificates = ServerCertificates.Issue();
        var model = Directory.EnumerateDirectories(Path.Combine(LanguageServiceInterpreter.ProjectFolder(), ".venv", "lib"), "pt_core_news_md-*", SearchOption.AllDirectories)
            .Single(folder => !folder.EndsWith(".dist-info", StringComparison.Ordinal));
        await using var network = new NetworkBuilder().WithCreateParameterModifier(asked => asked.Internal = true).Build();
        await using var server = await PostgresFixture.StartApartAsync(network, certificates, IsolatedHost.Password);
        await using var host = await IsolatedHost.StartAsync($"container:{server.Id}", withoutModel ? model : null);
        await act(new Installation(host, server.IpAddress, files.WriteText("root.crt", certificates.AuthorityPem), NewInstallationProcessTests.Custody(files)));
    }

    /// <summary>The documented path of a new installation, up to the submissions being open.</summary>
    private static async Task InstallAsync(Installation at)
    {
        _ = await at.DoneAsync("owner", "migrate");
        _ = await at.DoneAsync("owner", ["create-domain", $"--name={Domain}", $"--Taxonomy:Folder={TaxonomyFiles.Folder}", .. at.Custody]);
        _ = await at.DoneAsync("app", "create-person", $"--name={Administrator}", $"--function={PersonFunctions.Administration}", "--Installation:Kind=demonstracao", "--Passwords:WorkFactor=1");
        _ = await at.DoneAsync("app", ["submit-recovery-sample", "--domain", First, "--person", First, .. at.Serving]);
        var rehearsed = await at.DoneAsync("app", ["rehearse-recovery", .. at.Custody]);
        var receipt = rehearsed.Split('\n').Single(line => line.StartsWith("CDG-ENSAIO-1|", StringComparison.Ordinal)).Trim();
        _ = await at.DoneAsync("owner", ["record-recovery-test", $"--receipt={receipt}", .. at.Custody]);
    }

    /// <summary>Starts the host and waits for its port, asked from inside; one that ends before it says why.</summary>
    private static async Task ServeAsync(Installation at)
    {
        var serving = at.Host.RunAsync(at.Credential("app"), at.Serving);
        var heard = await at.Host.ExecAsync("timeout", "90", "bash", "-c", $"until </dev/tcp/127.0.0.1/{Port}; do sleep 1; done");
        Assert.True(heard.ExitCode == 0, serving.IsCompleted ? (await serving).Stdout + (await serving).Stderr : "The host did not open its port.");
    }

    /// <summary>The work of six people at the screens, from the batch sent to the file taken.</summary>
    private static async Task<byte[]> WorkAsync(Installation at, HttpClient client)
    {
        var administrator = await ScreenVisitor.EnterAsync(client, Administrator, IsolatedHost.Password);
        Task<ScreenVisitor> JoinAsync(string name, string function) => JoinedAsync(at, client, administrator, (name, function));
        var (curator, approver) = (await JoinAsync("zqx-curadoria-a", PersonFunctions.Curation), await JoinAsync("zqx-curadoria-b", PersonFunctions.Curation));
        var (reader, other) = (await JoinAsync("zqx-anotacao-a", PersonFunctions.Annotation), await JoinAsync("zqx-anotacao-b", PersonFunctions.Annotation));
        var (arbiter, evaluator) = (await JoinAsync("zqx-arbitragem", PersonFunctions.Arbitration), await JoinAsync("zqx-avaliacao", PersonFunctions.Evaluation));

        await ReviewAsync(curator);
        await OpenAsync(curator);
        await ReadAsync(reader, "baixo");
        await ReadAsync(other, "alto");
        var divergence = Assert.Single(await arbiter.FindAsync("/arbitragem", "href=\"(/arbitragem/[0-9]+)\""));
        _ = await arbiter.StepAsync(divergence, ("acao", "gravar"), ("decisao", "1"), ("motivo", "outro"));
        _ = await evaluator.StepAsync("/concordancia/medir", ("campanha", First));
        _ = await curator.StepAsync("/campanha/encerrar", ("campanha", First));
        _ = await evaluator.StepAsync("/parecer/emitir", ("campanha", First));

        _ = await curator.StepAsync("/exportacoes/nova", ("campanha", First), ("recebe", "zqx-recebe"), ("contrato", "zqx-contrato"), ("condicao", "restrita"));
        await approver.WaitAsync(async () => (await approver.StepAsync($"/exportacoes/{First}/aprovar")).EndsWith("?decidido", StringComparison.Ordinal), $"/exportacoes/{First}/aprovacao");
        var issued = await administrator.AskAsync("/custodia/selo/emitir");
        _ = await administrator.StepAsync("/custodia/selo/confirmar", ("selo-guardado", ScreenVisitor.Find(issued, "(CDG-SELO-[^<]+)<").Single()));
        _ = await curator.StepAsync($"/exportacoes/{First}/produzir");
        await curator.WaitAsync(async () => await curator.StatusAsync($"/exportacoes/{First}/entrega") == HttpStatusCode.OK, $"/exportacoes/{First}");
        using var taken = await curator.SendAsync(HttpMethod.Post, $"/exportacoes/{First}/retirar");
        Assert.Equal((HttpStatusCode.OK, "application/zip"), (taken.StatusCode, taken.Content.Headers.ContentType?.MediaType));
        return await taken.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Registers a person, grants the domain and has them choose a password of their own.</summary>
    private static async Task<ScreenVisitor> JoinedAsync(Installation at, HttpClient client, ScreenVisitor administrator, (string Name, string Function) who)
    {
        _ = await administrator.StepAsync("/pessoas/nova", ("nome", who.Name), ("função", who.Function), ("senha", IsolatedHost.Password));
        var until = DateTime.UtcNow.AddDays(30).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        _ = await at.DoneAsync(
            "owner", "grant-domain", "--person", who.Name, "--domain", Domain, "--function", who.Function, "--until", until, "--purpose", "zqx-ensaio", "--term", "zqx-termo");
        var newcomer = await ScreenVisitor.EnterAsync(client, who.Name, IsolatedHost.Password);
        _ = await newcomer.StepAsync("/minha-conta/senha", ("senha-atual", IsolatedHost.Password), ("senha-nova", Chosen), ("senha-repetida", Chosen));
        return await ScreenVisitor.EnterAsync(client, who.Name, Chosen);
    }

    /// <summary>Sends the material and approves its batch over the whole of it.</summary>
    private static async Task ReviewAsync(ScreenVisitor curator)
    {
        using var file = new ByteArrayContent(Encoding.UTF8.GetBytes(Material));
        using var form = new MultipartFormDataContent();
        var fields = new Dictionary<string, HttpContent>
        {
            ["domain"] = new StringContent(First),
            ["condition"] = new StringContent("restrita"),
            ["declaredForm"] = new StringContent("conversation"),
            ["sourceFormat"] = new StringContent("cdg-conversa/1"),
            ["originUnknown"] = new StringContent("true"),
        };
        foreach (var (name, value) in fields)
        {
            form.Add(value, name);
        }

        // The file goes last: the service stops reading the form at it.
        form.Add(file, "file", "conversa.json");

        var batch = await curator.StepAsync("/lotes/novo", form);
        string[] steps = ["amostra", "revisao/itens/1/revisado", "revisao/itens/2/revisado", "revisao/itens/3/revisado", "revisao/aprovar"];
        List<string> said = [];
        foreach (var step in steps)
        {
            said.Add((await curator.StepAsync($"{batch}/{step}")).Split('=')[^1]);
        }

        Assert.Equal(["sorteada", "revisado", "revisado", "revisado", "aprovado"], said);
    }

    /// <summary>Opens a campaign where the two annotators read every item, over what the page that reviews it shows.</summary>
    private static async Task OpenAsync(ScreenVisitor curator)
    {
        var readers = await curator.FindAsync("/campanha/nova", "name=\"quem\"[^>]* value=\"([0-9]+)\"");
        (string, string)[] typed =
        [
            ("forma", "conversation"), .. readers.Select(reader => ("quem", reader)), ("dupla", "100"), ("piso", "0,70"), ("volta", "0"), ("dias", "14"),
            ("divergencia", "categorias"), ("divergencia", "dimensoes"), ("sugestao", "nao"), ("termina", "todos-decididos"),
        ];
        var shown = await curator.AskAsync("/campanha/conferir", typed);
        (string, string)[] checkedToo =
            [.. typed, .. ((string[])["versao-conferida", "itens-conferidos"]).Select(name => (name, ScreenVisitor.Find(shown, $"name=\"{name}\" value=\"([^\"]*)\"").Single()))];
        _ = await curator.StepAsync("/campanha", checkedToo);
    }

    /// <summary>Reads each item into a category of its own; the value given is of the first item, where the two people part.</summary>
    private static async Task ReadAsync(ScreenVisitor reader, string first)
    {
        var items = await reader.FindAsync("/lista", "href=\"(/anotar/itens/[0-9]+)\"");
        Assert.Equal(Categories.Length, items.Count);
        foreach (var (item, category) in items.Order(StringComparer.Ordinal).Zip(Categories))
        {
            var opening = Assert.Single(await reader.FindAsync(item, "name=\"abertura\" value=\"([^\"]*)\""));
            _ = await reader.StepAsync(item, ("acao", "gravar"), ("abertura", opening), ("categoria", category), ("principal", category), ("eixo-zqx-eixo", category == Categories[0] ? first : "baixo"));
        }
    }

    /// <summary>The file is whole by its own digests, holds the three items and says the address of the material only as masked.</summary>
    private static void AssertIsTheSet(byte[] file)
    {
        using var archive = new ZipArchive(new MemoryStream(file));
        var contents = archive.Entries.ToDictionary(entry => entry.FullName, ContentOf, StringComparer.Ordinal);
        var summed = contents.Where(content => content.Key is not (DatasetManifest.Name or DatasetArchive.SumsName)).Select(content => $"{Convert.ToHexStringLower(SHA256.HashData(content.Value))}  {content.Key}\n");
        var items = Encoding.UTF8.GetString(contents[DatasetWriter.ItemsName]);

        Assert.Equal(string.Concat(summed), Encoding.UTF8.GetString(contents[DatasetArchive.SumsName]));
        Assert.Contains(DatasetManifest.Name, contents.Keys);
        Assert.Equal(Categories.Length, items.Count(letter => letter == '\n'));
        Assert.Contains("[contato] quando puder", items, StringComparison.Ordinal);
        Assert.DoesNotContain(contents, content => Encoding.UTF8.GetString(content.Value).Contains("zqxlote", StringComparison.Ordinal));
    }

    private static byte[] ContentOf(ZipArchiveEntry entry)
    {
        using var content = entry.Open();
        using var copy = new MemoryStream();
        content.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>What tries to leave fails, and the count tells it, so that a count that stands still is of a network nothing left by.</summary>
    private static async Task AssertStopsAsync(IsolatedHost host, params string[] command)
    {
        var before = await host.LeavingAsync();
        Assert.NotEqual(0, (await host.ExecAsync(["timeout", "5", .. command])).ExitCode);
        Assert.True(await host.LeavingAsync() > before, $"{string.Join(' ', command)} was not counted.");
    }

    /// <summary>The host installed over the server beside it.</summary>
    private sealed record Installation(IsolatedHost Host, string Address, string Authority, string[] Custody)
    {
        internal string[] Serving { get; } = [.. NewInstallationProcessTests.Settings($"https://0.0.0.0:{Port}"), .. Custody, .. Limits, Service];

        internal string[] Credential(string role) =>
        [
            "CDG_Database__Host=127.0.0.1:5432", $"CDG_Database__RootCertificateFile={Authority}", "CDG_Database__Name=cdg", $"CDG_Database__Username={role}",
            $"CDG_Database__Password={IsolatedHost.Password}",
        ];

        /// <summary>Runs a command of the host to its end and gives what it said.</summary>
        internal async Task<string> DoneAsync(string role, params string[] arguments)
        {
            var ended = await Host.RunAsync(Credential(role), arguments);
            Assert.True(ended.ExitCode == 0, $"error {ended.ExitCode} of {arguments[0]}: {ended.Stdout}{ended.Stderr}");
            return ended.Stdout;
        }
    }
}
