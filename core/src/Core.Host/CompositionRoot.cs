using Core.Annotation;
using Core.Annotation.Suggesting;
using Core.Boundary.Contracts;
using Core.Boundary.Fake;
using Core.Boundary.Http;
using Core.Boundary.Text;
using Core.Host.Analysis;
using Core.Host.Campaigning;
using Core.Host.Domains;
using Core.Host.Endpoints;
using Core.Host.Marking;
using Core.Host.Migration;
using Core.Host.Operators;
using Core.Host.Releasing;
using Core.Host.Review;
using Core.Host.Submissions;
using Core.Host.Supervision;
using Core.Ingestion;
using Core.Ingestion.Entrance;
using Core.Ingestion.Reading;
using Core.Ingestion.Sanitizing;
using Core.Persistence.Connection;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Drafting;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Content.Opinions;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Reporting;
using Core.Persistence.Content.Rotation;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Content.Writing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Tampering;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Domains;
using Core.Persistence.Migrations;
using Core.Persistence.People;
using Core.Persistence.Recovery;
using Core.Persistence.ServerGuarantees;
using Core.Persistence.ServerGuarantees.Restore;
using Core.Platform.Configuration;
using Core.Platform.Keys;
using Core.Platform.Logging;
using Core.Platform.Sessions;
using Core.Platform.Startup;
using Core.Platform.Versions;
using Npgsql;

namespace Core.Host;

/// <summary>The only place where the host is assembled: the target check first, then configuration, logging and services, then routes.</summary>
internal static class CompositionRoot
{
    /// <summary>The migration mode: the steps run once with the owner credential the configuration holds, the outcome is logged and nothing is served.</summary>
    internal static async Task<HostLaunch> MigrateAsync(DatabaseSettings database)
    {
        await using var dataSource = NpgsqlDataSource.Create(database.ConnectionString!);
        await using var logging = HostBuilders.Logging();
        var result = await new MigrationRunner(dataSource, EmbeddedMigrations.Load()).RunAsync(CancellationToken.None);
        logging.GetRequiredService<ILogger<MigrationRunner>>().Write(result);
        return HostLaunch.Migrated(result.Outcome);
    }

    /// <summary>Opens the file destination and the startup container, runs the checks and hands both to the host when every one passed; otherwise closes them here.</summary>
    internal static async Task<HostLaunch> LaunchAsync(ConfigurationLoadResult loaded, DatabaseSettings database, TimeSpan analyzeTimeout, StartupReport target)
    {
        var fileLog = HostLogFile.Open(loaded);
        var startup = StartupServices(loaded, fileLog, database);
        try
        {
            IStartupCheck[] checks = [.. HostLogFile.Checks(loaded, fileLog), .. StartupChecks.Of(loaded, startup, new StepsHaveScope(StepsOf()))];
            var report = await new StartupRunner(checks, startup.GetRequiredService<TimeProvider>()).RunAsync(CancellationToken.None);
            if (!report.Ready)
            {
                return HostLaunch.CheckFailed(report);
            }
            var launch = HostLaunch.Ready(await AssembleAsync(
                TlsConfiguration.Serve(Prepared(loaded, fileLog, analyzeTimeout, checks), startup),
                new StartupReport([.. target.Results, .. report.Results], report.CheckedAt),
                startup,
                RecognizerConfiguration.KindOf(loaded.Values)));
            startup = null;
            fileLog = null;
            return launch;
        }
        finally
        {
            await (startup?.DisposeAsync() ?? ValueTask.CompletedTask);
            fileLog?.Dispose();
        }
    }

    /// <summary>Logging with redaction first, then the services the routes consume and a JSON that refuses a field unknown, missing or null; the container owns the file destination.</summary>
    internal static void Compose(IHostApplicationBuilder builder, EffectiveConfiguration configuration, ILoggerProvider? fileLog)
    {
        PlatformLogging.Configure(builder.Logging);
        _ = fileLog is null ? builder.Services : builder.Services.AddSingleton(_ => fileLog);
        _ = builder.Services
            .AddSingleton(TimeProvider.System)
            .AddRedaction(PlatformLogging.EraseSensitiveData)
            .AddSingleton(configuration)
            .AddSingleton(ItemEmptyingServices.GrantsOf)
            .AddSingleton(ItemEmptyingServices.DeskOf)
            .AddSingleton(host => new FreeTextCheck(host.GetRequiredService<IRecognizer>, FormsOf()))
            .AddSingleton(CodebookDesk.Of)
            .AddSingleton(RerunDesk.Of)
            .AddSingleton(ReversalDesk.Of)
            .AddSingleton(ReleaseDeskOf)
            .AddSingleton(ItemDesk.Of)
            .AddSingleton(ReadingDeskOf)
            .AddSingleton(DivergenceDesk.Of)
            .AddSingleton(provider => provider.GetService<ServiceProvider>()?.GetService<NpgsqlDataSource>() is { } source ? new CustodianRegistry(source) : null!)
            .AddSingleton(provider => provider.GetService<ServiceProvider>()?.GetService<NpgsqlDataSource>() is { } source ? new TamperingRecords(source, provider.GetRequiredService<TimeProvider>()) : null!);
        // The trace id changes with each request and would tell apart refusals meant to read the same; no log names it.
        _ = builder.Services.ConfigureHttpJsonOptions(HostJson.Strict)
            .AddProblemDetails(options => options.CustomizeProblemDetails = context => context.ProblemDetails.Extensions.Remove("traceId"))
            .AddRazorComponents();
    }

