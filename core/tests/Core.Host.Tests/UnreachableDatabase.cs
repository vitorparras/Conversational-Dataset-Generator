using Core.Tests.Support.Harness;
using Npgsql;

namespace Core.Host.Tests;

/// <summary>A database address where nothing listens: port 1 refuses the connection before any credential is asked, so a read of the chain fails at once and is told in the log.</summary>
internal static class UnreachableDatabase
{
    internal const string ConnectionString = "Host=127.0.0.1;Port=1;Username=zqx;Database=zqx;Timeout=2;Pooling=false";

    /// <summary>A password made at run time, for the tests that prove no output shows it.</summary>
    internal static readonly string Password = SyntheticPassword.New();

    /// <summary>The marker and the first half of the random part: an output that shows the password even cut short or half masked shows this.</summary>
    internal static string PasswordStart => Password[..12];

    /// <summary>The same address with that password.</summary>
    internal static readonly string WithPassword = new NpgsqlConnectionStringBuilder(ConnectionString) { Password = Password }.ConnectionString;
}
