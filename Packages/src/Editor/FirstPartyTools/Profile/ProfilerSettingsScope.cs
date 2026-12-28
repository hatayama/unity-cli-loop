using System;
using UnityEditorInternal;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Sets the Profiler up for a measurement and gives it back as it was. The Profiler is the user's: what they set, and
    /// the frames they recorded, must be there afterwards.
    /// </summary>
    internal sealed class ProfilerSettingsScope : IDisposable
    {
        // The most frames Unity 6 lets a user keep. Every frame takes memory for each thread of the Editor, half a
        // megabyte with a hundred threads, so an unlimited history could fill the machine in a small, fast game.
        private const int MostMeasuredFrames = 4000;

        private const int NoFrame = -1;

        private readonly bool _wasRecording;
        private readonly bool _profiledEditor;
        private readonly ProfilerMemoryRecordMode _memoryRecordMode;
        private readonly bool _hadFrames;
        private bool _isRecording = true;
        private bool _isDisposed;

        private ProfilerSettingsScope(bool recordAllocations)
        {
            _wasRecording = ProfilerDriver.enabled;
            _profiledEditor = ProfilerDriver.profileEditor;
            _memoryRecordMode = ProfilerDriver.memoryRecordMode;
            _hadFrames = ProfilerDriver.lastFrameIndex != NoFrame;

            int userLimit = ProfilerHistoryBridge.UserFrameLimit;
            int userFrames = _hadFrames ? ProfilerDriver.lastFrameIndex - ProfilerDriver.firstFrameIndex + 1 : 0;
            // On top of the frames that are there, so the new ones do not push them out.
            ProfilerHistoryBridge.SetFrameLimit(Math.Min(userFrames, userLimit) + MostMeasuredFrames);
            ProfilerDriver.profileEditor = false;
            ProfilerDriver.memoryRecordMode = recordAllocations
                ? ProfilerMemoryRecordMode.GCAlloc
                : ProfilerMemoryRecordMode.None;
            ProfilerDriver.enabled = true;
        }

        internal static ProfilerSettingsScope StartRecording(bool recordAllocations)
        {
            return new ProfilerSettingsScope(recordAllocations);
        }

        /// <summary>
        /// Gives everything back that slows the game down or changes what is recorded. The measured frames stay until
        /// Dispose, so they can be read.
        /// </summary>
        internal void StopRecording()
        {
            if (!_isRecording)
            {
                return;
            }

            _isRecording = false;
            ProfilerDriver.enabled = _wasRecording;
            ProfilerDriver.memoryRecordMode = _memoryRecordMode;
            ProfilerDriver.profileEditor = _profiledEditor;
        }

        public void Dispose()
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
            StopRecording();
            // Only the frames of this measurement are there, and they hold memory until they are cleared.
            if (!_hadFrames && !_wasRecording)
            {
                ProfilerDriver.ClearAllFrames();
            }

            ProfilerHistoryBridge.SetFrameLimit(ProfilerHistoryBridge.UserFrameLimit);
        }
    }
}
