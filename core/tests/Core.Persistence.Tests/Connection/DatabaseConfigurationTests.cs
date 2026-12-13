using System.Data.Common;
using Core.Persistence.Connection;
using Core.Platform.Configuration;
using Core.Platform.Configuration.Sources;
using Core.Tests.Support.Net;
using Npgsql;

namespace Core.Persistence.Tests.Connection;

/// <summary>
/// The application's credential comes from the closed configuration: all four keys are required, and the port of the host must be a number; the password is never shown.
/// The password comes either in its key or in a file named by another, never both.
/// The channel is always encrypted with the server verified by name, against the authority of an optional PEM file.
/// </summary>
public sealed class DatabaseConfigurationTests
{
    private const string Password = "ZQX-SENHA-7731";

    [Fact]
    public void ConnectionStringCarriesTheConfiguredServerDatabaseAndCredential()
    {
        var settings = DatabaseConfiguration.Read(Declared(Complete()));

        var connection = new NpgsqlConnectionStringBuilder(settings.ConnectionString);

        Assert.Equal(DatabaseSettingsState.Configured, settings.State);
        Assert.Equal("zqx-host:5433", connection.Host);
        Assert.Equal("zqx_database", connection.Database);
        Assert.Equal("zqx_app", connection.Username);
        Assert.Equal(Password, connection.Password);
    }

    [Fact]
    public void ConnectionStringAsksForAnEncryptedChannelWithTheServerVerifiedByName()
    {
        var settings = DatabaseConfiguration.Read(Declared(Complete()));

        // A generic parser keeps only what the string says, so an omitted mode would not read back as the one asked for.
        var written = new DbConnectionStringBuilder { ConnectionString = settings.ConnectionString };

        Assert.Equal("VerifyFull", written["SSL Mode"]);
    }

    [Fact]
    public void WithoutARootCertificateFileTheStringNamesNoAuthority()
    {
        var settings = DatabaseConfiguration.Read(Declared(Complete()));

        var written = new DbConnectionStringBuilder { ConnectionString = settings.ConnectionString };

        Assert.Equal(DatabaseSettingsState.Configured, settings.State);
        Assert.False(written.ContainsKey("Root Certificate"));
    }

    [Fact]
    public void RootCertificateFileIsCarriedByItsFullPath()
    {
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, SharedTlsMaterial.CertificatePath);
        Assert.False(Path.IsPathRooted(relative), relative);
        var variables = Complete();
        variables["CDG_Database__RootCertificateFile"] = relative;

        var settings = DatabaseConfiguration.Read(Declared(variables));

