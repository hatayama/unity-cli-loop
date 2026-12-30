using System;

namespace io.github.hatayama.UnityCliLoop.ToolContracts
{
    /// <summary>
    /// What became of the script edits that hot reload brings live by itself when they are saved.
    /// Part of every tool response while there is something to say.
    /// </summary>
    public sealed class SavedEditsReport
    {
        /// <summary>
        /// The files whose saved edits went live since the last response.
        /// </summary>
        public string[] Applied { get; set; } = Array.Empty<string>();

        /// <summary>
        /// How many files went live, written only when Applied does not list all of them.
        /// </summary>
        public int AppliedTotal { get; set; }

        /// <summary>
        /// The files that are saved while the game still runs their previous code. Said in every
        /// response until they are live, because results of the old code are easily taken for
        /// results of the edit.
        /// </summary>
        public SavedEditNotLive[] NotLive { get; set; } = Array.Empty<SavedEditNotLive>();

        /// <summary>
        /// How many files are not live, written only when NotLive does not list all of them.
        /// </summary>
        public int NotLiveTotal { get; set; }

        /// <summary>
        /// The warnings of the reloads since the last response.
        /// </summary>
        public string[] Warnings { get; set; } = Array.Empty<string>();

        /// <summary>
        /// Set when saved edits were not even tried, with what to do about it.
        /// </summary>
        public string Message { get; set; } = string.Empty;

        public bool ShouldSerializeApplied()
        {
            return Applied.Length > 0;
        }

        public bool ShouldSerializeAppliedTotal()
        {
            return AppliedTotal > Applied.Length;
        }

        public bool ShouldSerializeNotLive()
        {
            return NotLive.Length > 0;
        }

        public bool ShouldSerializeNotLiveTotal()
        {
            return NotLiveTotal > NotLive.Length;
        }

        public bool ShouldSerializeWarnings()
        {
            return Warnings.Length > 0;
        }

        public bool ShouldSerializeMessage()
        {
            return !string.IsNullOrEmpty(Message);
        }
    }

    /// <summary>
    /// One saved file whose edit is not live, and why.
    /// </summary>
    public sealed class SavedEditNotLive
    {
        /// <summary>The project-relative path of the script.</summary>
        public string File { get; set; } = string.Empty;

        public string Reason { get; set; } = string.Empty;
    }
}
