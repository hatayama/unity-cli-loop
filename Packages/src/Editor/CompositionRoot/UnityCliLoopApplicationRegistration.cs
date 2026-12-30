using System.Threading.Tasks;

using io.github.hatayama.UnityCliLoop.Application;
using io.github.hatayama.UnityCliLoop.Domain;
using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.Infrastructure;
using io.github.hatayama.UnityCliLoop.ToolContracts;
using ApplicationRegistrar = io.github.hatayama.UnityCliLoop.Application.UnityCliLoopToolRegistrar;
using ToolContractsRegistrar = io.github.hatayama.UnityCliLoop.ToolContracts.UnityCliLoopToolRegistrar;

namespace io.github.hatayama.UnityCliLoop.CompositionRoot
{
    /// <summary>
    /// Provides Unity CLI Loop Application Registration behavior for Unity CLI Loop.
    /// </summary>
    internal sealed class UnityCliLoopApplicationRegistration
    {
        internal UnityCliLoopApplicationServices Register()
        {
            VibeLogger.InitializeForEditorStartup();
            IToolSettingsPort toolSettingsPort = new ToolSettingsRepository();
            IUnityCliLoopEditorSettingsPort editorSettingsPort = new UnityCliLoopEditorSettingsRepository();
            string projectSettingsDirectory = System.IO.Path.Combine(
                UnityCliLoopConstants.PROJECT_SETTINGS_FOLDER,
                UnityCliLoopConstants.PROJECT_SETTINGS_PACKAGES_FOLDER,
                UnityCliLoopConstants.PACKAGE_NAME);
            IUnityCliLoopProjectSettingsPort projectSettingsPort =
                new UnityCliLoopProjectSettingsRepository(projectSettingsDirectory);
            ISessionFlagsRepository sessionFlagsRepository = new UnityCliLoopSessionFlagsRepository();
            ICompileResultSessionRepository compileResultSessionRepository =
                new UnityCliLoopCompileResultSessionRepository();
            IPendingCompileSessionRepository pendingCompileSessionRepository =
                new UnityCliLoopPendingCompileSessionRepository();
            IRunTestsSessionRepository runTestsSessionRepository =
                new UnityCliLoopRunTestsSessionRepository();
            UnityCliLoopCompileSessionLifecycleService compileSessionLifecycleService = new(
                sessionFlagsRepository,
                compileResultSessionRepository,
                pendingCompileSessionRepository);
            UnityCliLoopSessionFlagsFacade.RegisterRepository(sessionFlagsRepository);
            UnityCliLoopCompileResultSessionRepositoryFacade.RegisterRepository(compileResultSessionRepository);
            UnityCliLoopPendingCompileSessionRepositoryFacade.RegisterRepository(pendingCompileSessionRepository);
            UnityCliLoopRunTestsSessionRepositoryFacade.RegisterRepository(runTestsSessionRepository);
            UnityCliLoopCompileSessionLifecycleFacade.RegisterService(compileSessionLifecycleService);
            UnityCliLoopFirstPartyServerLifecycleBinding firstPartyServerLifecycle = new(new ProjectIpcWarmupClient());
            DomainReloadDetectionFileService domainReloadDetectionService = new(
                sessionFlagsRepository,
                pendingCompileSessionRepository,
                compileSessionLifecycleService);
            MainThreadSwitcher.RegisterService(new EditorMainThreadDispatcher());
            EditorRuntimeStateService editorRuntimeStateService = new();
            UnityCliLoopToolRegistrarService toolRegistrarService = new(
                new SkillInstallLayoutInternalToolNameProvider(),
                toolSettingsPort,
                new UnityCliLoopToolExecutionService(
                    editorRuntimeStateService,
                    watchdog: new MainThreadEntryWatchdog(
                        new EditorMainThreadLivenessPort(),
                        ct => Task.Delay(MainThreadEntryWatchdog.PollInterval, ct))),
                UnityCliLoopToolDiscovery.DiscoverTools);
            ApplicationRegistrar.RegisterService(toolRegistrarService);
            ToolContractsRegistrar.RegisterService(toolRegistrarService);
            ToolSettingsUseCase toolSettingsUseCase = new(
                toolSettingsPort,
                toolRegistrarService,
                new SkillInstallLayoutToolSkillDescriptionProvider());
            ISkillSetupPort skillSetupPort = new ToolSkillSetupService(toolSettingsPort);
            SkillSetupUseCase skillSetupUseCase = new(skillSetupPort);
            ThirdPartyToolMigrationUseCase thirdPartyToolMigrationUseCase =
                new(new ThirdPartyToolMigrationFileService());
            IThirdPartyToolMigrationAutoScanSeedRepository thirdPartyToolMigrationAutoScanSeedRepository =
                new UnityCliLoopThirdPartyToolMigrationAutoScanSeedRepository();
            CliPinReaderService cliPinReaderService = new();
            CliSetupApplicationService cliSetupApplicationService = new(
                new CliInstallationDetector(cliPinReaderService),
                new NativeCliInstallerService(),
                cliPinReaderService);
            EditorExecutionActivity executionActivity = EditorExecutionActivity.CreateForEditor();
            IdleBatchEditorRest.RegisterForEditorStartup(executionActivity);
            EditorDialogTracker dialogTracker = new();
            new EditorDialogEventsSubscriber(dialogTracker).Subscribe();
            ToolCatalogCachePublisher toolCatalogCachePublisher = ToolCatalogCachePublisher.CreateForEditor();
            UnityCliLoopBridgeServerInstanceFactory bridgeServerFactory = new(
                domainReloadDetectionService,
                toolRegistrarService,
                executionActivity,
                dialogTracker,
                toolCatalogCachePublisher);
            ToolResettingServerInstanceFactory serverFactory = new(
                bridgeServerFactory,
                FirstPartyToolsEditorStartup.ResetServerScopedServices);
            UnityCliLoopServerLifecycleRegistryService lifecycleRegistry = new();
            lifecycleRegistry.RegisterSource(bridgeServerFactory);
            UnityCliLoopServerStartupService serverStartupService = new(
                serverFactory,
                sessionFlagsRepository);
            UnityCliLoopServerInitializationUseCase serverInitializationUseCase = new(
                new EditorSecurityValidationService(),
                serverStartupService);
            UnityCliLoopServerShutdownUseCase serverShutdownUseCase = new(serverStartupService);
            SessionRecoveryService sessionRecoveryService = new(
                domainReloadDetectionService,
                sessionFlagsRepository);
            DomainReloadRecoveryUseCase domainReloadRecoveryUseCase = new(
                sessionRecoveryService,
                domainReloadDetectionService,
                sessionFlagsRepository);
            UnityCliLoopServerReadinessService serverReadinessService = new(
                lifecycleRegistry,
                firstPartyServerLifecycle);
            UnityCliLoopServerStartupProtectionService startupProtectionService = new();
            UnityCliLoopServerRecoveryTrackingService recoveryTrackingService = new(sessionFlagsRepository);
            UnityCliLoopServerControllerService controllerService = new(
                serverFactory,
                lifecycleRegistry,
                domainReloadDetectionService,
                sessionFlagsRepository,
                serverInitializationUseCase,
                serverShutdownUseCase,
                sessionRecoveryService,
                domainReloadRecoveryUseCase,
                toolRegistrarService,
                serverReadinessService,
                startupProtectionService,
                recoveryTrackingService,
                firstPartyServerLifecycle,
                DomainReloadDurationMonitor.CreateForEditor());
            UnityCliLoopServerApplicationService applicationService = new(controllerService);
            controllerService.InitializeForEditorStartup();
            // Why off the main thread: the skill scan and JSON serialization behind the cache ran inside
            // every domain reload, including the ones no CLI command asked for. Commands of this domain
            // wait for the write instead, through the publisher the server factory holds.
            toolCatalogCachePublisher.StartPublish(toolRegistrarService);

            return new UnityCliLoopApplicationServices(
                domainReloadDetectionService,
                editorSettingsPort,
                projectSettingsPort,
                sessionFlagsRepository,
                thirdPartyToolMigrationAutoScanSeedRepository,
                applicationService,
                cliSetupApplicationService,
                toolSettingsUseCase,
                skillSetupUseCase,
                thirdPartyToolMigrationUseCase,
                executionActivity,
                editorRuntimeStateService);
        }
    }