    /// <summary>The analysis and the recognizer the configuration chose: the fake by name, otherwise one per use, with the port and secret the supervisor has then.</summary>
    internal static void AddAnalysis(IServiceCollection services, IReadOnlyDictionary<string, string> values, TimeSpan analyzeTimeout)
    {
        _ = RecognizerConfiguration.UsesFake(values)
            ? services.AddSingleton<IRecognizer, FakeRecognizer>().AddSingleton<IServiceVersionReader, NoServiceVersionReader>()
            : services.AddTransient(provider => Recognizer(provider, analyzeTimeout)).AddTransient(ServiceVersionReader);
        _ = services.AddTransient<MaterialAnalysis>();
    }

    /// <summary>The grants of the screens and the daily warning of the ones that end soon, both under the limits of the configuration.</summary>
    internal static void AddGrants(IServiceCollection services, IReadOnlyDictionary<string, string> values) =>
        _ = services.AddSingleton(provider => GrantDesk.Of(provider, values)).AddHostedService(provider => GrantEndingService.Of(provider, values));

    /// <summary>What would leave of a campaign, under the conditions and the limits of the configuration; none with no database.</summary>
    internal static void AddReleasing(IServiceCollection services, IReadOnlyDictionary<string, string> values) =>
        _ = services.AddSingleton(provider => provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source
            ? new ReleaseSelections(source, new DomainShifts(source, provider.GetRequiredService<ServiceProvider>().GetRequiredService<IMasterKeySource>()), new ReleaseTerms(
                AdmissionConfiguration.Conditions(values).Names,
                domain => ReleaseConfiguration.Floors(values, domain),
                ReleaseConfiguration.LegalBasis(values),
                provider.GetRequiredService<VersionReport>().CoreVersion.ToString(),
                SealProtection.InTheManifest(SealConfiguration.Declaration(values).Situation)), StepsOf())
            : null!)
            .AddSingleton<ReleaseProgress>()
            .AddSingleton(ReleaseRunsOf)
            .AddSingleton(ReleaseDeliveriesOf)
            .AddSingleton(ReleaseProductionOf);

    private static ExportRuns ReleaseRunsOf(IServiceProvider provider)
    {
        var (startup, time) = (provider.GetRequiredService<ServiceProvider>(), provider.GetRequiredService<TimeProvider>());
        return startup.GetService<NpgsqlDataSource>() is { } source
            ? new ExportRuns(source, new CustodyVerifier(source, time) { Identity = startup.GetService<SealIdentity>() }, time)
            : null!;
    }

    private static ExportDeliveries ReleaseDeliveriesOf(IServiceProvider provider)
    {
        var (startup, time) = (provider.GetRequiredService<ServiceProvider>(), provider.GetRequiredService<TimeProvider>());
        return startup.GetService<NpgsqlDataSource>() is { } source
            ? new ExportDeliveries(source, new CustodyVerifier(source, time) { Identity = startup.GetService<SealIdentity>() }, time)
            : null!;
    }

    private static ReleaseProduction ReleaseProductionOf(IServiceProvider provider) =>
        provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source
            ? new ReleaseProduction(
                source,
                provider.GetRequiredService<ExportRuns>(),
                provider.GetRequiredService<ReleaseSelections>(),
                provider.GetRequiredService<SealSendingService>(),
                provider.GetRequiredService<ReleaseProgress>(),
                provider.GetRequiredService<ILoggerFactory>())
            : null!;

