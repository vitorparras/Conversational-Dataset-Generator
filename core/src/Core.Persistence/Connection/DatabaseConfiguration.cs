using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Core.Platform.Configuration;
using Npgsql;

namespace Core.Persistence.Connection;

/// <summary>The keys that reach the database with the application's credential, and what the composition root makes of them.</summary>
public static class DatabaseConfiguration
{
    internal const string HostPath = SectionName + ":" + HostKey;

    internal const string UsernamePath = SectionName + ":" + UsernameKey;

    internal const string NamePath = SectionName + ":" + NameKey;

    internal const string RootCertificatePath = SectionName + ":" + RootCertificateKey;

    /// <summary>The most characters the password file may hold: above it the start is refused, never left reading a file that does not end.</summary>
    internal const int PasswordFileCeiling = 4096;

    private const string PasswordPath = SectionName + ":" + PasswordKey;

    private const string PasswordFilePath = SectionName + ":" + PasswordFileKey;

    private const string SectionName = "Database";
    private const string HostKey = "Host";
    private const string NameKey = "Name";
    private const string UsernameKey = "Username";
    private const string PasswordKey = "Password";
    private const string PasswordFileKey = "PasswordFile";
    private const string RootCertificateKey = "RootCertificateFile";
    private const int HighestPort = 65535;

    private static readonly string[] Paths = [HostPath, NamePath, UsernamePath];

    /// <summary>
    /// The section the composition root adds to the schema: the server (a name or address, optionally followed by
    /// <c>:port</c>), the database, and the application's role and password, the password never shown. Every mode runs against
    /// the database, so all four are required and a refusal for any other key also names the ones of this section that are missing.
    /// The password comes in its key or in the file another key names, so that it stays out of the environment of the process: the load
    /// names the password among the missing keys when neither is declared, and the reading refuses both together. Both keys are sensitive:
    /// an operator who writes the password where the file's path goes never sees it echoed.
    /// The PEM file of the authority that signed the server's certificate is optional: without it the driver's own trust decides.
    /// </summary>
    public static ConfigurationSection Section { get; } =
        new(
            SectionName,
            [
                ConfigurationKey.Required(HostKey),
                ConfigurationKey.Required(NameKey),
                ConfigurationKey.Required(UsernameKey),
                ConfigurationKey.Required(PasswordKey).Unless(PasswordFileKey).AsSensitive(),
                ConfigurationKey.Optional(PasswordFileKey).AsSensitive(),
                ConfigurationKey.Optional(RootCertificateKey),
            ]);

    /// <summary>
    /// The settings the approved values make: refused, naming every key at fault, when a key of the section is missing (all four when
    /// none is declared, the password named when neither it nor its file is), when the password and its file are both declared or the file holds
    /// no readable password or more than <see cref="PasswordFileCeiling"/> characters, when the host is not one server with an optional port of
    /// 1 to 65535 or when the authority's file holds no readable certificate; otherwise the connection string, which always asks for an
    /// encrypted channel to a server verified by name.
    /// </summary>
    public static DatabaseSettings Read(IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var missing = Paths.Where(path => !values.ContainsKey(path)).ToList();
        var (password, passwordProblem) = PasswordOf(values);

        ConfigurationProblem[] problems =
        [
            .. missing.Select(path => new ConfigurationProblem(ConfigurationProblemKind.MissingKey, path, Found: null, Accepted: null)),
            .. passwordProblem is null ? Array.Empty<ConfigurationProblem>() : [passwordProblem],
            .. values.TryGetValue(HostPath, out var host) && !IsOneServer(host) ? [HostRefused(host)] : Array.Empty<ConfigurationProblem>(),
            .. values.TryGetValue(RootCertificatePath, out var root) && !HoldsCertificate(root) ? [RootCertificateRefused(root)] : Array.Empty<ConfigurationProblem>(),
        ];
        return problems.Length > 0 ? DatabaseSettings.Refused(problems) : DatabaseSettings.Configured(ConnectionString(host!, password!, values));
    }

    /// <summary>The password of its key or of its file, the line end the file closes with left out; or why there is none, which never shows it.</summary>
    private static (string? Password, ConfigurationProblem? Problem) PasswordOf(IReadOnlyDictionary<string, string> values)
    {
        var inKey = values.TryGetValue(PasswordPath, out var password);
        if (!values.TryGetValue(PasswordFilePath, out var file))
        {
            return inKey ? (password, null) : (null, new ConfigurationProblem(ConfigurationProblemKind.MissingKey, PasswordPath, Found: null, Accepted: null));
        }

        if (inKey)
        {
            return (null, PasswordFileRefused("ausente quando Database:Password é declarada: a senha vem de uma das duas, nunca das duas"));
        }

        return ReadPassword(file) switch
        {
            { Length: > PasswordFileCeiling } => (null, PasswordFileRefused($"arquivo de até {PasswordFileCeiling} caracteres que contém a senha")),
            { } text when text.TrimEnd('\r', '\n') is { Length: > 0 } read => (read, null),
            _ => (null, PasswordFileRefused("arquivo legível que contém a senha")),
        };
    }

    /// <summary>The file's text up to one character past the ceiling, so that a longer one is told apart without reading it to its end.</summary>
    private static string? ReadPassword(string path)
    {
        try
        {
            using var reader = new StreamReader(path);
            var buffer = new char[PasswordFileCeiling + 1];
            return new string(buffer, 0, reader.ReadBlock(buffer));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static ConfigurationProblem PasswordFileRefused(string accepted) =>
        new(ConfigurationProblemKind.ValueNotAccepted, PasswordFilePath, Found: null, [accepted]);

    /// <summary>A name or address, never a list nor an IPv6 literal, optionally followed by a port written in digits only.</summary>
    private static bool IsOneServer(string host)
    {
        var parts = host.Split(':');
        var name = !host.Contains(',', StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(parts[0]);
        return name && (parts.Length == 1 || (parts.Length == 2 && IsPort(parts[1])));
    }

    private static bool IsPort(string port) =>
        int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number is > 0 and <= HighestPort;

    private static ConfigurationProblem HostRefused(string host) =>
        new(ConfigurationProblemKind.ValueNotAccepted, HostPath, host, ["um servidor, ou servidor:porta com porta de 1 a 65535; sem lista nem IPv6 literal"]);

    private static bool HoldsCertificate(string path)
    {
        try
        {
            using var certificate = X509Certificate2.CreateFromPem(File.ReadAllText(path));
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException or ArgumentException)
        {
            return false;
        }
    }

    private static ConfigurationProblem RootCertificateRefused(string path) =>
        new(ConfigurationProblemKind.ValueNotAccepted, RootCertificatePath, path, ["arquivo PEM legível com o certificado da autoridade que assinou o do servidor"]);

    private static string ConnectionString(string host, string password, IReadOnlyDictionary<string, string> values) =>
        new NpgsqlConnectionStringBuilder
        {
            Host = host,
            Database = values[NamePath],
            Username = values[UsernamePath],
            Password = password,
            SslMode = SslMode.VerifyFull,
            RootCertificate = values.TryGetValue(RootCertificatePath, out var root) ? Path.GetFullPath(root) : null,
        }.ConnectionString;
}
