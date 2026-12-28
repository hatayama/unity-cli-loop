using System;
using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What a measurement needs from the Editor around it.
    /// </summary>
    internal interface IProfileEditor
    {
        /// <summary>Seconds since the Editor started.</summary>
        double Seconds { get; }

        bool IsPaused { get; }

        /// <summary>
        /// Keeps the Editor at full speed behind other windows until the returned handle is disposed.
        /// </summary>
        IDisposable KeepAwake();

        /// <summary>
        /// How often each pause point was hit so far, by its id.
        /// </summary>
        IReadOnlyDictionary<string, int> ReadPausePointHits();
    }
}
