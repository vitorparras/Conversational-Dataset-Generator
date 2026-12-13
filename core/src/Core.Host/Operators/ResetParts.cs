using Core.Persistence.People;
using Core.Platform.Sessions;
using Npgsql;

namespace Core.Host.Operators;

/// <summary>What the reset of a password by a link needs from the host: the message, the links with the lifetime declared, and the reset that joins them.</summary>
internal static class ResetParts
{
    internal static IServiceCollection Add(IServiceCollection services, IReadOnlyDictionary<string, string> values) =>
        services
            .AddSingleton(provider => new ResetMail(
                MailConfiguration.Declaration(values), MailSending.Over(values, provider.GetRequiredService<TimeProvider>()), provider.GetRequiredService<ILogger<ResetMail>>()))
            .AddSingleton(provider => provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source
                ? new PasswordResetLinks(source, provider.GetRequiredService<PasswordDerivation>(), PasswordConfiguration.ResetLinkLifetime(values), provider.GetRequiredService<TimeProvider>())
                : null!)
            .AddSingleton(provider => provider.GetService<PasswordResetLinks>() is { } links
                ? new CredentialReset(links, provider.GetRequiredService<PersonEmails>(), provider.GetRequiredService<SessionStore>(), provider.GetRequiredService<ResetMail>())
                : null!);
}
