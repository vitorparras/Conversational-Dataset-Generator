using System.Security.Cryptography;
using System.Text;
using Core.Persistence.People;

namespace Core.Host.Operators;

/// <summary>
/// The way to make the first person of the installation without a command (issue 759): open only while the registry has nobody, and only to whoever has the code of this start.
/// The code is in memory and in the protected file alone, never in the log nor in the database, and is worth one registration.
/// </summary>
internal sealed class FirstOperatorOffer : IHostedService
{
    /// <summary>What the code is made of: no letter or digit that is read as another.</summary>
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private const int CodeLength = 20;

    private readonly OperatorAdministration? administration;
    private readonly FirstOperatorCodeFile file;
    private readonly ILogger<FirstOperatorOffer> logger;
    private string? valid;

    internal FirstOperatorOffer(OperatorAdministration? administration, FirstOperatorCodeFile file, ILogger<FirstOperatorOffer> logger)
    {
        this.administration = administration;
        this.file = file;
        this.logger = logger;
    }

    /// <summary>The offer as the host builds it, with the file beside the binary; a host with no database has no registry and never opens it.</summary>
    internal static FirstOperatorOffer Of(IServiceProvider host) =>
        new(host.GetService<OperatorAdministration>(), new FirstOperatorCodeFile(AppContext.BaseDirectory), host.GetRequiredService<ILogger<FirstOperatorOffer>>());

    /// <summary>With nobody registered, makes the code of this start and writes it in the file; otherwise takes away the file an earlier start left. A failure keeps the way closed.</summary>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (administration is null)
            {
                return;
            }

            if (!await administration.Registry.IsEmptyAsync(cancellationToken).ConfigureAwait(false))
            {
                DeleteFile();
                return;
            }

            var code = RandomNumberGenerator.GetString(Alphabet, CodeLength);
            file.Write(code);
            valid = code;
            logger.FirstOperatorCodeWritten();
        }
        catch (Exception failure) when (ServingFailure.CanReport(failure) && !cancellationToken.IsCancellationRequested)
        {
            logger.FirstOperatorCodeNotWritten(failure.GetType().Name);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Whether the first person can still be made here.</summary>
    internal async Task<bool> OpenAsync(CancellationToken cancellationToken) =>
        administration is not null && valid is not null && await administration.Registry.IsEmptyAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>Makes the first person for whoever typed the code; null when the code is another, and a refusal spends no code and writes nothing.</summary>
    internal async Task<PersonResult?> CreateAsync(string typed, string name, string password, CancellationToken cancellationToken)
    {
        if (administration is null || valid is not { } expected || !Matches(typed, expected))
        {
            return null;
        }

        var made = await administration.Credentials.CreateFirstAsync(name, password, cancellationToken).ConfigureAwait(false);
        if (made.Outcome == PersonOutcome.Done)
        {
            valid = null;
            DeleteFile();
        }

        return made;
    }

    private static bool Matches(string typed, string expected) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(typed.Trim().ToUpperInvariant()), Encoding.UTF8.GetBytes(expected));

    private void DeleteFile()
    {
        try
        {
            file.Delete();
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            logger.FirstOperatorCodeNotDeleted(failure.GetType().Name);
        }
    }
}
