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
                && !PassesCompilePendingStart(toolName, editorState))
            {
                return ToolExecutionEditorReadyDecision.Busy(
                    UnityCompileOperationName,
                    toolName,
                    editorState.IsPlaying,
                    editorState.IsPaused,
                    editorState.IsCompiling,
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
                    editorState.IsUpdating);
            }

            return ToolExecutionEditorReadyDecision.Ready(toolName);
        }

        // Why control-play-mode passes a compile that has not started in Play Mode: with Script Changes While
        // Playing set to Recompile After Finished Playing, Unity holds a compile requested in Play Mode until Play
        // Mode ends, so refusing the command that ends Play Mode left a batch Editor with no way out but a
        // restart. No domain reload runs before the compile starts, so the command is as safe there as the
        // toolbar's Play button. Why not dynamic code: the compile can start while that code still runs.
        private static bool PassesCompilePendingStart(string toolName, ToolExecutionEditorState editorState)
        {
            return toolName == UnityCliLoopConstants.TOOL_NAME_CONTROL_PLAY_MODE
                && editorState.IsPlaying
                && editorState.IsCompilePendingStart;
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
        public readonly bool IsCompilePendingStart;
        public readonly bool IsUpdating;
        public readonly bool IsPlaying;
        public readonly bool IsPaused;

        public ToolExecutionEditorState(
            bool isCompiling,
            bool isCompilePendingStart,
            bool isUpdating,
            bool isPlaying,
            bool isPaused)
        {
            IsCompiling = isCompiling;
            IsCompilePendingStart = isCompilePendingStart;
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
        public readonly bool IsUpdating;

        private ToolExecutionEditorReadyDecision(
            bool isReady,
            string runningOperationName,
            string requestedToolName,
            bool isPlaying,
            bool isPaused,
            bool isCompiling,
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
                false);
        }

        public static ToolExecutionEditorReadyDecision Busy(
            string runningOperationName,
            string requestedToolName,
            bool isPlaying,
            bool isPaused,
            bool isCompiling,
            bool isUpdating)
        {
            return new ToolExecutionEditorReadyDecision(
                false,
                runningOperationName,
                requestedToolName,
                isPlaying,
                isPaused,
                isCompiling,
                isUpdating);
        }
    }
}
