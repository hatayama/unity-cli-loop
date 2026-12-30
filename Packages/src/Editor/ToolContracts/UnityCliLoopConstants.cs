using System.IO;

namespace io.github.hatayama.UnityCliLoop.ToolContracts
{
    /// <summary>
    /// Central constants for shared package paths, command names, and protocol-independent limits.
    /// </summary>
    public static class UnityCliLoopConstants
    {
        private static UnityEditor.PackageManager.PackageInfo _cachedPackageInfo;

        public static UnityEditor.PackageManager.PackageInfo PackageInfo
        {
            get
            {
                if (_cachedPackageInfo == null)
                {
                    _cachedPackageInfo = UnityEditor.PackageManager.PackageInfo.FindForAssembly(
                        typeof(UnityCliLoopConstants).Assembly);

                    if (_cachedPackageInfo == null)
                    {
                        throw new System.InvalidOperationException(
                            "Failed to resolve PackageInfo for UnityCliLoop. " +
                            "Ensure the package is properly installed via Package Manager.");
                    }
                }
                return _cachedPackageInfo;
            }
        }

        public static string PackageAssetPath => PackageInfo.assetPath;

        public static string PackageResolvedPath => PackageInfo.resolvedPath;

        public const string PROJECT_NAME = "UnityCliLoop";
        public const string PACKAGE_NAME = "io.github.hatayama.uloopmcp";

        // Product name shown in menus, window titles, and messages; keep it equal to displayName in package.json.
        public const string DISPLAY_NAME = "Unity CLI Loop";
        
        // Editor settings
        public const string SETTINGS_FILE_NAME = "UnityCliLoopSettings.json";
        public const string LEGACY_SETTINGS_FILE_NAME = "UnityMcpSettings.json";
        public const string USER_SETTINGS_FOLDER = "UserSettings";

        // Project-scoped (git-shared) settings, stored under the Unity convention
        // ProjectSettings/Packages/<package-name>/settings.json so teams can commit them.
        public const string PROJECT_SETTINGS_FOLDER = "ProjectSettings";
        public const string PROJECT_SETTINGS_PACKAGES_FOLDER = "Packages";
        public const string PROJECT_SETTINGS_FILE_NAME = "settings.json";
        
        // Scripting define symbols
        public const string SCRIPTING_DEFINE_ULOOP_DEBUG = "ULOOP_DEBUG";
        public const string SCRIPTING_DEFINE_HAS_TEST_FRAMEWORK = "ULOOP_HAS_TEST_FRAMEWORK";
        
        // Environment variable keys for development mode
        public const string ENV_KEY_ULOOP_DEBUG = "ULOOP_DEBUG";
        // Reconnection settings
        public const int RECONNECTION_TIMEOUT_SECONDS = 10;

        // .uloop directory
        public const string ULOOP_DIR = ".uloop";
        public const string ULOOP_TOOL_SETTINGS_FILE_NAME = "settings.tools.json";
        public const string ULOOP_TOOLS_CACHE_FILE_NAME = "tools.json";
        public const string ULOOP_PROJECT_RUNNER_PIN_FILE_NAME = "project-runner-pin.json";