    internal sealed class UnityCliLoopApplicationServices
    {
        internal UnityCliLoopApplicationServices(
            IDomainReloadDetectionService domainReloadDetectionService,
            IUnityCliLoopEditorSettingsPort editorSettingsPort,
            IUnityCliLoopProjectSettingsPort projectSettingsPort,
            ISessionFlagsRepository sessionFlagsRepository,
            IThirdPartyToolMigrationAutoScanSeedRepository thirdPartyToolMigrationAutoScanSeedRepository,
            UnityCliLoopServerApplicationService serverApplicationService,
            CliSetupApplicationService cliSetupApplicationService,
            ToolSettingsUseCase toolSettingsUseCase,
            SkillSetupUseCase skillSetupUseCase,
            ThirdPartyToolMigrationUseCase thirdPartyToolMigrationUseCase,
            EditorExecutionActivity executionActivity,
            IEditorRuntimeStatePort editorRuntimeState)
        {
            DomainReloadDetectionService = domainReloadDetectionService;
            EditorSettingsPort = editorSettingsPort;
            ProjectSettingsPort = projectSettingsPort;
            SessionFlagsRepository = sessionFlagsRepository;
            ThirdPartyToolMigrationAutoScanSeedRepository = thirdPartyToolMigrationAutoScanSeedRepository;
            ServerApplicationService = serverApplicationService;
            CliSetupApplicationService = cliSetupApplicationService;
            ToolSettingsUseCase = toolSettingsUseCase;
            SkillSetupUseCase = skillSetupUseCase;
            ThirdPartyToolMigrationUseCase = thirdPartyToolMigrationUseCase;
            ExecutionActivity = executionActivity;
            EditorRuntimeState = editorRuntimeState;
        }

        internal IDomainReloadDetectionService DomainReloadDetectionService { get; }
        internal IUnityCliLoopEditorSettingsPort EditorSettingsPort { get; }
        internal IUnityCliLoopProjectSettingsPort ProjectSettingsPort { get; }
        internal ISessionFlagsRepository SessionFlagsRepository { get; }
        internal IThirdPartyToolMigrationAutoScanSeedRepository ThirdPartyToolMigrationAutoScanSeedRepository { get; }
        internal UnityCliLoopServerApplicationService ServerApplicationService { get; }
        internal CliSetupApplicationService CliSetupApplicationService { get; }
        internal ToolSettingsUseCase ToolSettingsUseCase { get; }
        internal SkillSetupUseCase SkillSetupUseCase { get; }
        internal ThirdPartyToolMigrationUseCase ThirdPartyToolMigrationUseCase { get; }
        internal EditorExecutionActivity ExecutionActivity { get; }
        internal IEditorRuntimeStatePort EditorRuntimeState { get; }
    }
}
