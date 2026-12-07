using Core.Host.Supervision;
using Core.Platform.Configuration;
using Core.Platform.Startup;

namespace Core.Host;

/// <summary>
/// The checks the host runs once the log file's own is done: the bundled file, the scope of every declared sanitization step, the server's, then the language service folder and the
/// service.
/// </summary>
internal static class StartupChecks
{
    /// <summary>
    /// The language service comes last, and only when the recognizer is not the fake, which asks none and so does not start it; its folder check and start are
    /// begun here, before the runner, so the model loads while the earlier checks run.
    /// </summary>
    /// <param name="loaded">The configuration that was read.</param>
    /// <param name="startup">The startup container, whose checks run after the declared steps'.</param>
    /// <param name="steps">The check of the scope of every declared step, built in the composition root.</param>
    internal static IStartupCheck[] Of(ConfigurationLoadResult loaded, IServiceProvider startup, IStartupCheck steps) =>
        RecognizerConfiguration.UsesFake(loaded.Values)
            ? [BundledFile(loaded), steps, .. startup.GetServices<IStartupCheck>()]
            : [
                BundledFile(loaded), steps, .. startup.GetServices<IStartupCheck>(),
                .. startup.GetRequiredService<ServiceHeadStart>().Begin(LanguageServiceFolder(loaded)),
            ];

    private static ServiceFolderCheck LanguageServiceFolder(ConfigurationLoadResult loaded) =>
        new(ServiceFolder.Beside(), LanguageServiceConfiguration.GivenExecutable(loaded.Values));

    private static BundledFileCheck BundledFile(ConfigurationLoadResult loaded) =>
        new(HostConfiguration.BundledFilePath, loaded.Values[HostConfiguration.BundledFilePath], AppContext.BaseDirectory);
}
