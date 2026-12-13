using System.Globalization;
using Core.Host.Endpoints;
using Core.Persistence.ServerGuarantees;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.Host.Tests.Browser.Fixtures;

/// <summary>
/// The case of the screen of the server's log (issue #606) with the real route and a real chain, over a folder that stands for the server's log. The log holds, a minute before the start,
/// three lines of the application's database: a person created by the application, which the chain holds a step of since the run created its people; a person changed by another role,
/// which the chain holds no step of; and a read of a table the comparison leaves out.
/// </summary>
internal static class ServerLogCase
{
    /// <summary>The role that changes a person outside the application in the log.</summary>
    public const string OtherRole = "zqx-papel";

    public static ScreenParts Parts()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"cdg-server-log-{Guid.NewGuid():N}");
        _ = Directory.CreateDirectory(directory);
        return new()
        {
            Services = (services, setup) =>
            {
                var chain = NpgsqlDataSource.Create(setup.Database.AppConnectionString);
                var database = new NpgsqlConnectionStringBuilder(setup.Database.AppConnectionString).Database!;
                File.WriteAllLines(Path.Combine(directory, "postgresql-a.csv"), Lines(DateTimeOffset.UtcNow.AddMinutes(-1), database));
                _ = services.AddSingleton(new ServerAuditLog(directory)).AddSingleton(new AuditComparer(chain, directory));
            },
            Screens = ServerLogScreensEndpoint.Map,
            Disposing = () => Directory.Delete(directory, recursive: true),
        };
    }

    /// <summary>The three lines of the log, one second apart from the instant.</summary>
    private static string[] Lines(DateTimeOffset at, string database) =>
    [
        Line(at, "app", database, "WRITE", "INSERT", "public.person"),
        Line(at.AddSeconds(1), OtherRole, database, "WRITE", "UPDATE", "public.person"),
        Line(at.AddSeconds(2), "app", database, "READ", "SELECT", "public.custody_event"),
    ];

    /// <summary>One csvlog line of an audited statement, as the server writes it.</summary>
    private static string Line(DateTimeOffset at, string role, string database, string kind, string command, string table)
    {
        var time = at.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + " UTC";
        var message = $"AUDIT: SESSION,1,1,{kind},{command},TABLE,{table},/* zqx-text */ {command} {table},<not logged>";
        return $"{time},\"{role}\",\"{database}\",90,\"127.0.0.1:1\",6ae775a3.5a,1,\"{command}\",{time},3/2,750,LOG,00000,\"{message}\",,,,,,,,,\"\",\"client backend\",,0";
    }
}
