using System;
using System.Diagnostics;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Domain
{
    /// <summary>
    /// Evaluates editor-state preconditions for tools whose execution can destabilize Unity state transitions.
    /// </summary>
    internal static class ToolExecutionEditorReadyPolicy
    {
        private const string UnityCompileOperationName = "unity-compile";
        private const string UnityAssetDatabaseUpdateOperationName = "unity-asset-database-update";

        [Flags]
        private enum GuardCondition
        {
            None = 0,
            NotCompiling = 1,
            NotUpdating = 2,
        }

        internal static ToolExecutionEditorReadyDecision Evaluate(string toolName, ToolExecutionEditorState editorState)
        {
            Debug.Assert(!string.IsNullOrWhiteSpace(toolName), "toolName must not be null or whitespace");

            GuardCondition condition = GetCondition(toolName);
            if (condition == GuardCondition.None)
            {
                return ToolExecutionEditorReadyDecision.Ready(toolName);
            }

            if ((condition & GuardCondition.NotCompiling) != 0
                && editorState.IsCompiling
                && !PassesHeldCompile(toolName, editorState))
            {
                return ToolExecutionEditorReadyDecision.Busy(
                    UnityCompileOperationName,
                    toolName,
                    editorState.IsPlaying,
                    editorState.IsPaused,
                    editorState.IsCompiling,
                    editorState.IsCompileHeldUntilPlayModeEnds,
                    editorState.IsUpdating);
            }

            if ((condition & GuardCondition.NotUpdating) != 0 && editorState.IsUpdating)
            {
                return ToolExecutionEditorReadyDecision.Busy(
                    UnityAssetDatabaseUpdateOperationName,
                    toolName,
                    editorState.IsPlaying,
                    editorState.IsPaused,
                    editorState.IsCompiling,
                    editorState.IsCompileHeldUntilPlayModeEnds,
                    editorState.IsUpdating);
            }

            return ToolExecutionEditorReadyDecision.Ready(toolName);
        }

        // Why control-play-mode passes a compile Unity holds until Play Mode ends: with Script Changes While Playing
        // set to Recompile After Finished Playing, a compile requested in Play Mode does not start before Play Mode
        // ends, so refusing the command that ends Play Mode left a batch Editor with no way out but a restart. No
        // domain reload runs before that compile starts, so the command is as safe there as the toolbar's Play
        // button. Why not dynamic code: the compile can start while that code still runs. Why IsPlaying again:
        // the pass must never let Play start ahead of a compile, whatever the held flag says.
        private static bool PassesHeldCompile(string toolName, ToolExecutionEditorState editorState)
        {
            return toolName == UnityCliLoopConstants.TOOL_NAME_CONTROL_PLAY_MODE
                && editorState.IsPlaying
                && editorState.IsCompileHeldUntilPlayModeEnds;
        }

        private static GuardCondition GetCondition(string toolName)
        {
            switch (toolName)
            {
                case UnityCliLoopConstants.TOOL_NAME_CONTROL_PLAY_MODE:
                case UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE:
                    return GuardCondition.NotCompiling | GuardCondition.NotUpdating;
                default:
                    return GuardCondition.None;
            }
        }
    }

    /// <summary>
    /// Snapshot of editor state used by the tool execution readiness policy.
    /// </summary>
    internal readonly struct ToolExecutionEditorState
    {
        public readonly bool IsCompiling;
        public readonly bool IsCompileHeldUntilPlayModeEnds;
        public readonly bool IsUpdating;
        public readonly bool IsPlaying;
        public readonly bool IsPaused;

        public ToolExecutionEditorState(
            bool isCompiling,
            bool isCompileHeldUntilPlayModeEnds,
            bool isUpdating,
            bool isPlaying,
            bool isPaused)
        {
            IsCompiling = isCompiling;
            IsCompileHeldUntilPlayModeEnds = isCompileHeldUntilPlayModeEnds;
            IsUpdating = isUpdating;
            IsPlaying = isPlaying;
            IsPaused = isPaused;
        }
    }

    /// <summary>
    /// Result of evaluating whether a tool can execute against the current editor state.
    /// </summary>
    internal readonly struct ToolExecutionEditorReadyDecision
    {
        public readonly bool IsReady;
        public readonly string RunningOperationName;
        public readonly string RequestedToolName;
        public readonly bool IsPlaying;
        public readonly bool IsPaused;
        public readonly bool IsCompiling;
        // True while Unity holds an accepted compile until Play Mode ends (Recompile After Finished Playing); it
        // lets a refusal name the command that ends the hold.
        public readonly bool IsCompileHeldUntilPlayModeEnds;
        public readonly bool IsUpdating;

        private ToolExecutionEditorReadyDecision(
            bool isReady,
            string runningOperationName,
            string requestedToolName,
            bool isPlaying,
            bool isPaused,
            bool isCompiling,
            bool isCompileHeldUntilPlayModeEnds,
            bool isUpdating)
        {
            Debug.Assert(!string.IsNullOrWhiteSpace(requestedToolName), "requestedToolName must not be null or whitespace");
            Debug.Assert(isReady || !string.IsNullOrWhiteSpace(runningOperationName), "runningOperationName must not be null or whitespace for busy decisions");

            IsReady = isReady;
            RunningOperationName = runningOperationName;
            RequestedToolName = requestedToolName;
            IsPlaying = isPlaying;
            IsPaused = isPaused;
            IsCompiling = isCompiling;
            IsCompileHeldUntilPlayModeEnds = isCompileHeldUntilPlayModeEnds;
            IsUpdating = isUpdating;
        }

        public static ToolExecutionEditorReadyDecision Ready(string requestedToolName)
        {
            return new ToolExecutionEditorReadyDecision(
                true,
                string.Empty,
                requestedToolName,
                false,
                false,
                false,
                false,
                false);
        }

        public static ToolExecutionEditorReadyDecision Busy(
            string runningOperationName,
            string requestedToolName,
            bool isPlaying,
            bool isPaused,
            bool isCompiling,
            bool isCompileHeldUntilPlayModeEnds,
            bool isUpdating)
        {
            return new ToolExecutionEditorReadyDecision(
                false,
                runningOperationName,
                requestedToolName,
                isPlaying,
                isPaused,
                isCompiling,
                isCompileHeldUntilPlayModeEnds,
                isUpdating);
        }
    }
}
