using System.Diagnostics;
using System.Text;
using Core.Persistence.Custody;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Persistence.Recovery;
using Core.Persistence.Tests.Fixtures;
using Core.Tests.Support.Annotation;
using Core.Tests.Support.Audit;
using Core.Tests.Support.Custody;
using Core.Tests.Support.Harness;
using Core.Tests.Support.Net;
using Npgsql;

namespace Core.Tests.Integration.Hosts;

/// <summary>
/// The documented path of a new installation (issue 862, operacao/057), each step by the built host as its own process over a migrated database nobody prepared by hand: domain, person, synthetic
/// sample, copy, load in a clean database, rehearsal and record, after which the door of the ingestion is open.
/// </summary>
[Trait("Category", "Database")]
public sealed class NewInstallationProcessTests
{
    private const string Password = "ZQX-first-password-8620";
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(120);

    [DatabaseFact]
    public async Task ANewInstallationReachesTheOpenDoorByTheCommandsAlone()
    {
        await using var production = await ScratchDatabase.MigratedAsync();
        await using var clean = await ScratchDatabase.MigratedAsync();
        using var files = new CustodyFiles();
        var custody = Custody(files);
        var copy = Path.Combine(files.Directory, "copia");
        _ = await DoneAsync(production.OwnerConnectionString, ["create-domain", "--name=zqx-domain-a", $"--Taxonomy:Folder={TaxonomyFiles.Folder}", .. custody]);
        _ = await DoneAsync(
            production.AppConnectionString, ["create-person", "--name=zqx-first-person", "--function=Administração técnica", "--Installation:Kind=demonstracao", "--Passwords:WorkFactor=1"]);
        var person = await SecondPersonAsync(production);

        var (refusedExit, refusedWords) = await RunAsync(production.AppConnectionString, ["submit-recovery-sample", "--domain", "1", "--person", "99", .. Service(), .. custody]);
        var sample = await DoneAsync(production.AppConnectionString, ["submit-recovery-sample", "--domain", "1", "--person", $"{person}", .. Service(), .. custody]);
        var copied = await DoneAsync(production.OwnerConnectionString, ["copy-data", "--to", copy]);
        var tip = copied.Split('\n').Single(line => line.StartsWith("restore-load ", StringComparison.Ordinal)).Trim().Split(' ');
        _ = await DoneAsync(clean.AppConnectionString, ["restore-load", copy, tip[^2], tip[^1]]);
        var rehearsed = await DoneAsync(clean.AppConnectionString, ["rehearse-recovery", .. custody]);
        var receipt = rehearsed.Split('\n').Single(line => line.StartsWith("CDG-ENSAIO-1|", StringComparison.Ordinal)).Trim();
        var before = await TestedAsync(production);
        _ = await DoneAsync(production.OwnerConnectionString, ["record-recovery-test", $"--receipt={receipt}", .. custody]);

        Assert.Equal((29, true), (refusedExit, refusedWords.Contains("a pessoa não existe", StringComparison.Ordinal)));
        // The refused run before it spends a batch number, so only the acceptance is told, not which batch.
        Assert.Contains("amostra sintética gravada no lote", sample, StringComparison.Ordinal);
        var counts = RecoveryReceipt.Read(receipt).Receipt!.Counts;
        Assert.Equal((2, true, 0), (counts.Raw, counts.Maps > 0, counts.Failed));
        Assert.Equal((false, true), (before, await TestedAsync(production)));
    }

    private static async Task<bool> TestedAsync(ScratchDatabase database)
    {
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        return (await RecoveryGate.StatusAsync(source, TestContext.Current.CancellationToken)).Tested;
    }

    /// <summary>A person after the first, so that the sample names a person whose id is not the domain's.</summary>
    private static async Task<long> SecondPersonAsync(ScratchDatabase database)
    {
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        var made = await new PersonRegistry(source).CreateAsync(new NewPerson("zqx-second-person", "Administração técnica"), CustodyAuthor.System, TestContext.Current.CancellationToken);
        Assert.Equal(2, made.PersonId);
        return made.PersonId!.Value;
    }