    /// <summary>The desk of the requests to export; none with no database.</summary>
    internal static ReleaseDesk ReleaseDeskOf(IServiceProvider provider)
    {
        if (provider.GetService<ServiceProvider>() is not { } startup || startup.GetService<NpgsqlDataSource>() is not { } source || provider.GetService<ReleaseSelections>() is not { } selections)
        {
            return null!;
        }

        var (time, runs, deliveries) = (provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<ExportRuns>(), provider.GetRequiredService<ExportDeliveries>());
        return new ReleaseDesk(startup, source, selections, time)
        {
            Runs = runs,
            Deliveries = deliveries,
            Handover = new ReleaseHandover(selections, runs, deliveries, new ChainSealer(source, time)),
            Progress = provider.GetRequiredService<ReleaseProgress>()
        };
    }

    /// <summary>The desk of the readings, over the queue of each person; none with no database.</summary>
    internal static ReadingDesk ReadingDeskOf(IServiceProvider provider)
    {
        var startup = provider.GetRequiredService<ServiceProvider>();
        return startup.GetService<NpgsqlDataSource>() is { } source && provider.GetService<WorkList>() is { } queue ? new ReadingDesk(startup, source, queue) : null!;
    }

    /// <summary>The desk of the annotation, with the mechanism the configuration chose, the openings of its form, one of each for the host, so that what the form gave is known when it comes back, the drafts with their discard and the list of what is still to annotate.</summary>
    internal static void AddMarking(IServiceCollection services, IReadOnlyDictionary<string, string> values) =>
        _ = services
            .AddSingleton(provider => new MarkingDesk(
                provider.GetRequiredService<TaxonomiesInForce>(), SuggestionConfiguration.MechanismOf(values), new MarkingForms(provider.GetRequiredService<TimeProvider>())))
            .AddSingleton(provider => new OpenedForms(provider.GetRequiredService<TimeProvider>()))
            .AddSingleton(provider =>
                provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source ? new AnnotationDrafts(source, DraftConfiguration.Lifetime(values)) : null!)
            .AddSingleton(provider =>
                provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source ? new WorkList(source, DraftConfiguration.Lifetime(values)) : null!)
            .AddHostedService(provider => new DraftDiscardService(
                provider.GetService<AnnotationDrafts>(), provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<ILoggerFactory>()));

    /// <summary>What the checks need before the host's container exists: redacted logging, the server checks and the language service's supervision, which the host then adopts.</summary>
    private static ServiceProvider StartupServices(ConfigurationLoadResult loaded, FileLoggerProvider? fileLog, DatabaseSettings database)
    {
        var services = new ServiceCollection();
        _ = services
            .AddSingleton<IMasterKeySource>(MasterKeyConfiguration.SourceOf(loaded.Values))
            .AddSingleton<IStartupCheck, MasterKeyCheck>()
            .AddSingleton(p => new Persistence.Custody.Verification.SealIdentity(SealConfiguration.InstallationId(loaded.Values), p.GetRequiredService<IMasterKeySource>(), DerivationOf))
            .AddSingleton(_ => new TlsMaterialCheck(TlsConfiguration.SourceOf(loaded.Values)))
            .AddSingleton<IStartupCheck>(provider => provider.GetRequiredService<TlsMaterialCheck>());
        AddServerGuarantees(services, database);
        _ = services
            .AddSingleton<IStartupCheck>(_ => new ServerLogCheck(AuditConfiguration.ServerLogDirectory(loaded.Values)))
            .AddSingleton<IStartupCheck>(p => new SmallSliceLimitCheck(new DomainListing(p.GetRequiredService<NpgsqlDataSource>()), MetricsConfiguration.Limits(loaded.Values)))
            .AddSingleton(new TaxonomiesInForce())
            .AddSingleton(TimeProvider.System)
            .AddLogging(logging => HostLogFile.WithFile(logging, fileLog))
            .AddRedaction(PlatformLogging.EraseSensitiveData);
        if (TaxonomyConfiguration.Folder(loaded.Values) is { } folder)
        {
            _ = services.AddSingleton<IStartupCheck>(p =>
                new TaxonomyCheck(
                    CodebookParts.DomainsOf(p.GetRequiredService<NpgsqlDataSource>()), folder, CodebookParts.RecorderOf(p.GetRequiredService<NpgsqlDataSource>(), p.GetRequiredService<IMasterKeySource>()), p.GetRequiredService<TaxonomiesInForce>()));
        }

        _ = (fileLog is null ? services : services.AddSingleton(fileLog))
            .AddSingleton(_ => LoopbackHttpClient.Create())
            .AddSingleton(p => new HealthWait(p.GetRequiredService<HttpClient>()))
            .AddSingleton(new ServiceProcessLauncher(ServiceFolder.Beside().Executable(LanguageServiceConfiguration.GivenExecutable(loaded.Values))))
            .AddSingleton(new ServiceProcessWatch())
            .AddSingleton(provider => new LanguageServiceSupervisor(
                provider.GetRequiredService<ServiceProcessLauncher>(),
                provider.GetRequiredService<HealthWait>(),
                provider.GetRequiredService<ServiceProcessWatch>(),
                provider.GetRequiredService<ILogger<LanguageServiceSupervisor>>()))
            .AddSingleton(p => new LanguageServiceStartupCheck(p.GetRequiredService<LanguageServiceSupervisor>(), loaded.Values[LanguageServiceConfiguration.StartupTimeoutPath]));
        return services.BuildServiceProvider();
    }

