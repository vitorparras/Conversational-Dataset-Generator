using System.Globalization;
using Core.Persistence.Connection;
using Core.Persistence.Domains;
using Core.Platform.Startup;
using Npgsql;

namespace Core.Host.Domains;

/// <summary>
/// The modes asked for with <c>grant-domain --person &lt;nome&gt; --domain &lt;nome&gt; --function &lt;função&gt; --until AAAA-MM-DD --purpose &lt;texto&gt; --term &lt;referência&gt;</c> and
/// <c>revoke-domain-grant --person &lt;nome&gt; --domain &lt;nome&gt;</c> (#1091, #1134): run once with the owner credential, they grant a domain to a person until the end of a day,
/// with the function held there, for the purpose and under the term given, and revoke it, each with its event in the chain of custody. Renewing is granting again after the end or the revocation.
/// The words name neither the person nor the domain, and never repeat the purpose.
/// </summary>
internal static class DomainGrantMode
{
    private const string GrantWord = "grant-domain";
    private const string RevokeWord = "revoke-domain-grant";
    private const string GranteeOption = "--person";
    private const string DomainOption = "--domain";
    private const string UntilOption = "--until";
    private const string PurposeOption = "--purpose";
    private const string TermOption = "--term";
    private const string FunctionOption = "--function";
    private const string DayFormat = "yyyy-MM-dd";

    internal static bool Requested(string[] args) => args is [GrantWord or RevokeWord, ..];

    internal static async Task<HostLaunch> RunAsync(string[] args, TextWriter output, TextWriter error)
    {
        var (request, rest) = Parsed(args);
        if (request is null)
        {
            var until = args[0] == GrantWord ? $", e {FunctionOption}, {UntilOption} AAAA-MM-DD, {PurposeOption} e {TermOption}" : string.Empty;
            await error.WriteLineAsync($"{args[0]} recusado: informe {GranteeOption} e {DomainOption} uma vez, com o valor{until}").ConfigureAwait(false);
            return HostLaunch.Ended(ExitCode.ConfigurationRefused);
        }

        var loaded = HostConfiguration.Load(rest, migrating: true);
        var database = HostConfiguration.DatabaseOf(loaded);
        if (database is null || database.State == DatabaseSettingsState.Refused)
        {
            return HostLaunch.Refused(database?.Problems ?? loaded.Problems);
        }

        await using var dataSource = NpgsqlDataSource.Create(database.ConnectionString!);
        return HostLaunch.Ended(await WriteAsync(dataSource, request, new DomainGenerationMode.Words(output, error)).ConfigureAwait(false));
    }

    /// <summary>The grant or the revocation itself: the refusals and the failure each have a code of their own, and nothing is written in any of them.</summary>
    internal static async Task<ExitCode> WriteAsync(NpgsqlDataSource dataSource, Request request, DomainGenerationMode.Words words)
    {
        try
        {
            var registry = new DomainGrantRegistry(dataSource);
            var outcome = request.Terms is { } terms
                ? await registry.GrantAsync(request.Grantee, request.Domain, terms, CancellationToken.None).ConfigureAwait(false)
                : await registry.RevokeAsync(request.Grantee, request.Domain, CancellationToken.None).ConfigureAwait(false);
            return await ReportAsync(request, outcome, words).ConfigureAwait(false);
        }
        catch (NpgsqlException)
        {
            await words.Error.WriteLineAsync($"{request.Word} falhou ao falar com o banco, nada foi gravado").ConfigureAwait(false);
            return ExitCode.DomainGrantFailed;
        }
    }

    private static (Request? Request, string[] Remaining) Parsed(string[] args)
    {
        var word = args[0];
        var (person, afterPerson) = DomainCreationMode.Split(args, GranteeOption);
        var (domain, afterDomain) = DomainCreationMode.Split([word, .. afterPerson], DomainOption);
        if (word == RevokeWord)
        {
            return (person is null || domain is null ? null : new Request(word, person, domain, Terms: null), afterDomain);
        }

        var (text, afterUntil) = DomainCreationMode.Split([word, .. afterDomain], UntilOption);
        var (purpose, afterPurpose) = DomainCreationMode.Split([word, .. afterUntil], PurposeOption);
        var (term, afterTerm) = DomainCreationMode.Split([word, .. afterPurpose], TermOption);
        var (function, rest) = DomainCreationMode.Split([word, .. afterTerm], FunctionOption);
        var day = DateOnly.TryParseExact(text, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var until);
        if (person is null || domain is null || !day)
        {
            return (null, rest);
        }

        return (purpose is null || term is null || function is null ? null : new Request(word, person, domain, new DomainGrantTerms(until, purpose, term, function)), rest);
    }

    private static async Task<ExitCode> ReportAsync(Request request, DomainGrantOutcome outcome, DomainGenerationMode.Words words)
    {
        if (outcome is DomainGrantOutcome.Granted or DomainGrantOutcome.Revoked)
        {
            var done = request.Terms is { } terms ? $"concessão gravada, válida até o fim de {terms.Until.ToString("O", CultureInfo.InvariantCulture)}" : "concessão revogada";
            await words.Output.WriteLineAsync($"{request.Word}: {done}").ConfigureAwait(false);
            return ExitCode.Success;
        }

        await words.Error.WriteLineAsync($"{request.Word} recusado, nada foi gravado: {ReasonOf(outcome)}").ConfigureAwait(false);
        return ExitCode.DomainGrantRefused;
    }

    private static string ReasonOf(DomainGrantOutcome outcome)
    {
        if (outcome == DomainGrantOutcome.PersonUnknown)
        {
            return "nenhuma pessoa tem esse nome, ou, para conceder, ela está desativada";
        }
        if (outcome == DomainGrantOutcome.DomainUnknown)
        {
            return "nenhum domínio tem esse nome";
        }
        if (outcome == DomainGrantOutcome.DayPast)
        {
            return $"o dia de {UntilOption} já passou, e a concessão nasceria vencida";
        }
        if (outcome == DomainGrantOutcome.TermsInvalid)
        {
            return $"{PurposeOption} não pode ficar em branco nem passar de 500 caracteres, {TermOption} leva até 64 letras, dígitos e os sinais . _ / -, "
                + $"e {FunctionOption} é Anotação, Arbitragem, Curadoria do acervo ou Avaliação";
        }
        if (outcome == DomainGrantOutcome.FunctionWithoutDomain)
        {
            return "a pessoa tem Administração técnica ou Auditoria no cadastro, funções sem domínio, e não recebe concessão";
        }
        if (outcome == DomainGrantOutcome.ChainRefused)
        {
            return "a gravação não se completou: outra chegou antes, ou a cadeia recusou o evento; repita o comando";
        }
        return outcome == DomainGrantOutcome.AlreadyGranted
            ? $"a pessoa já tem concessão vigente no domínio; para renovar, revogue com {RevokeWord} e conceda de novo"
            : "a pessoa não tem concessão vigente no domínio";
    }

    /// <summary>What the command asks: the mode word, the person and the domain by name, and what the grant declares, none to revoke.</summary>
    internal sealed record Request(string Word, string Grantee, string Domain, DomainGrantTerms? Terms);
}
