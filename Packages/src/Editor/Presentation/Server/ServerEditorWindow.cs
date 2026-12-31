using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

using io.github.hatayama.UnityCliLoop.Application;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Presentation
{
    /// <summary>
    /// Standalone window for server status monitoring and lifecycle control.
    /// Accessible from Window > Unity CLI Loop > Server.
    /// </summary>
    public class ServerEditorWindow : EditorWindow
    {

        private ServerStatusSection _serverStatusSection;
        private ServerControlsSection _serverControlsSection;
        private volatile bool _needsRepaint;
        private static UnityCliLoopServerApplicationService RegisteredServerApplicationService;

        [MenuItem("Window/" + UnityCliLoopConstants.DISPLAY_NAME + "/Server", priority = 2)]
        public static void ShowWindow()
        {
            ServerEditorWindow window = GetWindow<ServerEditorWindow>("Server");
            window.Show();
        }

        internal static void InitializeEditorServices(UnityCliLoopServerApplicationService serverApplicationService)
        {
            UnityEngine.Debug.Assert(
                serverApplicationService != null,
                "serverApplicationService must not be null");

            RegisteredServerApplicationService = serverApplicationService
                ?? throw new System.ArgumentNullException(nameof(serverApplicationService));
        }

        private static UnityCliLoopServerApplicationService GetServerApplicationService()
        {
            if (RegisteredServerApplicationService == null)
            {
                throw new System.InvalidOperationException(
                    UnityCliLoopConstants.DISPLAY_NAME + " server application service is not registered.");
            }

            return RegisteredServerApplicationService;
        }

        private void OnEnable()
        {
            EditorApplication.update += OnEditorUpdate;
            GetServerApplicationService().AddServerStateChangedHandler(OnServerStateChanged);
        }

        private void OnDisable()
        {
            EditorApplication.update -= OnEditorUpdate;
            GetServerApplicationService().RemoveServerStateChangedHandler(OnServerStateChanged);
        }

        private void CreateGUI()
        {
            EditorWindowLayout.AddTo(rootVisualElement, EditorWindowLayoutFile.Server);
            InitializeSections();
            RefreshUI();
        }

        private void OnFocus()
        {
            RefreshUI();
        }

        private void InitializeSections()
        {
            _serverStatusSection = new ServerStatusSection(rootVisualElement);

            _serverControlsSection = new ServerControlsSection(rootVisualElement);
            _serverControlsSection.OnToggleServer += ToggleServer;
        }

        private void RefreshUI()
        {
            if (_serverStatusSection == null)
            {
                return;
            }

            ServerStatusData statusData = CreateServerStatusData();
            _serverStatusSection.Update(statusData);

            ServerControlsData controlsData = CreateServerControlsData();
            _serverControlsSection.Update(controlsData);
        }

        private ServerStatusData CreateServerStatusData()
        {
            bool isRunning = GetServerApplicationService().IsServerRunning;
            string status = isRunning ? "Running" : "Stopped";
            Color statusColor = isRunning ? Color.green : Color.red;

            return new ServerStatusData(isRunning, status, statusColor);
        }

        private ServerControlsData CreateServerControlsData()
        {
            bool isRunning = GetServerApplicationService().IsServerRunning;
            return new ServerControlsData(isRunning);
        }

        private void ToggleServer()
        {
            UnityCliLoopServerApplicationService serverApplicationService = GetServerApplicationService();
            if (serverApplicationService.IsServerRunning)
            {
                serverApplicationService.StopServer();
            }
            else
            {
                StartServer();
            }

            RefreshUI();
        }

        private void StartServer()
        {
            GetServerApplicationService().StartServer();
        }

        private void OnServerStateChanged()
        {
            _needsRepaint = true;
        }

        private void OnEditorUpdate()
        {
            if (!_needsRepaint)
            {
                return;
            }

            _needsRepaint = false;
            RefreshUI();
        }
    }
}
