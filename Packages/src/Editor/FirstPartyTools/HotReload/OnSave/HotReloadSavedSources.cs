using System;
using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What one look at the scripts of the project found.
    /// </summary>
    public sealed class HotReloadSavedSources
    {
        /// <param name="sources">Every script hot reload may have to bring live, each path once.</param>
        /// <param name="lookSeconds">How long the look itself took, which sets how long the next one waits.</param>
        public HotReloadSavedSources(IReadOnlyList<HotReloadSavedSource> sources, double lookSeconds)
        {
            Sources = sources ?? throw new ArgumentNullException(nameof(sources));
            LookSeconds = lookSeconds;
        }

        public IReadOnlyList<HotReloadSavedSource> Sources { get; }

        public double LookSeconds { get; }
    }
}
