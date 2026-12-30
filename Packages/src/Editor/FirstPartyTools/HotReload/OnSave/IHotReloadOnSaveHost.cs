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
        /// Whether the mode is switched on. Kept with the project, so that it outlives the Editor.
        /// </summary>
        bool IsOn { get; set; }

        /// <summary>
        /// Whether the project has the hot-reload tool enabled at all.
        /// </summary>
        bool IsToolEnabled { get; }

        /// <summary>
        /// Whether the Editor is in Play Mode and not about to leave it.
        /// </summary>
        bool IsPlaying { get; }

        /// <summary>
        /// Whether a run of the Unity Test Framework is going on, whoever started it.
        /// </summary>
        bool IsTestRunActive { get; }

        /// <summary>
        /// Whether Unity compiles or imports, which is when hot reload refuses to work.
        /// </summary>
        bool IsCompiling { get; }

        /// <summary>
        /// Whether that compile starts only when Play Mode ends, as Unity's preferences allow. Asked
        /// only while <see cref="IsCompiling"/> is true.
        /// </summary>
        bool IsCompileHeldUntilPlayModeEnds { get; }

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
        /// <param name="leftOut">The paths of the scripts the reload must not take along by itself, because a reload has just refused what they hold.</param>
        Task<HotReloadOnSaveRun> ReloadAsync(
            IReadOnlyList<HotReloadSavedSource> sources,
            IReadOnlyCollection<string> leftOut);

        /// <summary>
        /// Makes every later reload of its assembly read a script again that is live. A script saved later
        /// can use what it declares, such as a field nobody has used yet, and hot reload knows of such a
        /// declaration only while it reads the script. The same goes for one that holds what Unity compiled
        /// again: only beside it does hot reload find out that another script uses what is gone from it.
        /// </summary>
        /// <param name="contentHash">The content the reload read. Hot reload stops when the script holds another one, which is a save of its own.</param>
        void TakeAlongFromNowOn(string path, string contentHash);

        /// <summary>Writes one warning to the Console.</summary>
        void Warn(string message);

        /// <summary>Reports a failure of the tool itself, with everything needed to find its cause.</summary>
        void ReportFailure(Exception failure);
    }
}
