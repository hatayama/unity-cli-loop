using System;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// A clock that stands still while the game works, so the pace of the Editor can be judged without the game's own
    /// slow frames. Those are what a measurement is for, and bringing Unity to the front does not make them faster.
    /// </summary>
    internal sealed class EditorIdleClock : IDisposable
    {
        // Not Recorder.Get: that one goes on recording after its user is done, until the garbage collector takes it.
        private ProfilerRecorder _playerLoop = new ProfilerRecorder("PlayerLoop");
        private int _countedFrame = Time.frameCount;
        private double _gameSeconds;

        internal EditorIdleClock()
        {
            _playerLoop.Start();
        }

        internal double ReadSeconds()
        {
            // The recorder holds the last finished frame, and the Editor can update several times during one.
            if (Time.frameCount != _countedFrame)
            {
                _countedFrame = Time.frameCount;
                _gameSeconds += _playerLoop.LastValue / 1e9;
            }

            return EditorApplication.timeSinceStartup - _gameSeconds;
        }

        public void Dispose()
        {
            _playerLoop.Dispose();
        }
    }
}
