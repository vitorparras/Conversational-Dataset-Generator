using System.Globalization;
using Core.Host.Domains;
using Core.Persistence.Connection;
using Core.Persistence.Custody;
using Core.Platform.Startup;
using Npgsql;

namespace Core.Host.Operators;

/// <summary>
/// The mode asked for with <c>declare-custodian --role key|database --person &lt;número&gt;</c> (#1261): run once with the owner credential, it declares the person who holds the guard
/// of the key or the owner credential of the database, ending the previous holder without erasing it, with its event in the chain of custody. The words never name the person.
/// </summary>
internal static class CustodianMode
{
    private const string Word = "declare-custodian";
    private const string RoleOption = "--role";
    private const string PersonOption = "--person";

    internal static bool Requested(string[] args) => args is [Word, ..];

    internal static async Task<HostLaunch> RunAsync(string[] args, TextWriter output, TextWriter error)
    {
        var (role, afterRole) = DomainCreationMode.Split(args, RoleOption);
        var (person, rest) = DomainCreationMode.Split([Word, .. afterRole], PersonOption);
        var request = RequestOf(role, person);
        if (request is null)
        {
            await error.WriteLineAsync($"{Word} recusado: informe {RoleOption} key ou {RoleOption} database e {PersonOption} com o número da pessoa, uma vez cada").ConfigureAwait(false);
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

    /// <summary>The declaration itself: the refusal and the failure each have a code of their own, and nothing is written in either.</summary>
    internal static async Task<ExitCode> WriteAsync(NpgsqlDataSource dataSource, Request request, DomainGenerationMode.Words words)
    {
        try
        {
            var outcome = await new CustodianRegistry(dataSource).DeclareAsync(request.Role, request.Person, CancellationToken.None).ConfigureAwait(false);
            if (outcome == CustodianOutcome.Declared)
            {
                await words.Output.WriteLineAsync($"{Word}: responsável pela {GuardOf(request.Role)} declarado; o anterior, se havia, fica no histórico").ConfigureAwait(false);
                return ExitCode.Success;
            }

            await words.Error.WriteLineAsync($"{Word} recusado, nada foi gravado: {ReasonOf(request.Role, outcome)}").ConfigureAwait(false);
            return ExitCode.CustodianRefused;
        }
        catch (NpgsqlException)
        {
            await words.Error.WriteLineAsync($"{Word} falhou ao falar com o banco, nada foi gravado").ConfigureAwait(false);
            return ExitCode.CustodianFailed;
        }
    }

    private static Request? RequestOf(string? role, string? person)
    {
        CustodianRole? guard = role switch
        {
            "key" => CustodianRole.Key,
            "database" => CustodianRole.Database,
            _ => null,
        };
        var number = long.TryParse(person, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0;
        return guard is { } known && number ? new Request(known, id) : null;
    }

    private static string GuardOf(CustodianRole role) => role == CustodianRole.Key ? "chave da reversão" : "credencial de dono do banco";

    private static string ReasonOf(CustodianRole role, CustodianOutcome outcome)
    {
        if (outcome == CustodianOutcome.PersonUnknown)
        {
            return "nenhuma pessoa ativa tem esse número";
        }

        if (outcome == CustodianOutcome.HoldsTheOtherRole)
        {
            var other = role == CustodianRole.Key ? CustodianRole.Database : CustodianRole.Key;
            return $"a pessoa já responde pela {GuardOf(other)}, e as duas guardas ficam com pessoas diferentes";
        }

        return "a gravação não se completou: outra chegou antes, ou a cadeia recusou o evento; repita o comando";
    }

    /// <summary>What the command asks: the guard and the number of the person.</summary>
    internal sealed record Request(CustodianRole Role, long Person);
}
