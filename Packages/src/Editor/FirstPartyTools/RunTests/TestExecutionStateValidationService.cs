using UnityEditor;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Provides Test Execution State Validation operations for its owning module.
    /// </summary>
    public class TestExecutionStateValidationService
    {
        private const string PlayModeBlockedMessage =
            "Tests cannot run while Unity is in Play Mode. Run uloop control-play-mode --action Stop, then run the tests again.";

        // Why Stop and not Play: Play would enter Play Mode, where no tests can run, while Stop outside
        // Play Mode only turns the pause off.
        private const string PausedOutsidePlayModeMessage =
            "PlayMode tests cannot run while the Editor is paused, because the paused game would never advance. " +
            "Run uloop control-play-mode --action Stop to turn the pause off, then run the tests again.";

        private const string UnsavedEditorChangesFailureMessage =
            "Tests cannot run while the editor has unsaved scene or prefab changes. Save or discard these changes before running tests.";
        private const string UnsavedEditorChangesSaveFailureMessage =
            "Tests cannot save unsaved scene or prefab changes before running tests.";
        private const string UnsavedEditorChangesDiscardFailureMessage =
            "Tests cannot discard unsaved scene or prefab changes before running tests.";

        private readonly IEditorUnsavedChangesQuietSaver _unsavedChangesQuietSaver;
        private readonly IEditorUnsavedChangesDiscarder _unsavedChangesDiscarder;

        public TestExecutionStateValidationService()
            : this(new EditorUnsavedChangesQuietSaver(), new EditorUnsavedChangesDiscarder())
        {
        }

        public TestExecutionStateValidationService(
            IEditorUnsavedChangesQuietSaver unsavedChangesQuietSaver,
            IEditorUnsavedChangesDiscarder unsavedChangesDiscarder)
        {
            Debug.Assert(unsavedChangesQuietSaver != null, "unsavedChangesQuietSaver must not be null");
            Debug.Assert(unsavedChangesDiscarder != null, "unsavedChangesDiscarder must not be null");
            _unsavedChangesQuietSaver = unsavedChangesQuietSaver;
            _unsavedChangesDiscarder = unsavedChangesDiscarder;
        }

        protected virtual bool IsPlaying => EditorApplication.isPlaying;
        protected virtual bool IsPaused => EditorApplication.isPaused;
        protected virtual bool IsCompiling => EditorApplication.isCompiling;
        protected virtual bool IsUpdating => EditorApplication.isUpdating;
        protected virtual string[] DetectUnsavedEditorChanges()
        {
            return _unsavedChangesQuietSaver.DetectUnsavedEditorChanges();
        }
        protected virtual ValidationResult SaveUnsavedEditorChanges()
        {
            string[] failedChanges = _unsavedChangesQuietSaver.SaveUnsavedEditorChanges();
            Debug.Assert(failedChanges != null, "Unsaved editor change save must return an array");
            if (failedChanges.Length > 0)
            {
                return ValidationResult.Failure(CreateUnsavedEditorChangesSaveFailureMessage(failedChanges));
            }

            return ValidationResult.Success();
        }

        protected virtual ValidationResult DiscardUnsavedEditorChanges()
        {
            string[] failedChanges = _unsavedChangesDiscarder.DiscardUnsavedEditorChanges();
            Debug.Assert(failedChanges != null, "Unsaved editor change discard must return an array");
            if (failedChanges.Length > 0)
            {
                return ValidationResult.Failure(CreateUnsavedEditorChangesDiscardFailureMessage(failedChanges));
            }

            return ValidationResult.Success();
        }

        /// <summary>
        /// Refuses what a run would refuse because of the Editor state, without saving or discarding anything.
        /// </summary>
        public virtual ValidationResult ValidateWithoutChanges(UnityCliLoopTestMode testMode, RunTestsUnsavedChangesMode unsavedChanges)
        {
            // Why a running compile or update passes: both end on their own, and the CLI's compile waits for them.
            ValidationResult playState = ValidatePlayState(testMode);
            if (!playState.IsValid || unsavedChanges != RunTestsUnsavedChangesMode.fail)
            {
                return playState;
            }

            return ValidateNoUnsavedChanges();
        }

        /// <summary>
        /// Decides whether a run can start, after it saved or discarded unsaved changes as requested.
        /// </summary>
        public virtual ValidationResult Validate(UnityCliLoopTestMode testMode, RunTestsUnsavedChangesMode unsavedChanges)
        {
            if (IsCompiling)
            {
                return ValidationResult.Failure("Tests cannot run while compilation is in progress");
            }

            if (IsUpdating)
            {
                return ValidationResult.Failure("Tests cannot run while the editor is updating");
            }

            ValidationResult playState = ValidatePlayState(testMode);
            if (!playState.IsValid)
            {
                return playState;
            }

            ValidationResult applyResult = ApplyUnsavedChangesMode(unsavedChanges);
            if (!applyResult.IsValid)
            {
                return applyResult;
            }

            return ValidateNoUnsavedChanges();
        }

        private ValidationResult ValidatePlayState(UnityCliLoopTestMode testMode)
        {
            // Why PlayMode tests too: the Test Runner cannot enter Play Mode from Play Mode and never
            // reports the run as finished, which would block the Editor until the timeout.
            if (IsPlaying)
            {
                return ValidationResult.Failure(PlayModeBlockedMessage);
            }

            if (testMode == UnityCliLoopTestMode.PlayMode && IsPaused)
            {
                return ValidationResult.Failure(PausedOutsidePlayModeMessage);
            }

            return ValidationResult.Success();
        }

        private ValidationResult ValidateNoUnsavedChanges()
        {
            string[] unsavedEditorChanges = DetectUnsavedEditorChanges();
            Debug.Assert(unsavedEditorChanges != null, "Unsaved editor change detection must return an array");
            if (unsavedEditorChanges.Length > 0)
            {
                return ValidationResult.Failure(CreateUnsavedEditorChangesFailureMessage(unsavedEditorChanges));
            }

            return ValidationResult.Success();
        }

        private ValidationResult ApplyUnsavedChangesMode(RunTestsUnsavedChangesMode unsavedChanges)
        {
            if (unsavedChanges == RunTestsUnsavedChangesMode.save)
            {
                return SaveUnsavedEditorChanges();
            }

            if (unsavedChanges == RunTestsUnsavedChangesMode.discard)
            {
                return DiscardUnsavedEditorChanges();
            }

            Debug.Assert(
                unsavedChanges == RunTestsUnsavedChangesMode.fail,
                "unsavedChanges must be save, fail, or discard");
            return ValidationResult.Success();
        }

        private static string CreateUnsavedEditorChangesFailureMessage(string[] unsavedEditorChanges)
        {
            Debug.Assert(unsavedEditorChanges != null, "unsavedEditorChanges must not be null");
            Debug.Assert(unsavedEditorChanges.Length > 0, "unsavedEditorChanges must not be empty");

            return UnsavedEditorChangesFailureMessage + " Unsaved changes: " + string.Join(", ", unsavedEditorChanges);
        }

        private static string CreateUnsavedEditorChangesSaveFailureMessage(string[] failedChanges)
        {
            Debug.Assert(failedChanges != null, "failedChanges must not be null");
            Debug.Assert(failedChanges.Length > 0, "failedChanges must not be empty");

            return UnsavedEditorChangesSaveFailureMessage + " Unsaved changes that failed to save: " + string.Join(", ", failedChanges);
        }

        private static string CreateUnsavedEditorChangesDiscardFailureMessage(string[] failedChanges)
        {
            Debug.Assert(failedChanges != null, "failedChanges must not be null");
            Debug.Assert(failedChanges.Length > 0, "failedChanges must not be empty");

            return UnsavedEditorChangesDiscardFailureMessage + " Unsaved changes that failed to discard: " + string.Join(", ", failedChanges);
        }
    }
}
