using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.Domain;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    public sealed class ToolExecutionEditorReadyPolicyTests
    {
        [Test]
        public void Evaluate_WhenDynamicCodeRunsDuringCompilation_ShouldReturnCompileBusyDecision()
        {
            // Tests that compile-time editor state is reported as a retryable tool busy decision.
            ToolExecutionEditorState editorState = new ToolExecutionEditorState(
                isCompiling: true,
                isCompilePendingStart: false,
                isUpdating: false,
                isPlaying: false,
                isPaused: false);

            ToolExecutionEditorReadyDecision decision = ToolExecutionEditorReadyPolicy.Evaluate(
                UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE,
                editorState);

            Assert.That(decision.IsReady, Is.False);
            Assert.That(decision.RunningOperationName, Is.EqualTo("unity-compile"));
            Assert.That(decision.RequestedToolName, Is.EqualTo(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE));
        }

        [Test]
        public void Evaluate_WhenPlayModeControlRunsDuringEditorUpdate_ShouldReturnAssetUpdateBusyDecision()
        {
            // Tests that asset-update editor state is reported as a retryable tool busy decision.
            ToolExecutionEditorState editorState = new ToolExecutionEditorState(
                isCompiling: false,
                isCompilePendingStart: false,
                isUpdating: true,
                isPlaying: true,
                isPaused: true);

            ToolExecutionEditorReadyDecision decision = ToolExecutionEditorReadyPolicy.Evaluate(
                UnityCliLoopConstants.TOOL_NAME_CONTROL_PLAY_MODE,
                editorState);

            Assert.That(decision.IsReady, Is.False);
            Assert.That(decision.RunningOperationName, Is.EqualTo("unity-asset-database-update"));
            Assert.That(decision.RequestedToolName, Is.EqualTo(UnityCliLoopConstants.TOOL_NAME_CONTROL_PLAY_MODE));
            Assert.That(decision.IsPlaying, Is.True);
            Assert.That(decision.IsPaused, Is.True);
        }

        [Test]
        public void Evaluate_WhenDynamicCodeRunsDuringCompilationAndUpdate_ShouldReportBothEditorFlags()
        {
            // Verifies busy decisions copy live compile and import flags instead of inferring mutual exclusion.
            ToolExecutionEditorState editorState = new ToolExecutionEditorState(
                isCompiling: true,
                isCompilePendingStart: false,
                isUpdating: true,
                isPlaying: false,
                isPaused: false);

            ToolExecutionEditorReadyDecision decision = ToolExecutionEditorReadyPolicy.Evaluate(
                UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE,
                editorState);

            Assert.That(decision.IsReady, Is.False);
            Assert.That(decision.IsCompiling, Is.True);
            Assert.That(decision.IsUpdating, Is.True);
        }

        [Test]
        public void Evaluate_WhenReadOnlyToolRunsDuringBusyEditorState_ShouldReturnReadyDecision()
        {
            // Tests that read-only tools bypass state guards that only protect mutating commands.
            ToolExecutionEditorState editorState = new ToolExecutionEditorState(
                isCompiling: true,
                isCompilePendingStart: false,
                isUpdating: true,
                isPlaying: false,
                isPaused: false);

            ToolExecutionEditorReadyDecision decision = ToolExecutionEditorReadyPolicy.Evaluate(
                "get-logs",
                editorState);

            Assert.That(decision.IsReady, Is.True);
            Assert.That(decision.RequestedToolName, Is.EqualTo("get-logs"));
        }
        /// <summary>
        /// Verifies control-play-mode passes while Unity holds a compile that has not started in Play Mode, so a
        /// Stop can release a compile Unity runs only after Play Mode ends.
        /// </summary>
        [Test]
        public void Evaluate_WhenPlayModeControlRunsWhilePlayingWithCompilePendingStart_ShouldReturnReadyDecision()
        {
            ToolExecutionEditorState editorState = new ToolExecutionEditorState(
                isCompiling: true,
                isCompilePendingStart: true,
                isUpdating: false,
                isPlaying: true,
                isPaused: false);

            ToolExecutionEditorReadyDecision decision = ToolExecutionEditorReadyPolicy.Evaluate(
                UnityCliLoopConstants.TOOL_NAME_CONTROL_PLAY_MODE,
                editorState);

            Assert.That(decision.IsReady, Is.True);
            Assert.That(decision.RequestedToolName, Is.EqualTo(UnityCliLoopConstants.TOOL_NAME_CONTROL_PLAY_MODE));
        }

        /// <summary>
        /// Verifies a compile that has started in Play Mode still blocks control-play-mode, because a domain reload
        /// follows it.
        /// </summary>
        [Test]
        public void Evaluate_WhenPlayModeControlRunsWhilePlayingWithCompileRunning_ShouldReturnCompileBusyDecision()
        {
            ToolExecutionEditorState editorState = new ToolExecutionEditorState(
                isCompiling: true,
                isCompilePendingStart: false,
                isUpdating: false,
                isPlaying: true,
                isPaused: false);

            ToolExecutionEditorReadyDecision decision = ToolExecutionEditorReadyPolicy.Evaluate(
                UnityCliLoopConstants.TOOL_NAME_CONTROL_PLAY_MODE,
                editorState);

            Assert.That(decision.IsReady, Is.False);
            Assert.That(decision.RunningOperationName, Is.EqualTo("unity-compile"));
        }

        /// <summary>
        /// Verifies a compile that has not started still blocks control-play-mode outside Play Mode, so Play never
        /// starts ahead of a pending compile.
        /// </summary>
        [Test]
        public void Evaluate_WhenPlayModeControlRunsInEditModeWithCompilePendingStart_ShouldReturnCompileBusyDecision()
        {
            ToolExecutionEditorState editorState = new ToolExecutionEditorState(
                isCompiling: true,
                isCompilePendingStart: true,
                isUpdating: false,
                isPlaying: false,
                isPaused: false);

            ToolExecutionEditorReadyDecision decision = ToolExecutionEditorReadyPolicy.Evaluate(
                UnityCliLoopConstants.TOOL_NAME_CONTROL_PLAY_MODE,
                editorState);

            Assert.That(decision.IsReady, Is.False);
            Assert.That(decision.RunningOperationName, Is.EqualTo("unity-compile"));
        }

        /// <summary>
        /// Verifies only control-play-mode passes a compile that has not started in Play Mode; dynamic code stays
        /// blocked because the compile can start while it runs.
        /// </summary>
        [Test]
        public void Evaluate_WhenDynamicCodeRunsWhilePlayingWithCompilePendingStart_ShouldReturnCompileBusyDecision()
        {
            ToolExecutionEditorState editorState = new ToolExecutionEditorState(
                isCompiling: true,
                isCompilePendingStart: true,
                isUpdating: false,
                isPlaying: true,
                isPaused: false);

            ToolExecutionEditorReadyDecision decision = ToolExecutionEditorReadyPolicy.Evaluate(
                UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE,
                editorState);

            Assert.That(decision.IsReady, Is.False);
            Assert.That(decision.RunningOperationName, Is.EqualTo("unity-compile"));
        }

        /// <summary>
        /// Verifies letting control-play-mode past a compile that has not started keeps the asset-update guard.
        /// </summary>
        [Test]
        public void Evaluate_WhenPlayModeControlRunsWhilePlayingWithCompilePendingStartDuringUpdate_ShouldReturnAssetUpdateBusyDecision()
        {
            ToolExecutionEditorState editorState = new ToolExecutionEditorState(
                isCompiling: true,
                isCompilePendingStart: true,
                isUpdating: true,
                isPlaying: true,
                isPaused: false);

            ToolExecutionEditorReadyDecision decision = ToolExecutionEditorReadyPolicy.Evaluate(
                UnityCliLoopConstants.TOOL_NAME_CONTROL_PLAY_MODE,
                editorState);

            Assert.That(decision.IsReady, Is.False);
            Assert.That(decision.RunningOperationName, Is.EqualTo("unity-asset-database-update"));
        }
    }
}
