using Newtonsoft.Json;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Carries the response data returned by the Find Game Objects tool.
    /// </summary>
    public class FindGameObjectsResponse : UnityCliLoopToolResponse
    {
        // The searched prefab or model asset; left out of the answer when the search ran on the open scenes or prefab.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string PrefabPath { get; set; }

        public FindGameObjectResult[] Results { get; set; }

        public int TotalFound { get; set; }

        // True when more GameObjects matched than MaxCount let the search return.
        public bool HasMore { get; set; }

        public string ErrorMessage { get; set; }

        // For multiple selection file output
        public string ResultsFilePath { get; set; }

        public string Message { get; set; }

        // Processing errors for objects that failed to serialize
        public ProcessingError[] ProcessingErrors { get; set; }
    }

    /// <summary>
    /// Carries the result data produced by Find Game Object behavior.
    /// </summary>
    public class FindGameObjectResult
    {
        public string Name { get; set; }

        public string Path { get; set; }

        public bool ActiveSelf { get; set; }

        public bool ActiveInHierarchy { get; set; }

        public string Tag { get; set; }

        public int Layer { get; set; }

        public ComponentInfo[] Components { get; set; }

        // Scripts of the object that Unity cannot find, which Components cannot list; left out of the answer when 0.
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public int MissingScriptCount { get; set; }
    }

    /// <summary>
    /// Provides Processing Error behavior for Unity CLI Loop.
    /// </summary>
    public class ProcessingError
    {
        public string GameObjectName { get; set; }

        public string GameObjectPath { get; set; }

        public string Error { get; set; }
    }
}
