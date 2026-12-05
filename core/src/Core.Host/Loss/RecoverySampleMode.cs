using System.Globalization;
using Core.Host.Domains;
using Core.Host.Submissions;
using Core.Persistence.Ingestion;
using Core.Platform.Startup;
using Npgsql;

namespace Core.Host.Loss;

/// <summary>
/// The mode asked for with <c>submit-recovery-sample --domain &lt;id&gt; --person &lt;id&gt;</c> (issue 862): the host is assembled with its own configuration, its port never opens, and the fixed
/// synthetic sample is submitted once, so that a new installation has something sealed for <c>rehearse-recovery</c> to open.
/// </summary>
internal static class RecoverySampleMode
{
    private const string Argument = "submit-recovery-sample";
    private const string DomainOption = "--domain";
    private const string AuthorOption = "--person";

    internal static bool Requested(string[] args) => args is [Argument, ..];

    /// <summary>Takes the two identifiers out of the arguments, assembles the host with the rest and submits the sample over it.</summary>
    /// <param name="args">The arguments, with the word of the mode first.</param>
    /// <param name="assemble">Assembles the host with the arguments of the configuration.</param>
    /// <param name="words">Where what was done and what was refused are told.</param>
    internal static async Task<HostLaunch> RunAsync(string[] args, Func<string[], Task<HostLaunch>> assemble, KeyLossMode.Words words)
    {
        var (domain, others) = DomainCreationMode.Split(args, DomainOption);
        var (person, rest) = DomainCreationMode.Split([Argument, .. others], AuthorOption);

        // A word left over, such as migrate, would make the host run that mode instead of the sample.
        if (IdOf(domain) is not { } domainId || IdOf(person) is not { } personId || rest is [[not '-', ..], ..])
        {
            await words.Error.WriteLineAsync($"{Argument} recusado: informe só o domínio e a pessoa, uma vez cada, e a configuração: {DomainOption} <id> {AuthorOption} <id>").ConfigureAwait(false);
            return HostLaunch.Ended(ExitCode.ConfigurationRefused);
        }

        var launch = await assemble(rest).ConfigureAwait(false);
        return await launch.OnceAsync(services => SubmitAsync(services.GetService<SubmissionServiceHolder>(), (domainId, personId), words)).ConfigureAwait(false);
    }

    /// <summary>The submission itself, over the service of the host; what it says has the batch or the code of what refused it, never content.</summary>
    internal static async Task<ExitCode> SubmitAsync(SubmissionServiceHolder? holder, (int Domain, int Author) asked, KeyLossMode.Words words)
    {
        try
        {
            using var loaded = holder is null ? null : await holder.GetAsync(CancellationToken.None).ConfigureAwait(false);
            if (loaded is null)
            {
                await words.Error.WriteLineAsync($"{Argument} recusado: falta o banco ou a chave, que o envio exige").ConfigureAwait(false);
                return ExitCode.RecoveryRefused;
            }

            return await ReportAsync(await loaded.Service.SubmitRecoverySampleAsync(asked.Domain, asked.Author, CancellationToken.None).ConfigureAwait(false), words).ConfigureAwait(false);
        }
        catch (NpgsqlException)
        {
            await words.Error.WriteLineAsync($"{Argument} falhou ao falar com o banco; confira a conexão e repita").ConfigureAwait(false);
            return ExitCode.RecoveryFailed;
        }
    }

    private static async Task<ExitCode> ReportAsync(SubmissionOutcome outcome, KeyLossMode.Words words)
    {
        if (outcome.State == SubmissionState.Accepted)
        {
            await words.Output.WriteLineAsync($"{Argument}: amostra sintética gravada no lote {outcome.Batch}; siga com copy-data e rehearse-recovery (operacao/057)").ConfigureAwait(false);
            return ExitCode.Success;
        }

        await words.Error.WriteLineAsync($"{Argument} recusado: {RefusalOf(outcome)}").ConfigureAwait(false);
        return ExitCode.RecoveryRefused;
    }

    private static string RefusalOf(SubmissionOutcome outcome)
    {
        if (outcome.Failure == BatchOutcome.DomainUnknown)
        {
            return "o domínio não existe ou os rótulos dele não estão no arquivo de custódia";
        }

        return outcome.Failure == BatchOutcome.AuthorUnknown
            ? "a pessoa não existe ou está desativada"
            : $"o envio respondeu {outcome.Reason?.Code ?? outcome.Code ?? outcome.Failure?.ToString() ?? outcome.Kind.ToString()}";
    }

    private static int? IdOf(string? text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;
}
