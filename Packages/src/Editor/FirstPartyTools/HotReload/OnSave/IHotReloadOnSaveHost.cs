using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What reload on save needs from the hot-reload tool and from the Editor. Every member is
    /// called on the Unity main thread.
    /// </summary>
    public interface IHotReloadOnSaveHost
    {
        /// <summary>
        /// Whether a saved script goes live by itself now: the mode is on and the Editor is in a
        /// Play Mode that no test run started.
        /// </summary>
        bool IsActive { get; }

        /// <summary>
        /// Whether the Editor is in Play Mode and not about to leave it, whoever started it and
        /// whether or not the mode is on.
        /// </summary>
        bool IsPlaying { get; }

        /// <summary>
        /// Whether Unity compiles or imports, which is when hot reload refuses to work.
        /// </summary>
        bool IsCompiling { get; }

        /// <summary>
        /// Whether a command, a recording or a measurement is going on, under which the code of the
        /// game must not change by itself.
        /// </summary>
        bool IsInUse { get; }

        /// <summary>
        /// Whether <paramref name="toolName"/> has a recording or a measurement going on, so that its
        /// next command ends it.
        /// </summary>
        bool HasOpenSession(string toolName);

        /// <summary>Seconds on a clock that never goes back.</summary>
        double Now { get; }

        /// <summary>
        /// Finds the scripts hot reload may have to bring live, away from the main thread.
        /// </summary>
        Task<HotReloadSavedSources> FindSavedSourcesAsync();

        /// <summary>
        /// Brings the saved content of <paramref name="sources"/> live in one reload, as far as hot
        /// reload can.
        /// </summary>
        Task<HotReloadOnSaveRun> ReloadAsync(IReadOnlyList<HotReloadSavedSource> sources);

        /// <summary>Writes one warning to the Console.</summary>
        void Warn(string message);

        /// <summary>Reports a failure of the tool itself, with everything needed to find its cause.</summary>
        void ReportFailure(Exception failure);
    }
}