    /// <summary>The keys of the epochs file over a source that was read and what is built over them: the rotation, the protected content and the sample reader; services come from here.</summary>
    internal static ItemKeys KeysOf(MasterKeyReading reading) => new(DerivationOf(reading), reading.Epochs);
    internal static KeyDerivation DerivationOf(MasterKeyReading reading) => new(reading.Key!, reading.Labels);
    internal static EpochRotation RotationOf(NpgsqlDataSource dataSource, ItemKeys keys) => new(dataSource, keys);
    internal static ProtectedContent ContentOf(MasterKeyReading reading, IReadOnlySet<string> known) => new(reading.Labels, KeysOf(reading), known);
    internal static Persistence.Content.Criteria.CriterionDecisions CriteriaOf(NpgsqlDataSource source, ProtectedContent content) => new(source, content);
    internal static Persistence.Content.Exporting.ExportRequestReader ReleasePartiesOf(NpgsqlDataSource source, ProtectedContent content) => new(source, content, new CustodyChain(source));
    internal static Persistence.Content.Exporting.ExportRequests ReleaseRequestsOf(NpgsqlDataSource source, ProtectedContent content, TimeProvider time) => new(source, content, time);
    internal static Persistence.Content.Glossary.GlossaryEntries GlossaryOf(NpgsqlDataSource source, ProtectedContent content) => new(source, content);
    internal static Persistence.Content.Glossary.ExampleCheck ExampleCheckOf(NpgsqlDataSource source, ProtectedContent content) => new(source, ReadingOf(source, content));
    internal static Persistence.Content.Glossary.GlossaryChecking GlossaryCheckingOf(NpgsqlDataSource source, ProtectedContent content) => new(source, content, ExampleCheckOf(source, content));
    internal static Persistence.Content.Glossary.ExampleWithholding ExampleWithholdingOf(NpgsqlDataSource source, ProtectedContent content) => new(source, content);
    internal static Persistence.Content.Glossary.GlossaryDoubts DoubtsOf(NpgsqlDataSource source, ProtectedContent content, TimeProvider time) => new(source, content, time);
    internal static Persistence.Content.Dating.DateShifts ShiftsOf(NpgsqlDataSource source, ProtectedContent content) => new(source, content);
    internal static MaterialReader MaterialReaderOf(NpgsqlDataSource source, ProtectedContent content) => new(source, content);
    internal static Persistence.Content.Writing.PseudonymizedReplacement ReplacementOf(NpgsqlDataSource source, ProtectedContent content) => new(source, content, new TextBoundaries().CodePoints);
    internal static Persistence.Ingestion.SampleTextReader SampleTextOf(NpgsqlDataSource source, MasterKeyReading reading, IReadOnlySet<string> known) => new(source, ContentOf(reading, known));
    internal static Persistence.Content.Rerun.ItemResanitizer ResanitizerOf(NpgsqlDataSource pool, ProtectedContent content, TimeProvider time) => new(pool, content, ReadingOf(pool, content), time);
    internal static ReversalAccess ReversalOf(NpgsqlDataSource source, ProtectedContent content, TimeProvider time, MasterKeyReading reading) =>
        new(new(source, content, time), new(source, ReadingOf(source, content)), new(source, ReadingOf(source, content), time), reading);
    internal static ProtectedContentReader ReadingOf(NpgsqlDataSource source, ProtectedContent content) => new(source, content, new CustodyChain(source));
    internal static Persistence.Content.Exporting.ExportContentReader ReleaseReaderOf(NpgsqlDataSource source, ProtectedContent content) => new(source, ReadingOf(source, content));
    internal static CopyClosing ClosingOf(NpgsqlDataSource source, Persistence.Ingestion.IngestionBatches batches) => new(new Persistence.Ingestion.BatchApprovals(source), batches);
    internal static GrantDesk GrantDeskOf(NpgsqlDataSource source, SessionStore sessions, GrantLimits limits, TimeProvider clock) => new(source, sessions, limits, clock);
    internal static SampleReviewDesk DeskOf(NpgsqlDataSource source, int? size, CopyClosing closing, Func<CancellationToken, Task<SampleTextAccess>> texts) =>
        new(new(source, size), new(source), closing, new(source), new(source), texts, size);
    internal static SanitizationSteps StepsOf() =>
        new([new EncodingRepairStep(new TextBoundaries()), new FormatArtifactStep(new TextBoundaries()), new IdentifierStep(new TextBoundaries()), new WrittenDateStep(new TextBoundaries()), new DestinationsStep()]);
    /// <summary>The closed forms of identifier and no other step: the text is kept as typed, so a line another step would take away must be looked at too.</summary>
    internal static Sanitizer FormsOf() => new(new([new IdentifierStep(new TextBoundaries())]), new TextBoundaries());
    internal static Export.Auditing.ResidueAudit ResidueAuditOf() => new(new ResidueForms(new TextBoundaries()), new TextBoundaries());
    internal static Ingestion.Pseudonymizing.PseudonymSwap SwapOf() => new(new TextBoundaries(), (elsewhere, known) => new(new Ingestion.Pseudonymizing.MarkerDraw(), elsewhere, known));
    /// <summary>What takes a file in over the key a reading holds: the gate, the conference, the sealing and the writer are services, built here; the last three are none without the key.</summary>
    internal static SubmissionIntake IntakeOf(NpgsqlDataSource source, MasterKeyReading reading, SubmissionSettings settings)
    {
        var sealing = reading.Failure is null ? new ProtectedContent(reading.Labels, KeysOf(reading), settings.Registered, settings.Revoked) : null;
        return new SubmissionIntake(
            new SubmissionGate(SourceReaders.Default(), settings.MaxBytes), new FormConference(new TextBoundaries()), settings.Conditions, sealing,
            sealing is null ? null : new ContentWriter(source, sealing),
            sealing is null ? null : new ReplicationMarking(new ReplicationStore(source), DerivationOf(reading), settings.Replication, new TextBoundaries()),
            settings.Recognizer, new Sanitizer(StepsOf(), new TextBoundaries()), SwapOf(),
            sealing is null ? null : CodebookParts.WithholdingOf(source, sealing, settings.Codebooks), settings.Running);
    }

