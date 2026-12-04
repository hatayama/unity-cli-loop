using System;

using io.github.hatayama.UnityCliLoop.Application;
using io.github.hatayama.UnityCliLoop.Domain;

namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    /// <summary>
    /// Creates Unity Loop Harness Bridge Server Instance instances with the dependencies required by this module.
    /// </summary>
    public sealed class UnityCliLoopBridgeServerInstanceFactory :
        IUnityCliLoopServerInstanceFactory,
        IUnityCliLoopServerLifecycleSource
    {
        public event Action ServerLoopExited;
        private readonly IDomainReloadDetectionService _domainReloadDetectionService;
        private readonly UnityCliLoopToolRegistrarService _toolRegistrarService;
        private readonly EditorExecutionActivity _executionActivity;
        private readonly EditorDialogTracker _dialogTracker;
        private readonly ToolCatalogCachePublisher _toolCatalogCachePublisher;

        internal UnityCliLoopBridgeServerInstanceFactory(
            IDomainReloadDetectionService domainReloadDetectionService,
            UnityCliLoopToolRegistrarService toolRegistrarService,
            EditorExecutionActivity executionActivity,
            EditorDialogTracker dialogTracker,
            ToolCatalogCachePublisher toolCatalogCachePublisher)
        {
            System.Diagnostics.Debug.Assert(domainReloadDetectionService != null, "domainReloadDetectionService must not be null");
            System.Diagnostics.Debug.Assert(toolRegistrarService != null, "toolRegistrarService must not be null");
            System.Diagnostics.Debug.Assert(executionActivity != null, "executionActivity must not be null");
            System.Diagnostics.Debug.Assert(dialogTracker != null, "dialogTracker must not be null");
            System.Diagnostics.Debug.Assert(toolCatalogCachePublisher != null, "toolCatalogCachePublisher must not be null");

            _domainReloadDetectionService = domainReloadDetectionService
                ?? throw new ArgumentNullException(nameof(domainReloadDetectionService));
            _toolRegistrarService = toolRegistrarService
                ?? throw new ArgumentNullException(nameof(toolRegistrarService));
            _executionActivity = executionActivity
                ?? throw new ArgumentNullException(nameof(executionActivity));
            _dialogTracker = dialogTracker
                ?? throw new ArgumentNullException(nameof(dialogTracker));
            _toolCatalogCachePublisher = toolCatalogCachePublisher
                ?? throw new ArgumentNullException(nameof(toolCatalogCachePublisher));
        }

        public IUnityCliLoopServerInstance Create()
        {
            UnityCliLoopBridgeHeartbeatService heartbeatService = new();
            UnityCliLoopBridgeClientDisconnectMonitor clientDisconnectMonitor = new();
            UnityCliLoopExecutionRouter executionRouter = new(
                _toolRegistrarService,
                _executionActivity,
                _dialogTracker,
                _toolCatalogCachePublisher);
            JsonRpcRequestProcessor jsonRpcRequestProcessor = new(executionRouter);
            UnityCliLoopBridgeServer server = new(
                _domainReloadDetectionService,
                jsonRpcRequestProcessor,
                heartbeatService,
                clientDisconnectMonitor);
            server.ServerLoopExited += NotifyServerLoopExited;

            return server;
        }

        private void NotifyServerLoopExited()
        {
            ServerLoopExited?.Invoke();
        }
    }
}
