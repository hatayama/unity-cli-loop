using System.ComponentModel;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Schema for RunTests command parameters
    /// Provides type-safe parameter access with default values
    /// </summary>
    public class RunTestsSchema : UnityCliLoopToolSchema
    {
        /// <summary>
        /// Test mode - EditMode(0), PlayMode(1). All(2) is for the CLI, which asks for each mode in a request of its own.
        /// </summary>
        public UnityCliLoopTestMode TestMode { get; set; } = UnityCliLoopTestMode.EditMode;

        /// <summary>
        /// Type of test filter - all(0), exact(1), regex(2), assembly(3), class(4), category(5)
        /// </summary>
        public TestFilterType FilterType { get; set; } = TestFilterType.all;

        /// <summary>
        /// Filter value (specify when filterType is not all)
        /// • exact: Individual test method name (e.g.: io.github.hatayama.UnityCliLoop.ConsoleLogRetrieverTests.GetAllLogs_WithMaskAllOff_StillReturnsAllLogs)
        /// • regex: Class name or namespace (e.g.: io.github.hatayama.UnityCliLoop.ConsoleLogRetrieverTests, io.github.hatayama.UnityCliLoop)
        /// • assembly: Assembly name (e.g.: UnityCliLoop.Tests.Editor)
        /// • class: Test class name, bare or namespace-qualified (e.g.: ConsoleLogRetrieverTests)
        /// • category: Category of the test, its fixture, or its assembly (e.g.: Smoke)
        /// </summary>
        public string FilterValue { get; set; } = "";

        /// <summary>
        /// How to handle unsaved Scene and Prefab Stage changes before running tests.
        /// </summary>
        public RunTestsUnsavedChangesMode UnsavedChanges { get; set; } = RunTestsUnsavedChangesMode.save;

        /// <summary>
        /// Maximum seconds to wait for Unity Test Runner RunFinished before canceling the await.
        /// Kept below the CLI absolute response timeout so hung runs free the single-flight slot first.
        /// </summary>
        public int TimeoutSeconds { get; set; } = RunTestsExecutionTimeout.DefaultTimeoutSeconds;

        /// <summary>
        /// When true and TestMode is PlayMode, keeps the project's Enter Play Mode settings instead of forcing Domain Reload off; a Domain Reload during the run is survived by storing the result in SessionState for CLI polling. Ignored for EditMode.
        /// </summary>
        public bool RespectEnterPlayModeSettings { get; set; } = false;

        /// <summary>
        /// When true, reruns only the tests that failed or were inconclusive in the most recent completed run of the same TestMode, plus whole fixtures whose OneTimeSetUp or OneTimeTearDown failed. Cannot be combined with FilterType or FilterValue.
        /// </summary>
        public bool RerunFailed { get; set; } = false;

        /// <summary>
        /// When true, leaves the project's log stack trace settings in place during the run. By default run-tests turns them off, because each stack trace grows the Editor's native memory and Editor.log, and only an Editor restart frees that memory.
        /// </summary>
        public bool LogStackTraces { get; set; } = false;

        /// <summary>
        /// When true, answers which tests exist and runs none. Works with TestMode and every FilterType; cannot be combined with the options that only affect a run.
        /// </summary>
        public bool ListOnly { get; set; } = false;

        /// <summary>
        /// Internal request identifier used for delayed result recovery across domain reload.
        /// </summary>
        [Browsable(false)]
        public string RequestId { get; set; } = "";

        /// <summary>
        /// Internal flag the CLI sets before its compile: answers whether the request would be refused, and changes nothing.
        /// </summary>
        [Browsable(false)]
        public bool CheckOnly { get; set; } = false;

        /// <summary>
        /// Internal selection the CLI makes for --affected: the classes a change can affect, each as "Namespace.Class, Assembly". Null runs the tests that the filter selects.
        /// </summary>
        [Browsable(false)]
        public string[] AffectedClasses { get; set; } = null;

        /// <summary>
        /// Internal flag the CLI sets when the same command also asks for the other TestMode, in a request of its own: the answer then does not advise the caller to try that mode.
        /// </summary>
        [Browsable(false)]
        public bool CoversOtherMode { get; set; } = false;
    }
} 