    /// <summary>The links of reset over the database, which last the lifetime the installation declares.</summary>
    internal static PasswordResetLinks ResetLinksOf(NpgsqlDataSource source, PasswordDerivation derivation, IReadOnlyDictionary<string, string> values, TimeProvider time) =>
        new(source, derivation, PasswordConfiguration.ResetLinkLifetime(values), time);

    /// <summary>The rehearsal of the recovery over a source that was read, opening content with the labels the database registers.</summary>
    internal static RecoveryRehearsal RehearsalOf(NpgsqlDataSource source, MasterKeyReading reading, IReadOnlySet<string> known) => new(source, ContentOf(reading, known), TimeProvider.System);
    /// <summary>The record of the rehearsal in the chain of the production, and the load of a restored copy.</summary>
    internal static RecoveryRecording RecordingOf(NpgsqlDataSource dataSource) => new(dataSource);
    internal static RestoreLoader LoaderOf(NpgsqlDataSource dataSource) => new(dataSource, new GuaranteeVerifier(dataSource), TimeProvider.System);

    /// <summary>The store of passwords, built here because it is a service and only the root builds services.</summary>
    internal static PersonCredentials CredentialsOf(NpgsqlDataSource source, PasswordDerivation derivation) => new(source, derivation);

    /// <summary>The application's data source, the verifier of the guarantees and the ten server checks, privilege first, the window of the owner credential second and the labels last.</summary>
    private static void AddServerGuarantees(IServiceCollection services, DatabaseSettings database)
    {
        _ = services.AddSingleton(_ => NpgsqlDataSource.Create(database.ConnectionString!));
        _ = services.AddSingleton<IStartupCheck>(provider => new PrivilegeCheck(provider.GetRequiredService<NpgsqlDataSource>()));
        _ = services.AddSingleton(provider => new GuaranteeVerifier(
            provider.GetRequiredService<NpgsqlDataSource>(), provider.GetRequiredService<IMasterKeySource>().ReadAsync,
            reading => ReadingOf(provider.GetRequiredService<NpgsqlDataSource>(), ContentOf(reading, new HashSet<string>()))))
            .AddSingleton<IStartupCheck, OwnerWindowCheck>();
        _ = services.AddSingleton<IStartupCheck>(provider => new RlsForceCheck(provider.GetRequiredService<NpgsqlDataSource>()));
        _ = services.AddSingleton<IStartupCheck, RestoreWindowCheck>();
        _ = services.AddSingleton<IStartupCheck>(provider => new SerializableCheck(provider.GetRequiredService<NpgsqlDataSource>()));
        _ = services.AddSingleton<IStartupCheck>(provider => new PgAuditCheck(provider.GetRequiredService<NpgsqlDataSource>()));
        _ = services.AddSingleton<IStartupCheck>(provider => new ColumnRevokeCheck(provider.GetRequiredService<NpgsqlDataSource>()));
        _ = services.AddSingleton<IStartupCheck>(provider => new SchemaVersionCheck(provider.GetRequiredService<NpgsqlDataSource>(), EmbeddedMigrations.Load()));
        _ = services.AddSingleton<IStartupCheck>(provider => new ImmutabilityCheck(provider.GetRequiredService<NpgsqlDataSource>()));
        _ = services.AddSingleton<IStartupCheck>(provider => new ProtectedColumnCheck(provider.GetRequiredService<NpgsqlDataSource>()));
        _ = services.AddSingleton<IStartupCheck>(provider => new DerivationLabelCheck(provider.GetRequiredService<NpgsqlDataSource>(), provider.GetRequiredService<IMasterKeySource>()));
        _ = services.AddSingleton<IStartupCheck>(provider => new ContentEpochCheck(provider.GetRequiredService<NpgsqlDataSource>(), provider.GetRequiredService<IMasterKeySource>()));
    }