        var connection = new NpgsqlConnectionStringBuilder(settings.ConnectionString);
        Assert.Equal(DatabaseSettingsState.Configured, settings.State);
        Assert.Equal(Path.GetFullPath(SharedTlsMaterial.CertificatePath), connection.RootCertificate);
    }

    [Fact]
    public void RootCertificateFileIsAKeyTheSectionTakes()
    {
        var variables = Complete();
        variables["CDG_Database__RootCertificateFile"] = SharedTlsMaterial.CertificatePath;

        var loaded = Load(variables);

        Assert.False(loaded.Refused);
    }

    [Fact]
    public void RootCertificateFileThatIsAbsentIsRefusedNamingTheKey()
    {
        var absent = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName(), "ca.pem");
        var variables = Complete();
        variables["CDG_Database__RootCertificateFile"] = absent;

        var settings = DatabaseConfiguration.Read(Declared(variables));

        Assert.Equal(DatabaseSettingsState.Refused, settings.State);
        var problem = Assert.Single(settings.Problems);
        Assert.Equal((ConfigurationProblemKind.ValueNotAccepted, "Database:RootCertificateFile", absent), (problem.Kind, problem.Key, problem.Found));
    }

    [Fact]
    public void RootCertificateFileThatHoldsNoCertificateIsRefusedNamingTheKey()
    {
        var variables = Complete();
        variables["CDG_Database__RootCertificateFile"] = SharedTlsMaterial.KeyPath;

        var settings = DatabaseConfiguration.Read(Declared(variables));

        var problem = Assert.Single(settings.Problems);
        Assert.Equal((ConfigurationProblemKind.ValueNotAccepted, "Database:RootCertificateFile", SharedTlsMaterial.KeyPath), (problem.Kind, problem.Key, problem.Found));
        Assert.Null(settings.ConnectionString);
    }

    [Fact]
    public void HostWithoutPortIsAccepted()
    {
        var variables = Complete();
        variables["CDG_Database__Host"] = "zqx-host";

        var settings = DatabaseConfiguration.Read(Declared(variables));

        Assert.Equal(DatabaseSettingsState.Configured, settings.State);
    }

    [Fact]
    public void NoKeyDeclaredIsRefusedAtLoadNamingAllFour()
    {
        var loaded = Load([]);

        Assert.True(loaded.Refused);
        Assert.Equal(
            ["Database:Host", "Database:Name", "Database:Username", "Database:Password"],
            loaded.Problems.Where(problem => problem.Kind == ConfigurationProblemKind.MissingKey).Select(problem => problem.Key));
    }

    [Fact]
    public void PasswordFileGivesThePasswordItHoldsWithoutTheLineEnd()
    {
        using var file = new PasswordFile(" " + Password + " \r\n");
        var variables = WithPasswordFile(file.Path);

        var settings = DatabaseConfiguration.Read(Declared(variables));

        var connection = new NpgsqlConnectionStringBuilder(settings.ConnectionString);
        Assert.Equal(DatabaseSettingsState.Configured, settings.State);
        Assert.Equal(" " + Password + " ", connection.Password);
    }

    [Fact]
    public void PasswordFileWithoutThePasswordKeyLoads()
    {
        using var file = new PasswordFile(Password);

        var loaded = Load(WithPasswordFile(file.Path));

        Assert.False(loaded.Refused);
    }

    [Fact]
    public void PasswordAndPasswordFileTogetherAreRefusedNamingTheFileAndShowingNoPassword()
    {
        using var file = new PasswordFile(Password);
        var variables = Complete();
        variables["CDG_Database__PasswordFile"] = file.Path;

        var settings = DatabaseConfiguration.Read(Declared(variables));

        Assert.Equal(DatabaseSettingsState.Refused, settings.State);
        var problem = Assert.Single(settings.Problems);
        Assert.Equal((ConfigurationProblemKind.ValueNotAccepted, "Database:PasswordFile", null), (problem.Kind, problem.Key, problem.Found));
        Assert.DoesNotContain(Password, problem.Describe(), StringComparison.Ordinal);
        Assert.Null(settings.ConnectionString);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void PasswordFileWithoutAPasswordIsRefusedNamingTheKey(string content)
    {
        using var file = new PasswordFile(content);

        var settings = DatabaseConfiguration.Read(Declared(WithPasswordFile(file.Path)));

        var problem = Assert.Single(settings.Problems);
        Assert.Equal((ConfigurationProblemKind.ValueNotAccepted, "Database:PasswordFile", null), (problem.Kind, problem.Key, problem.Found));
        Assert.Null(settings.ConnectionString);
    }

    [Fact]
    public void PasswordFileThatIsAbsentIsRefusedNamingTheKey()
    {
        var absent = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName(), "database_password");

        var settings = DatabaseConfiguration.Read(Declared(WithPasswordFile(absent)));

        var problem = Assert.Single(settings.Problems);
        Assert.Equal((ConfigurationProblemKind.ValueNotAccepted, "Database:PasswordFile", null), (problem.Kind, problem.Key, problem.Found));
        Assert.DoesNotContain(absent, problem.Describe(), StringComparison.Ordinal);
    }

    [Fact]
    public void PasswordFileAboveTheCeilingIsRefusedNamingTheCeiling()
    {
        using var file = new PasswordFile(new string('z', DatabaseConfiguration.PasswordFileCeiling + 1));

        var settings = DatabaseConfiguration.Read(Declared(WithPasswordFile(file.Path)));

        var problem = Assert.Single(settings.Problems);
        Assert.Equal((ConfigurationProblemKind.ValueNotAccepted, "Database:PasswordFile", null), (problem.Kind, problem.Key, problem.Found));
        Assert.Equal([$"arquivo de até {DatabaseConfiguration.PasswordFileCeiling} caracteres que contém a senha"], problem.Accepted);
        Assert.Null(settings.ConnectionString);
    }

    [Fact]
    public void PasswordFileAtTheCeilingGivesItsPassword()
    {
        var password = new string('z', DatabaseConfiguration.PasswordFileCeiling);
        using var file = new PasswordFile(password);

        var settings = DatabaseConfiguration.Read(Declared(WithPasswordFile(file.Path)));

        Assert.Equal(password, new NpgsqlConnectionStringBuilder(settings.ConnectionString).Password);
    }

    [Fact]
    public void PasswordFileIsRedactedInTheConfigurationInForce()
    {
        using var file = new PasswordFile(Password);

        var loaded = Load(WithPasswordFile(file.Path));

        var shown = Assert.Single(loaded.View.Entries, entry => entry.Key == "Database:PasswordFile");
        Assert.Equal(EffectiveConfiguration.Redacted, shown.Value);
    }

    [Fact]
    public void NoKeyDeclaredIsRefusedNamingAllFour()
    {
        var settings = DatabaseConfiguration.Read(Declared([]));

        Assert.Equal(DatabaseSettingsState.Refused, settings.State);
        Assert.Equal(
            ["Database:Host", "Database:Name", "Database:Username", "Database:Password"], settings.Problems.Select(problem => problem.Key));
    }

    [Fact]
    public void CompanionsWithoutTheHostAreRefusedNamingTheHost()
    {
        var variables = Complete();
        _ = variables.Remove("CDG_Database__Host");

        var settings = DatabaseConfiguration.Read(Declared(variables));

        Assert.Equal(DatabaseSettingsState.Refused, settings.State);
        var problem = Assert.Single(settings.Problems);
        Assert.Equal(ConfigurationProblemKind.MissingKey, problem.Kind);
        Assert.Equal("Database:Host", problem.Key);
    }

    [Theory]
    [InlineData("CDG_Database__Name", "Database:Name")]
    [InlineData("CDG_Database__Username", "Database:Username")]
    [InlineData("CDG_Database__Password", "Database:Password")]
    public void HostWithoutACompanionIsRefusedNamingIt(string variable, string key)
    {
        var variables = Complete();
        _ = variables.Remove(variable);

        var settings = DatabaseConfiguration.Read(Declared(variables));

        var problem = Assert.Single(settings.Problems);
        Assert.Equal(ConfigurationProblemKind.MissingKey, problem.Kind);
        Assert.Equal(key, problem.Key);
    }

    [Fact]
    public void SingleCompanionIsRefusedNamingTheOtherThree()
    {
        var settings = DatabaseConfiguration.Read(Declared(new(StringComparer.Ordinal) { ["CDG_Database__Name"] = "zqx_database" }));

        Assert.Equal(["Database:Host", "Database:Username", "Database:Password"], settings.Problems.Select(problem => problem.Key));
    }

    [Fact]
    public void HostWithoutThePasswordIsRefusedNamingTheKey()
    {
        var variables = Complete();
        _ = variables.Remove("CDG_Database__Password");

        var settings = DatabaseConfiguration.Read(Declared(variables));

        Assert.Equal(DatabaseSettingsState.Refused, settings.State);
        var problem = Assert.Single(settings.Problems);
        Assert.Equal(ConfigurationProblemKind.MissingKey, problem.Kind);
        Assert.Equal("Database:Password", problem.Key);
        Assert.Null(settings.ConnectionString);
    }

    [Theory]
    [InlineData("zqx-host:zqx")]
    [InlineData("zqx-host:0")]
    [InlineData("zqx-host:65536")]
    [InlineData("zqx-host:")]
    [InlineData("zqx-host:+5432")]
    [InlineData("zqx-host:zqx,zqx-host:1")]
    [InlineData("zqx-host,zqx-other")]
    [InlineData("::1")]
    [InlineData("[::1]:5432")]
    [InlineData(":5432")]
    [InlineData(" :5432")]
    public void HostThatIsNotOneServerWithAPortIsRefusedNamingTheHostKey(string host)
    {
        var variables = Complete();
        variables["CDG_Database__Host"] = host;

        var settings = DatabaseConfiguration.Read(Declared(variables));

        var problem = Assert.Single(settings.Problems);
        Assert.Equal(ConfigurationProblemKind.ValueNotAccepted, problem.Kind);
        Assert.Equal("Database:Host", problem.Key);
        Assert.Equal(host, problem.Found);
    }

    [Fact]
    public void HighestPortIsAccepted()
    {
        var variables = Complete();
        variables["CDG_Database__Host"] = "zqx-host:65535";

        var settings = DatabaseConfiguration.Read(Declared(variables));

        Assert.Equal(DatabaseSettingsState.Configured, settings.State);
    }

    [Theory]
    [InlineData("CDG_Database__OwnerUsername", "Database:OwnerUsername")]
    [InlineData("CDG_Database__OwnerPassword", "Database:OwnerPassword")]
    [InlineData("CDG_Database__Owner__Username", "Database:Owner:Username")]
    public void NormalModeOffersNoKeyForASecondCredentialAndRefusesOneThatIsGiven(string variable, string key)
    {
        var variables = Complete();
        variables[variable] = "zqx-owner";

        var loaded = Load(variables);

        var problem = Assert.Single(loaded.Problems);
        Assert.Equal((ConfigurationProblemKind.UnknownKey, key), (problem.Kind, problem.Key));
    }

    [Fact]
    public void PasswordIsRedactedInTheConfigurationInForce()
    {
        var loaded = Load(Complete());

        var shown = Assert.Single(loaded.View.Entries, entry => entry.Key == "Database:Password");

        Assert.Equal(EffectiveConfiguration.Redacted, shown.Value);
        Assert.Equal(ConfigurationOrigin.Environment, shown.Origin);
    }

    /// <summary>The values a load of the whole section would hand over, by key, for the reading of one that is missing or wrong.</summary>
    private static Dictionary<string, string> Declared(Dictionary<string, string?> variables) =>
        variables.ToDictionary(
            variable => variable.Key.Replace("CDG_", string.Empty, StringComparison.Ordinal).Replace("__", ":", StringComparison.Ordinal),
            variable => variable.Value!,
            StringComparer.Ordinal);

    private static ConfigurationLoadResult Load(Dictionary<string, string?> variables) =>
        ClosedConfiguration.Load(new ConfigurationSchema([DatabaseConfiguration.Section]), new EnvironmentSource(variables));

    private static Dictionary<string, string?> WithPasswordFile(string path)
    {
        var variables = Complete();
        _ = variables.Remove("CDG_Database__Password");
        variables["CDG_Database__PasswordFile"] = path;
        return variables;
    }

    private static Dictionary<string, string?> Complete() =>
        new(StringComparer.Ordinal)
        {
            ["CDG_Database__Host"] = "zqx-host:5433",
            ["CDG_Database__Name"] = "zqx_database",
            ["CDG_Database__Username"] = "zqx_app",
            ["CDG_Database__Password"] = Password,
        };

    /// <summary>A file in a folder of its own under the temporary one, holding the text given; removed with the folder.</summary>
    private sealed class PasswordFile : IDisposable
    {
        private readonly string folder = Directory.CreateTempSubdirectory("zqx-").FullName;

        public PasswordFile(string content)
        {
            Path = System.IO.Path.Combine(folder, "database_password");
            File.WriteAllText(Path, content);
        }

        public string Path { get; }

        public void Dispose() => Directory.Delete(folder, recursive: true);
    }
}
