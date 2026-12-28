using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// A clock that stands still while the game works, so the pace of the Editor can be judged without the game's own
    /// slow frames. Those are what a measurement is for, and bringing Unity to the front does not make them faster.
    /// </summary>
    internal sealed class EditorIdleClock : IDisposable
    {
        private readonly Recorder _playerLoop = Recorder.Get("PlayerLoop");
        private readonly bool _wasEnabled;
        private int _countedFrame;
        private double _gameSeconds;

        internal EditorIdleClock()
        {
            _wasEnabled = _playerLoop.enabled;
            _playerLoop.enabled = true;
            _countedFrame = Time.frameCount;
        }

        internal double ReadSeconds()
        {
            // The recorder holds the last finished frame, and the Editor can update several times during one.
            if (Time.frameCount != _countedFrame)
            {
                _countedFrame = Time.frameCount;
                _gameSeconds += _playerLoop.elapsedNanoseconds / 1e9;
            }

            return EditorApplication.timeSinceStartup - _gameSeconds;
        }

        public void Dispose()
        {
            _playerLoop.enabled = _wasEnabled;
        }
    }
}