    /// <summary>The web host with everything the configuration decides: its address, logging, the file destination, the recognizer and the versions the checks confirmed.</summary>
    internal static WebApplicationBuilder Prepared(ConfigurationLoadResult loaded, ILoggerProvider? fileLog, TimeSpan analyzeTimeout, System.Collections.IEnumerable checks)
    {
        var builder = ClosedBuilder(loaded.Values[HostConfiguration.UrlsPath]);
        _ = builder.Services.Configure<CookiePolicyOptions>(TransportSecurity.CookiePolicy);
        Compose(builder, loaded.View, fileLog);
        AddAnalysis(builder.Services, loaded.Values, analyzeTimeout);
        AddGrants(builder.Services, loaded.Values);
        AddMarking(builder.Services, loaded.Values);
        AddReleasing(builder.Services, loaded.Values);
        _ = builder.Services.AddHostedService(provider => ServiceRestarter.Of(provider, loaded.Values));
        _ = builder.Services
            .AddSingleton(PasswordConfiguration.Derivation(loaded.Values))
            .AddSingleton(VerificationConfiguration.Schedule(loaded.Values))
            .AddSingleton(SealConfiguration.Declaration(loaded.Values))
            .AddSingleton(SubmissionParts.RegisterOf)
            .AddSingleton(SubmissionParts.CountsOf)
            .AddSingleton(provider => SubmissionParts.BatchesOf(provider, loaded.Values))
            .AddSingleton<RunningSubmissions>()
            .AddSingleton(provider => SubmissionParts.ServicesOf(provider, loaded.Values))
            .AddSingleton(provider => SampleReviewParts.DeskOf(provider, loaded.Values))
            .AddSingleton(provider => ProgressDesk.Of(provider, loaded.Values))
            .AddSingleton(_ => MeasurementLimits.Of(loaded.Values))
            .AddSingleton(_ => new ServerAuditLog(AuditConfiguration.ServerLogDirectory(loaded.Values)))
            .AddSingleton(provider => new ChainAlerts(
                MailConfiguration.Declaration(loaded.Values),
                MailSending.Over(loaded.Values, provider.GetRequiredService<TimeProvider>()),
                provider.GetRequiredService<ILogger<ChainAlerts>>()))
            .AddSingleton(provider => new AuditComparer(
                provider.GetRequiredService<ServiceProvider>().GetRequiredService<NpgsqlDataSource>(), AuditConfiguration.ServerLogDirectory(loaded.Values)))
            .AddSingleton<AuditComparisonState>();
        _ = builder.Services.AddHostedService(provider => new AuditComparisonService(new AuditComparisonPlan(AuditConfiguration.CompareInterval(loaded.Values),
                (from, to, token) => provider.GetRequiredService<AuditComparer>().CompareAsync(from, to, token),
                provider.GetRequiredService<ILogger<AuditComparisonService>>()),
            provider.GetRequiredService<AuditComparisonState>(), provider.GetRequiredService<TimeProvider>()));
        _ = builder.Services.AddSingleton(provider => new SessionStore(SessionConfiguration.Lifetimes(loaded.Values), provider.GetRequiredService<TimeProvider>()));
        _ = builder.Services
            .AddSingleton(InstallationConfiguration.Of(loaded.Values))
            .AddSingleton(provider => InstallationConfiguration.Shown(StartupVersions.Of(checks), provider))
            .AddSingleton(provider => Settings.ChangeParts.Of(provider) is { } p ? new Settings.ConfigurationChangeDesk(loaded, p.Changes, p.Registry) : null!)
            .AddSingleton(provider => Settings.ChangeParts.Of(provider) is { } p ? new Settings.ChangeDecisionDesk(loaded, p.Changes, p.Registry, provider.GetRequiredService<TimeProvider>()) : null!);
        _ = SafekeepingConfiguration.Declaration(loaded.Values) is { } declaration ? builder.Services.AddSingleton(declaration) : builder.Services;
        _ = builder.Services
            .AddSingleton(provider => new ResetMail(
                MailConfiguration.Declaration(loaded.Values), MailSending.Over(loaded.Values, provider.GetRequiredService<TimeProvider>()), provider.GetRequiredService<ILoggerFactory>()))
            .AddSingleton(provider => provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source
                ? ResetLinksOf(source, provider.GetRequiredService<PasswordDerivation>(), loaded.Values, provider.GetRequiredService<TimeProvider>())
                : null!)
            .AddSingleton(provider => provider.GetService<PasswordResetLinks>() is { } links
                ? new CredentialReset(links, provider.GetRequiredService<PersonEmails>(), provider.GetRequiredService<SessionStore>(), provider.GetRequiredService<ResetMail>(),
                PasswordDefineEndpoint.LinkPageOf(PasswordConfiguration.ResetLinkAddress(loaded.Values)))
                : null!);
        return builder;
    }

