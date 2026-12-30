using System;
using System.Linq;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Where reload on save stands, as part of the response of --status and --on-save.
    /// </summary>
    public sealed class HotReloadOnSaveStatus
    {
        /// <summary>
        /// Whether the project has reload on save switched on.
        /// </summary>
        public bool Enabled { get; set; }

        /// <summary>
        /// Whether a saved script goes live by itself right now: only in Play Mode, and not in one
        /// that a test run started.
        /// </summary>
        public bool Active { get; set; }

        /// <summary>
        /// The latest reload that ran by itself in this Play Mode. Omitted before the first.
        /// </summary>
        public HotReloadOnSaveLastReloadStatus LastReload { get; set; }

        /// <summary>
        /// The saved files whose previous code still runs, each with its full reason. Omitted when
        /// empty.
        /// </summary>
        public SavedEditNotLive[] NotLive { get; set; } = Array.Empty<SavedEditNotLive>();

        /// <summary>
        /// Why saved edits are not even tried, with what to do about it. Omitted when they are.
        /// </summary>
        public string Message { get; set; } = string.Empty;

        public bool ShouldSerializeLastReload()
        {
            return LastReload != null;
        }

        public bool ShouldSerializeNotLive()
        {
            return NotLive.Length > 0;
        }

        public bool ShouldSerializeMessage()
        {
            return !string.IsNullOrEmpty(Message);
        }

        internal static HotReloadOnSaveStatus From(HotReloadOnSaveState state)
        {
            return new HotReloadOnSaveStatus
            {
                Enabled = state.IsOn,
                Active = state.IsActive,
                LastReload = state.LastReload == null ? null : HotReloadOnSaveLastReloadStatus.From(state.LastReload),
                NotLive = state.NotLive.ToArray(),
                Message = state.Message
            };
        }
    }

    /// <summary>
    /// What became of the latest reload that ran by itself.
    /// </summary>
    public sealed class HotReloadOnSaveLastReloadStatus
    {
        public double SecondsAgo { get; set; }

        /// <summary>
        /// The files it brought live.
        /// </summary>
        public string[] Applied { get; set; } = Array.Empty<string>();

        /// <summary>
        /// The files it could not bring live. Omitted when empty.
        /// </summary>
        public string[] NotLive { get; set; } = Array.Empty<string>();

        /// <summary>
        /// Omitted when empty.
        /// </summary>
        public string[] Warnings { get; set; } = Array.Empty<string>();

        public bool ShouldSerializeNotLive()
        {
            return NotLive.Length > 0;
        }

        public bool ShouldSerializeWarnings()
        {
            return Warnings.Length > 0;
        }

        internal static HotReloadOnSaveLastReloadStatus From(HotReloadOnSaveLastReload lastReload)
        {
            return new HotReloadOnSaveLastReloadStatus
            {
                SecondsAgo = Math.Round(lastReload.SecondsAgo, 1),
                Applied = lastReload.Applied.ToArray(),
                NotLive = lastReload.NotLive.ToArray(),
                Warnings = lastReload.Warnings.ToArray()
            };
        }
    }
}