        // Command name constants
        public const string TOOL_NAME_COMPILE = "compile";
        public const string TOOL_NAME_CONTROL_PLAY_MODE = "control-play-mode";
        public const string TOOL_NAME_ENABLE_PAUSE_POINT = "enable-pause-point";
        public const string TOOL_NAME_CLEAR_PAUSE_POINT = "clear-pause-point";
        public const string TOOL_NAME_EXECUTE_DYNAMIC_CODE = "execute-dynamic-code";
        public const string TOOL_NAME_GET_HIERARCHY = "get-hierarchy";
        public const string TOOL_NAME_GET_LOGS = "get-logs";
        public const string TOOL_NAME_RUN_TESTS = "run-tests";
        public const string TOOL_NAME_ENABLE_WATCH = "enable-watch";
        public const string TOOL_NAME_CLEAR_WATCH = "clear-watch";
        public const string TOOL_NAME_GET_WATCH_VALUES = "get-watch-values";
        public const string TOOL_NAME_HOT_RELOAD = "hot-reload";
        public const string TOOL_NAME_RECORD_VIDEO = "record-video";
        public const string TOOL_NAME_REPLAY_INPUT = "replay-input";
        public const string TOOL_NAME_PROFILE = "profile";
        public const string COMMAND_NAME_GET_TOOL_DETAILS = "get-tool-details";
        public const string COMMAND_NAME_GET_VERSION = "get-version";
        public const string COMMAND_NAME_GET_COMPILE_STATUS = "get-compile-status";
        public const string COMMAND_NAME_GET_RUN_TESTS_STATUS = "get-run-tests-status";
        public const string COMMAND_NAME_GET_EDITOR_STATUS = "get-editor-status";
        public const string COMMAND_NAME_CANCEL_RUNNING_TOOL = "cancel-running-tool";
        public const string COMMAND_NAME_REPORT_BLOCKING_DIALOG = "report-blocking-dialog";
        public const string COMMAND_NAME_QUIT_EDITOR = "quit-editor";
        public const string COMMAND_NAME_GET_SCRIPT_ASSEMBLIES = "get-script-assemblies";
        public const string COMMAND_NAME_AWAIT_PAUSE_POINT = "await-pause-point";
        public const string SETTINGS_TOOL_NAME_PAUSE_POINT = "pause-point";
        public const string COMMAND_NAME_PAUSE_POINT_STATUS = "pause-point-status";
        public const string COMMAND_NAME_GET_PAUSE_POINT_STATUS = "get-pause-point-status";
        public const string COMMAND_NAME_CLEAR_PAUSE_POINT_STATUS = "clear-pause-point-status";
        public const string COMMAND_NAME_EXTEND_PAUSE_POINT_STATUS = "extend-pause-point-status";
        public const string COMMAND_NAME_SET_CODE_OPTIMIZATION_DEBUG = "set-code-optimization-debug";
        public const string COMMAND_NAME_SET_CODE_OPTIMIZATION_DEBUG_STARTUP =
            "set-code-optimization-debug-startup";

        // Optional package names
        public const string PACKAGE_NAME_TEST_FRAMEWORK = "com.unity.test-framework";

        // File output directories
        public const string OUTPUTS_DIR = "outputs";
        // Built with Path.Combine so Windows never receives an embedded "/" that Path.Combine would keep as-is.
        public static readonly string OUTPUT_ROOT_DIR = Path.Combine(ULOOP_DIR, OUTPUTS_DIR);
        public const string TEST_RESULTS_DIR = "TestResults";
        public const string TEST_LISTS_DIR = "TestLists";
        public const string HIERARCHY_RESULTS_DIR = "HierarchyResults";
        public const string FIND_GAMEOBJECTS_RESULTS_DIR = "FindGameObjectsResults";
        public const string SCREENSHOTS_DIR = "Screenshots";
        public const string VIDEOS_DIR = "Videos";
        public const string VIBE_LOGS_DIR = "VibeLogs";

        // Raycast tool constants
        public const float RAYCAST_DEFAULT_MAX_DISTANCE = 1000f;
        public const string COORDINATE_SYSTEM_TOP_LEFT_GAME_VIEW = "top-left-game-view";
        public const string COORDINATE_SYSTEM_BOTTOM_LEFT_GAME_VIEW = "bottom-left-game-view";
        public const string COORDINATE_CONVERSION_FORMULA_GAME_VIEW_INPUT_TO_UNITY =
            "unity_x = input_x; unity_y = gameViewHeight - input_y";

        // Screenshot tool coordinate constants
        public const string COORDINATE_SYSTEM_TOP_LEFT_WINDOW = "top-left-window";
        public const string SCREENSHOT_RENDERING_TO_INPUT_FORMULA =
            "simulate_mouse_x = image_x / resolutionScale; simulate_mouse_y = image_y / resolutionScale + imageToInputOffsetY";
        public const string SCREENSHOT_WINDOW_TO_INPUT_FORMULA_UNAVAILABLE =
            "unavailable: window screenshots include Unity Editor chrome; use capture-mode rendering for mouse input coordinates";
        public const string SCREENSHOT_DEFAULT_WINDOW_NAME = "Game";
        public const string SCREENSHOT_SIMULATOR_WINDOW_NAME = "Simulator";
        public const string SCREENSHOT_RESOLVED_CAPTURE_MODE_WINDOW = "window";
        public const string SCREENSHOT_RESOLVED_CAPTURE_MODE_RENDERING = "rendering";
        public const string SCREENSHOT_RESOLVED_CAPTURE_MODE_PREFAB = "prefab";
        public const string SCREENSHOT_RESOLVED_CAPTURE_MODE_CAMERA = "camera";
        public const string COORDINATE_SYSTEM_TOP_LEFT_CAMERA_IMAGE = "top-left-camera-image";
        public const string SCREENSHOT_CAMERA_TO_INPUT_FORMULA_UNAVAILABLE =
            "unavailable: camera screenshots show what one camera sees, not the Game View; use capture-mode rendering for mouse input coordinates";
        public const string COORDINATE_SYSTEM_TOP_LEFT_PREFAB_IMAGE = "top-left-prefab-image";
        public const string SCREENSHOT_PREFAB_TO_INPUT_FORMULA_UNAVAILABLE =
            "unavailable: prefab screenshots render the asset in an isolated preview scene, not the Game View";
        public const string SCREENSHOT_PREFAB_DEFAULT_BACKGROUND_COLOR = "#808080";