    /// <summary>What the checks produced, adopted by the host: the report, the startup container, the recognizer in force and, once, the service's versions for the startup line.</summary>
    private static async Task<WebApplication> AssembleAsync(WebApplicationBuilder builder, StartupReport report, ServiceProvider startup, RecognizerKind recognizer)
    {
        _ = builder.Services
            .AddSingleton(report)
            .AddSingleton(_ => startup)
            .AddSingleton(provider => provider.GetRequiredService<ServiceProvider>().GetRequiredService<ServiceProcessWatch>())
            .AddSingleton(provider => provider.GetRequiredService<ServiceProvider>().GetService<GuaranteeVerifier>()!)
            .AddSingleton<SealWarningState>()
            .AddSingleton<GlossaryCheckStops>()
            .AddSingleton(provider => new ChainVerificationService(provider))
            .AddHostedService(provider => provider.GetRequiredService<ChainVerificationService>())
            .AddSingleton(provider => new SealSendingService(provider))
            .AddHostedService(provider => provider.GetRequiredService<SealSendingService>())
            .AddHostedService(provider => new ConfigurationInForce(provider))
            .AddHostedService(provider => new GlossaryCheckService(provider))
            .AddHostedService(provider => new ReleaseCheckService(provider))
            .AddHostedService(DateShiftDrawing.Of)
            .AddHostedService(provider => new RerunService(provider, new SanitizationRerun(new Sanitizer(StepsOf(), new TextBoundaries()))));
        _ = builder.Services.AddSingleton(provider => provider.GetService<ServiceProvider>()?.GetService<TaxonomiesInForce>() ?? new TaxonomiesInForce());
        _ = builder.Services.AddSingleton(provider => provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source ? new DomainListing(source) : null!)
            .AddSingleton(provider => provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source ? new Persistence.Ingestion.ItemListing(source) : null!)
            .AddSingleton(provider => provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source ? new TaxonomyVersions(source) : null!)
            .AddSingleton(provider => provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source ? new Persistence.Custody.AccessSeries(source) : null!)
            .AddSingleton(provider => provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source ? new PersonEmails(source) : null!)
            .AddSingleton(provider => provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source ? new PersonRegistry(source) : null!)
            .AddSingleton(provider => provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source
                ? new Annotations(source, provider.GetRequiredService<TimeProvider>(), DivergenceReading.Compare)
                : null!)
            .AddSingleton(provider => provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source
                ? new Campaigns(source, provider.GetRequiredService<TimeProvider>(), CampaignDraws.Drawing)
                : null!)
            .AddSingleton(provider => provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source
                ? new CampaignAssignments(source, provider.GetRequiredService<TimeProvider>(), CampaignDraws.Drawing)
                : null!)
            .AddSingleton(provider => provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source
                ? new Measurements(source, provider.GetRequiredService<TimeProvider>(), CampaignReadingsMeasure.Measure, ToldMeasurement.Telling)
                : null!)
            .AddSingleton(provider => provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source
                ? new ReadinessOpinions(source, provider.GetRequiredService<TimeProvider>(), CampaignOpinion.Judge, CampaignReadingsMeasure.Measure, ToldMeasurement.Telling)
                : null!)
            .AddSingleton(provider => provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source
                ? new PersonalDataReports(source, provider.GetRequiredService<TimeProvider>())
                : null!)
            .AddSingleton(provider => provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source
                ? new ItemReports(source, provider.GetRequiredService<TimeProvider>())
                : null!)
            .AddSingleton(provider => provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source
                ? new RefusalRecord(new CustodyChain(source), new RefusalMinute(), provider.GetRequiredService<TimeProvider>())
                : null!);
        _ = builder.Services.AddSingleton(provider => provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source ? new OperatorAdministration(
            provider.GetRequiredService<PersonRegistry>(), CredentialsOf(source, provider.GetRequiredService<PasswordDerivation>()), provider.GetRequiredService<SessionStore>(), new PersonNotices(source)) : null!);
        _ = builder.Services
            .AddSingleton(provider => new SignInDelay(provider.GetRequiredService<TimeProvider>()))
            .AddHostedService(provider => new ConfigurationRefusals(provider));
        _ = builder.Services.AddSingleton(provider => provider.GetService<OperatorAdministration>() is { } staff
            ? new PasswordChange(staff.Credentials, provider.GetRequiredService<SessionStore>(), provider.GetRequiredService<SignInDelay>()) : null!);
        _ = builder.Services.AddSingleton(provider => provider.GetService<OperatorAdministration>() is { } people
            ? new SignIn(people.Registry, people.Credentials, provider.GetRequiredService<SessionStore>(), provider.GetRequiredService<SignInDelay>(),
                new SignInRecord(new SignInAttempts(provider.GetRequiredService<ServiceProvider>().GetRequiredService<NpgsqlDataSource>()), provider.GetRequiredService<ILoggerFactory>()))
            : null!)
            .AddSingleton(FirstOperatorOffer.Of)
            .AddHostedService(provider => provider.GetRequiredService<FirstOperatorOffer>());
        var app = builder.Build();
        _ = app.Services.GetRequiredService<ServiceProvider>();
        await StartupVersions.WriteAsync(app.Logger, app.Services.GetRequiredService<VersionReport>(), app.Services.GetRequiredService<IServiceVersionReader>(), CancellationToken.None);
        InstallationConfiguration.Announce(app.Logger, app.Services);
        HostRoutes.Map(app, recognizer);
        return app;
    }

