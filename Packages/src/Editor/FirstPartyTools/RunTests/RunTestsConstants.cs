namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Shared run-tests response limits and user-facing message formats.
    /// </summary>
    internal static class RunTestsConstants
    {
        public const int FailedTestDetailsLimit = 10;

        public const string DomainReloadRecoveredWarning =
            "The run entered Play Mode with a Domain Reload, so the result was recovered from SessionState after the reload. Pause-point and hot-reload notes were not evaluated for this run.";

        public const int UnfilteredTestNamesLimit = 20;

        public const int CategoriesLimit = 50;

        // The category that the Test Framework gives a test without any.
        public const string UncategorizedName = "Uncategorized";

        public const int PredefinedAssemblyTestSampleLimit = 5;

        // Why these four names: Unity compiles scripts with no .asmdef into these
        // predefined assemblies. Tests that land there are the subject of the
        // zero-discovery notice.
        internal const string PredefinedAssemblyCSharpName = "Assembly-CSharp";
        internal const string PredefinedAssemblyCSharpEditorName = "Assembly-CSharp-Editor";
        internal const string PredefinedAssemblyCSharpFirstpassName = "Assembly-CSharp-firstpass";
        internal const string PredefinedAssemblyCSharpEditorFirstpassName = "Assembly-CSharp-Editor-firstpass";

        // Why a leading space: appended after the existing no-tests Message and
        // after any asmdef hints. AppendIfNeeded inserts a period when the current
        // message has no terminator, so this space stays as-is.
        // Why "could not discover them" is always true here: this notice is emitted
        // only on zero-discovery. A PlayMode run with legacy playModeTestRunnerEnabled=1
        // can discover predefined-assembly tests; that path is not zero-discovery, so
        // the notice would not appear. The claim is scoped to this run, not a
        // universal "never discovers".
        internal const string PredefinedAssemblyTestNoticeFormat =
            " Additionally, {0} NUnit test method(s) are compiled into predefined assemblies rather than any test assembly, so this run could not discover them: {1}. Move these scripts into a folder whose .asmdef has Test Assemblies enabled (EditMode tests target the Editor platform only), reference the assemblies under test, then run 'uloop compile' and rerun the tests.";

        // Format: proposed asset path. Appended after the asmdef hints and the predefined-assembly
        // notice, so it inherits their leading-space convention.
        internal const string TestAsmdefProposalNoticeFormat =
            " No test assembly exists for this TestMode, so no test script can be discovered until one is added. ProposedTestAsmdef holds a ready-to-write .asmdef for {0}: save it there, move the test scripts under that folder, then run 'uloop compile' and rerun the tests.";

        // Why a listing timeout instead of --timeout-seconds: RetrieveTestList is a catalog
        // callback, not a test run. Waiting the full run timeout would stall a no-tests
        // response for minutes when the callback never arrives.
        public const int UnfilteredTestListRetrieveTimeoutMilliseconds = 10000;

        // Format: listed count, total failed count. Emitted when FailedCount exceeds the
        // listed cap so the truncation is never silent.
        public const string FailedTestDetailsTruncatedMessageFormat =
            "first {0} of {1} failures listed; see XmlPath for full results.";

        // Format: TestMode, seconds.
        public const string TestListNotRetrievedMessageFormat =
            "Unity did not return the {0} test list within {1} seconds. Pass a larger --timeout-seconds, or restart with `uloop launch -r` if Unity is stuck.";

        // Format: FilterType, FilterValue, UnfilteredTestCount, what to compare the value against.
        public const string NoTestsMatchedFilterMessageFormat =
            "No tests matched FilterType '{0}' with FilterValue '{1}'. {2} test(s) exist in this TestMode without the filter; {3}";

        public const string CompareTestNamesHint = "compare UnfilteredTestNames against the filter value.";

        public const string CompareCategoriesHint = "UnfilteredCategories names their categories.";

        // Format: listed count, total category count.
        public const string CompareLargestCategoriesHintFormat =
            "UnfilteredCategories names the {0} largest of their {1} categories.";

        // Format: the test mode argument of the rerun command, empty for EditMode.
        public const string MissingFailureLocationNoticeFormat =
            "A failure raised only by a logged error or exception has no File or Line, because run-tests turns Unity log stack traces off by default. A rerun that keeps the project's stack trace settings can locate those failures: uloop run-tests {0}--rerun-failed --log-stack-traces";

        // Format: active hot-reload change count at test-run start. Policy-form because
        // response construction was measured to run before any deferred domain reload.
        public const string HotReloadDiscardWarningFormat =
            "{0} active hot-reload change(s) were live during this test run. If script changes were imported during the run, the deferred domain reload that follows it discards every active hot-reload change, including introduced types - check 'uloop hot-reload --status' and re-apply, or run 'uloop compile' to bake them in.";
    }
}
