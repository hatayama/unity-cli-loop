using System.Collections.Generic;
using Newtonsoft.Json;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Response for dynamic code execution tool

    /// Related classes: ExecuteDynamicCodeTool, ExecuteDynamicCodeSchema
    /// </summary>
    public class ExecuteDynamicCodeResponse : UnityCliLoopToolResponse, IUnityCliLoopTimingResponse
    {
        /// <summary>
        /// The returned value: JSON (a JToken) when it is structured, otherwise its text.
        /// </summary>
        public object Result { get; set; }

        /// <summary>What Result leaves out of the returned value.</summary>
        public string ResultOmitted { get; set; }

        /// <summary>What became of the changes the snippet made in the open scenes.</summary>
        public string SceneChanges { get; set; }

        /// <summary>Log messages</summary>
        public List<string> Logs { get; set; } = new();

        /// <summary>
        /// Values a dynamic-code snippet explicitly saved before its execution completed or failed.
        /// </summary>
        public Dictionary<string, string> PartialResults { get; set; } = new();
        
        /// <summary>Compilation errors</summary>
        public List<CompilationErrorDto> CompilationErrors { get; set; } = new();
        
        /// <summary>Error message (on failure)</summary>
        public string ErrorMessage { get; set; }

        /// <summary>
        /// Optional guidance when the current Editor focus state can affect execution progress.
        /// </summary>
        public string Warning { get; set; } = string.Empty;

        /// <summary>
        /// Code formatted for compilation
        /// (After extracting/moving using statements and applying class/method wrapping).
        /// Set only when a compilation error points outside the user snippet, where the caller
        /// needs the wrapped form to see what the compiler saw.
        /// </summary>
        public string UpdatedCode { get; set; }

        /// <summary>
        /// Why: the native CLI needs an explicit Unity-side reload signal before it can safely wait.
        /// </summary>
        [JsonProperty("DomainReloadWaitRequired")]
        public bool DomainReloadWaitRequired { get; set; } = false;

        /// <summary>
        /// Optional recovery steps when execution cannot complete automatically.
        /// </summary>
        public string[] NextActions { get; set; }

        /// <summary>
        /// Whether Play Mode is running as this response is returned. Always serialized so a
        /// stopped versus playing Editor is visible even when EditorPaused is omitted.
        /// </summary>
        public bool EditorPlaying { get; set; }

        /// <summary>
        /// Whether the Editor is paused as this response is returned. Lets an agent recognize a
        /// post-interrupt state (e.g. a pause point hit during this execution) instead of mistaking
        /// stale-looking results for a bug.
        /// </summary>
        public bool EditorPaused { get; set; } = false;

        /// <summary>
        /// The pause point id responsible for the current pause, when EditorPaused is caused by a
        /// pause-point hit. Empty when the Editor is not paused, or is paused for an unrelated reason.
        /// </summary>
        public string ActivePausePointId { get; set; } = string.Empty;

        /// <summary>
        /// Lightweight internal timings for benchmark comparison.
        /// </summary>
        [JsonProperty("Timings")]
        public List<string> Timings { get; set; } = new();

        public bool EmitTimingsInJsonResponse { get; set; } = false;

        bool IUnityCliLoopTimingResponse.EmitsTimingsInJsonResponse => EmitTimingsInJsonResponse;

        public void AddTiming(string timing)
        {
            if (Timings == null)
            {
                Timings = new List<string>();
            }

            Timings.Add(timing);
        }

        // Keep timings available in memory for diagnostics and readiness decisions
        // while avoiding noisy default payloads for normal execute-dynamic-code users.
        public bool ShouldSerializeTimings()
        {
            return EmitTimingsInJsonResponse && Timings != null && Timings.Count > 0;
        }

        public bool ShouldSerializeResultOmitted()
        {
            return !string.IsNullOrEmpty(ResultOmitted);
        }

        public bool ShouldSerializeSceneChanges()
        {
            return !string.IsNullOrEmpty(SceneChanges);
        }

        public bool ShouldSerializePartialResults()
        {
            return PartialResults != null && PartialResults.Count > 0;
        }

        public bool ShouldSerializeEmitTimingsInJsonResponse()
        {
            return false;
        }

        public bool ShouldSerializeDomainReloadWaitRequired()
        {
            return DomainReloadWaitRequired;
        }

        public bool ShouldSerializeNextActions()
        {
            return NextActions != null && NextActions.Length > 0;
        }

        public bool ShouldSerializeEditorPaused()
        {
            return EditorPaused;
        }

        public bool ShouldSerializeActivePausePointId()
        {
            return !string.IsNullOrEmpty(ActivePausePointId);
        }

        public bool ShouldSerializeWarning()
        {
            return !string.IsNullOrEmpty(Warning);
        }

        public bool ShouldSerializeUpdatedCode()
        {
            return !string.IsNullOrEmpty(UpdatedCode);
        }
    }
    
    /// <summary>
    /// DTO for compilation error information
    /// </summary>
    public class CompilationErrorDto
    {
        /// <summary>Error message</summary>
        public string Message { get; set; }
        
        /// <summary>Line number</summary>
        public int Line { get; set; }
        
        /// <summary>Column number</summary>
        public int Column { get; set; }
        
        /// <summary>Compiler error code (e.g., CS0103)</summary>
        public string ErrorCode { get; set; }

        /// <summary>Optional hint for resolving the error</summary>
        public string Hint { get; set; }

        /// <summary>Suggested fixes (e.g., add using or qualify)</summary>
        public List<string> Suggestions { get; set; } = new();

        /// <summary>Context lines around the error with a caret pointer</summary>
        public string Context { get; set; }

        /// <summary>Pointer column for caret rendering (1-based)</summary>
        public int PointerColumn { get; set; }
    }
}