    /// <summary>The recognizer of the live service, with its secret and a client that skips proxies; with no service, one that refuses without connecting.</summary>
    private static IRecognizer Recognizer(IServiceProvider host, TimeSpan analyzeTimeout)
    {
        var startup = host.GetRequiredService<ServiceProvider>();
        return startup.GetRequiredService<LanguageServiceSupervisor>().Endpoint is { } endpoint
            ? new HttpRecognizer(startup.GetRequiredService<HttpClient>(),
                new HttpRecognizerSettings(endpoint.Port, endpoint.Secret, analyzeTimeout), host.GetRequiredService<ILogger<HttpRecognizer>>())
            : new StoppedServiceRecognizer(host.GetRequiredService<ILogger<StoppedServiceRecognizer>>());
    }

    /// <summary>The reader of the versions of the service the supervisor has now; with no service running there is none to ask.</summary>
    private static IServiceVersionReader ServiceVersionReader(IServiceProvider host)
    {
        var startup = host.GetRequiredService<ServiceProvider>();
        return startup.GetRequiredService<LanguageServiceSupervisor>().Endpoint is { } endpoint
            ? new HttpServiceVersionReader(startup.GetRequiredService<HttpClient>(), new HttpRecognizerSettings(endpoint.Port, endpoint.Secret, LanguageServiceConfiguration.VersionsTimeout))
            : new NoServiceVersionReader();
    }

    /// <summary>A web host with no configuration source of its own, so nothing reaches it except what the closed configuration approved.</summary>
    internal static WebApplicationBuilder ClosedBuilder(string urls)
    {
        var builder = HostBuilders.Closed(urls);
        _ = builder.Services.AddRoutingCore();
        return builder;
    }
}