    /// <summary>The files of the custody of the first domain.</summary>
    internal static string[] Custody(CustodyFiles files) =>
    [
        $"--MasterKey:File={files.Write("key", Encoding.ASCII.GetBytes(Convert.ToBase64String(CustodyFiles.SyntheticKey()) + "\n"))}",
        $"--MasterKey:LabelsFile={files.WriteText("labels", string.Concat(DomainCreation.LabelsOf(1).Select(label => label + "\n")))}",
        $"--MasterKey:EpochsFile={files.WriteText("epochs", CustodyFiles.EpochLine)}",
    ];

    /// <summary>The configuration the service starts with, which the sample takes too; its port is never opened.</summary>
    private static string[] Service() => [.. Settings("https://127.0.0.1:5080"), "--Recognizer:Kind=fake", "--LanguageService:Executable=zqx-never-started-7731"];

    /// <summary>What every start declares, but for the service that recognizes.</summary>
    internal static string[] Settings(string address) =>
    [
        $"--Host:Urls={address}",
        "--Installation:Kind=demonstracao",
        "--Passwords:WorkFactor=1",
        "--Passwords:ResetLinkLifetime=01:00:00",
        "--Passwords:ResetLinkAddress=https://cdg.example",
        "--Session:IdleTimeout=00:30:00",
        "--Session:AbsoluteTimeout=08:00:00",
        "--Grants:MaximumDays=90",
        "--Grants:NoticeLead=7",
        "--Annotation:DraftLifetime=7.00:00:00",
        "--Ingestion:Conditions=restrita,intermediaria,permissiva",
        "--Metrics:SmallSliceLimits=zqx-domain-a=5,zqx-domain-b=5",
        $"--Taxonomy:Folder={TaxonomyFiles.Folder}",
        "--Custody:VerificationInterval=00:05:00",
        "--Custody:SealSituation=Manual",
        "--Custody:InstallationId=11111111-1111-4111-8111-111111111111",
        $"--Tls:CertificateFile={SharedTlsMaterial.CertificatePath}",
        $"--Tls:KeyFile={SharedTlsMaterial.KeyPath}",
        $"--Audit:ServerLogDirectory={ServerLogFiles.Shared}",
        "--Audit:CompareInterval=01:00:00",
    ];

    /// <summary>Runs the host with the credential and the arguments, demands that it ended well and gives what it said.</summary>
    private static async Task<string> DoneAsync(string connectionString, string[] arguments)
    {
        var (exit, words) = await RunAsync(connectionString, arguments);
        Assert.True(exit == 0, $"error {exit} of {arguments[0]}: {words.ReplaceLineEndings(" ")}");
        return words;
    }

    /// <summary>Runs the host with the credential and the arguments and gives how it ended and what it said.</summary>
    private static async Task<(int Exit, string Words)> RunAsync(string connectionString, string[] arguments)
    {
        var database = new NpgsqlConnectionStringBuilder(connectionString);
        var info = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "Core.Host.exe" : "Core.Host"), arguments)
        {
            WorkingDirectory = AppContext.BaseDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        HostEnvironment.Clean(info.Environment);
        info.Environment["DOTNET_ENVIRONMENT"] = "Development";
        info.Environment["CDG_Database__Host"] = $"{database.Host}:{database.Port}";
        info.Environment["CDG_Database__RootCertificateFile"] = database.RootCertificate;
        info.Environment["CDG_Database__Name"] = database.Database;
        info.Environment["CDG_Database__Username"] = database.Username;
        info.Environment["CDG_Database__Password"] = database.Password;
        using var process = Process.Start(info) ?? throw new InvalidOperationException("The host process did not start.");
        await process.StandardInput.WriteLineAsync(Password);
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(Limit);
        await process.WaitForExitAsync(timeout.Token);
        return (process.ExitCode, await output + await error);
    }
}
