using System;
using Unity.Profiling;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Watches how much memory the Profiler takes from now on. Recorded frames stay in memory until they are evaluated,
    /// and one of a big game takes several megabytes.
    /// </summary>
    internal sealed class ProfilerMemoryWatch : IDisposable
    {
        private const string UsedMemoryCounter = "Profiler Used Memory";
        private const long MostBytes = 4L * 1024 * 1024 * 1024;
        private const int ShareOfTheMachine = 4;

        private readonly long _limit = FindLimit(SystemInfo.systemMemorySize);
        private readonly long _usedAtStart;
        private ProfilerRecorder _used = ProfilerRecorder.StartNew(ProfilerCategory.Memory, UsedMemoryCounter);

        internal ProfilerMemoryWatch()
        {
            Debug.Assert(_used.Valid, $"This version of Unity has no counter '{UsedMemoryCounter}'.");
            _usedAtStart = _used.CurrentValue;
        }

        /// <summary>
        /// Whether the Profiler has taken as much as a measurement may.
        /// </summary>
        internal bool IsFull => _used.CurrentValue - _usedAtStart >= _limit;

        /// <summary>
        /// Returns the most bytes a measurement may take on a machine with this much memory.
        /// </summary>
        internal static long FindLimit(int systemMegabytes)
        {
            return Math.Min(MostBytes, systemMegabytes * 1024L * 1024L / ShareOfTheMachine);
        }

        public void Dispose()
        {
            _used.Dispose();
        }
    }
}