        public const int CORRELATION_ID_LENGTH = 8;
        public const string GUID_FORMAT_NO_HYPHENS = "N";
        
        public const string ERROR_MESSAGE_DUPLICATE_ASMDEF = "Duplicate asmdef assembly name detected. Unity may not start compilation until duplicates are removed.";
        public const string ERROR_MESSAGE_ASSEMBLY_DEFINITION_IMPORT_ERROR = "Assembly Definition or Assembly Reference import error detected. Unity may not start compilation until asmdef or asmref errors are removed.";
        public const string ERROR_MESSAGE_EXECUTION_IN_PROGRESS = 
            "An earlier snippet is still running inside Unity, so this one did not run. Run it again in a few seconds; " +
            "if the answer repeats, `uloop compile --force-recompile` reloads the scripts and ends the earlier snippet.";
        public const string ERROR_MESSAGE_EXECUTION_CANCELLED = "Execution was cancelled or timed out";
        public const string ERROR_MESSAGE_DYNAMIC_CODE_RUNTIME_RESTARTING =
            "Dynamic-code runtime was disposed during a server reset or domain reload; retry the same command shortly.";
        public const string ERROR_MESSAGE_NO_COMPILED_ASSEMBLY = "No compiled assembly provided";
        public const string ERROR_MESSAGE_NO_EXECUTE_METHOD =
            "The snippet has nothing to run: it has no statements, and none of its types has a public instance method " +
            "Execute() or ExecuteAsync(). Statements can stand next to the types they use; 'return' is optional.";
        public const string ERROR_MESSAGE_FAILED_TO_CREATE_INSTANCE = "Failed to create instance of target type";
        public const string ERROR_MESSAGE_UNSUPPORTED_SIGNATURE = "Execute method signature not supported";

        /// <summary>
        /// Recovery step when execute-dynamic-code receives type declarations without statements.
        /// </summary>
        public static readonly string[] DYNAMIC_CODE_NO_EXECUTE_METHOD_NEXT_ACTIONS =
        {
            "Keep the types, without a namespace around them, and add the statements that use them, e.g. " +
            "--code \"class Probe { public int X = 1; } return new Probe().X;\"",
        };

        /// <summary>
        /// Recovery steps when execute-dynamic-code hits a disposed runtime during reset/reload.
        /// Why this tone: matches compile-wait guidance — retry recovers the result; launch -r is not first-line.
        /// </summary>
        public static readonly string[] DYNAMIC_CODE_RUNTIME_RESTARTING_NEXT_ACTIONS =
        {
            "Retry the same `uloop execute-dynamic-code` shortly — the bridge is restarting after reset or domain reload.",
            "Unity is still running; `uloop launch -r` is not needed for this error.",
        };

        public const int COMPILE_START_TIMEOUT_MS = 5000;
        public const int COMPILE_START_POLL_INTERVAL_MS = 100;
        /// <summary>
        /// Main-thread-ticking milliseconds Unity may report isCompiling without raising
        /// compilationStarted before the request is aborted as COMPILE_NOT_STARTED. Measured in
        /// watchdog polls, so a blocked main thread never counts toward it. Why 60 s: the longest
        /// legitimate gap seen between a compile request and compilationStarted is well under that,
        /// and the CLI brings the Editor to the front at 10 s, which is what recovers the known cause.
        /// </summary>
        public const int COMPILE_START_PENDING_TIMEOUT_MS = 60000;
        public const int COMPILE_FINISH_MISSED_CALLBACK_GRACE_MS = 2000;
        /// <summary>
        /// Wall-clock milliseconds without a new assemblyCompilationFinished callback while Unity
        /// still reports isCompiling, after at least one assembly has finished. Warning only.
        /// </summary>
        public const int COMPILE_ASSEMBLY_PROGRESS_STALL_WARNING_MS = 300000;
        public const int EDITOR_FRAME_WAIT_TIMEOUT_MS = 5000;
        
        public const int MAX_SETTINGS_SIZE_BYTES = 1024 * 16;
        public const string SECURITY_LOG_PREFIX = "[UnityCliLoop Security]";
        
        public static string GenerateCorrelationId()
        {
            return System.Guid.NewGuid().ToString(GUID_FORMAT_NO_HYPHENS)[..CORRELATION_ID_LENGTH];
        }
    }
} 
