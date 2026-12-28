using System;
using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// A running measurement of either kind. The host calls End once, waits until it is settled, asks for the answer, and
    /// disposes it in every case.
    /// </summary>
    internal interface IProfileRecording : IDisposable
    {
        /// <summary>
        /// Whether it has taken as much memory as it may. The host then ends it.
        /// </summary>
        bool IsFull { get; }

        /// <summary>
        /// Stops measuring and gives the user's settings back. The answer is written later, because the last frames can
        /// still be on their way.
        /// </summary>
        void End();

        /// <summary>
        /// Whether everything that was measured has arrived. Called once per Editor update after End.
        /// </summary>
        bool IsSettled();

        /// <summary>
        /// Writes the answer. <paramref name="notes"/> are whole sentences about what happened to the measurement.
        /// <paramref name="keepForComparison"/> is false when it was cut short: a later --compare must not read it.
        /// </summary>
        ProfileResponse WriteAnswer(double measuredSeconds, IReadOnlyList<string> notes, bool keepForComparison);
    }
}
