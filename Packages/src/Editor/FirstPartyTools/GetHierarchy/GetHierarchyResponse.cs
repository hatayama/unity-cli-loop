using System;
using System.Collections.Generic;
using Newtonsoft.Json;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Response structure for GetHierarchy tool.
    /// Carries the hierarchy either inline (Context and Hierarchy) or as the path of a JSON file
    /// holding it (HierarchyFilePath and Message), never both and never neither. An inline hierarchy
    /// that is empty because nothing is selected, or that lacks requested objects because they are
    /// inactive, comes with a Message that says so.
    /// </summary>
    [Serializable]
    public class GetHierarchyResponse : UnityCliLoopToolResponse
    {
        /// <summary>
        /// Human-readable guidance: how to read the JSON file, that nothing is selected, or which part of what was
        /// asked for is missing
        /// </summary>
        [JsonProperty(Order = -2)]
        public string Message { get; }

        /// <summary>
        /// File path where hierarchy data was saved
        /// </summary>
        [JsonProperty(Order = -1)]
        public string HierarchyFilePath { get; }

        /// <summary>
        /// Scene context of an inline hierarchy
        /// </summary>
        public HierarchyContext Context { get; }

        /// <summary>
        /// Scene-grouped hierarchy returned inline
        /// </summary>
        public List<SceneHierarchyGroup> Hierarchy { get; }

        private GetHierarchyResponse(
            string message,
            string hierarchyFilePath,
            HierarchyContext context,
            List<SceneHierarchyGroup> hierarchy)
        {
            Message = message;
            HierarchyFilePath = hierarchyFilePath;
            Context = context;
            Hierarchy = hierarchy;
        }

        /// <summary>
        /// Creates a response that carries the hierarchy itself, with a message when parts of it could not be
        /// read or requested objects were left out (null otherwise).
        /// </summary>
        public static GetHierarchyResponse Inline(HierarchyContext context, List<SceneHierarchyGroup> groups, string missingContent)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            if (groups == null)
            {
                throw new ArgumentNullException(nameof(groups));
            }

            return new GetHierarchyResponse(missingContent, string.Empty, context, groups);
        }

        /// <summary>
        /// Creates a response for a selection request while no GameObject is selected: an empty hierarchy
        /// and the reason it is empty.
        /// </summary>
        public static GetHierarchyResponse NothingSelected(HierarchyContext context)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            return new GetHierarchyResponse(
                "No GameObjects are currently selected in Unity Editor.",
                string.Empty,
                context,
                new List<SceneHierarchyGroup>());
        }

        /// <summary>
        /// Creates a response that points at the JSON file holding the hierarchy.
        /// </summary>
        public static GetHierarchyResponse SavedToFile(string filePath, string message)
        {
            if (string.IsNullOrEmpty(filePath))
            {
                throw new ArgumentException("A saved hierarchy needs the path of its file.", nameof(filePath));
            }

            if (string.IsNullOrEmpty(message))
            {
                throw new ArgumentException("A saved hierarchy needs a message telling how to read the file.", nameof(message));
            }

            return new GetHierarchyResponse(message, filePath, null, null);
        }

        // Why each key is omitted when unset: an inline response has no file to point at and a
        // file response carries no hierarchy, so the absent keys would only add empty values.
        public bool ShouldSerializeMessage()
        {
            return !string.IsNullOrEmpty(Message);
        }

        public bool ShouldSerializeHierarchyFilePath()
        {
            return !string.IsNullOrEmpty(HierarchyFilePath);
        }

        public bool ShouldSerializeContext()
        {
            return Context != null;
        }

        public bool ShouldSerializeHierarchy()
        {
            return Hierarchy != null;
        }
    }
}
