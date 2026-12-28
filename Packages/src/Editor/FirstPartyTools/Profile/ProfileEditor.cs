using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;

using io.github.hatayama.UnityCliLoop.Runtime;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The running Editor around a measurement.
    /// </summary>
    internal sealed class ProfileEditor : IProfileEditor
    {
        /// <summary>The rate at which an Editor behind other windows is woken, the same as for a recording.</summary>
        internal const int WakeFrameRate = 30;

        private readonly Func<IDisposable> _holdFullSpeed;

        /// <summary>
        /// <paramref name="holdFullSpeed"/> keeps the operating system from slowing the Editor down until the returned
        /// handle is disposed.
        /// </summary>
        internal ProfileEditor(Func<IDisposable> holdFullSpeed)
        {
            _holdFullSpeed = holdFullSpeed ?? throw new ArgumentNullException(nameof(holdFullSpeed));
        }

        public double Seconds => EditorApplication.timeSinceStartup;

        public bool IsPaused => EditorApplication.isPaused;

        public IDisposable KeepAwake()
        {
            // Both are needed: the wake-ups keep the frames coming, and the hold keeps the same code from taking several
            // times longer, which would look like a slow game.
            return new AwakeHandle(EditorWaker.StartOnTimer(WakeFrameRate), _holdFullSpeed());
        }

        public IReadOnlyDictionary<string, int> ReadPausePointHits()
        {
            return UloopPausePointRegistry.GetAllStatuses()
                .ToDictionary(status => status.Id, status => status.HitCount, StringComparer.Ordinal);
        }

        private sealed class AwakeHandle : IDisposable
        {
            private readonly IDisposable _waker;
            private readonly IDisposable _fullSpeed;

            internal AwakeHandle(IDisposable waker, IDisposable fullSpeed)
            {
                _waker = waker;
                _fullSpeed = fullSpeed;
            }

            // Both handles take a second Dispose.
            public void Dispose()
            {
                _waker.Dispose();
                _fullSpeed.Dispose();
            }
        }
    }
}
