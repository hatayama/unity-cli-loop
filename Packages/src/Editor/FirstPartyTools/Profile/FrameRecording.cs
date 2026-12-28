using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Measures the frames of Play Mode with the Profiler. Nothing is evaluated before the end, because that would make
    /// frames slow itself.
    /// </summary>
    internal sealed class FrameRecording : IProfileRecording
    {
        private const int EditorConnection = -1;

        // An empty scene runs thousands of frames per second, and each one takes half a megabyte for the threads of the
        // Editor alone. The Profiler cannot take that many: they pile up until Unity stops it, which can crash the Editor.
        // The wait is outside the game's part of the frame, so it hardly shows in the numbers.
        private const int MostFramesPerSecond = 120;

        // All frames of the longest measurement, and one second more for the few that come faster on the way.
        private const int MostFrames = (ProfileSessionHost.MostSeconds + 1) * MostFramesPerSecond;

        // The Profiler hands frames over from another thread; after this many updates without a new one all are there.
        private const int QuietUpdatesUntilSettled = 2;

        // While the Profiler goes on recording, an update without a new frame can also mean that one is on its way.
        private const int QuietUpdatesUntilSettledWhileRecording = 30;

        private readonly ProfileOptions _options;
        private readonly ProfileMeasurementStore _store;
        private readonly ProfilerSettingsScope _profiler;
        private readonly bool _isDeepProfile;
        private readonly ulong _startNs;
        private readonly int _startGameFrame;
        private readonly int _startFrameIndex;
        private readonly FrameRateCap _frameRateCap;
        private readonly ProfilerMemoryWatch _memory;
        private int _countedGameFrame;
        private ulong _endNs;
        private int _gameFrames;
        private int _lastFrameIndex;
        private int _quietUpdates;

        internal FrameRecording(ProfileOptions options, ProfileMeasurementStore store)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _isDeepProfile = ProfilerDriver.deepProfiling;
            _startGameFrame = Time.frameCount;
            _startFrameIndex = ProfilerDriver.lastFrameIndex;
            _memory = new ProfilerMemoryWatch();
            _profiler = ProfilerSettingsScope.StartRecording(options.RecordAllocations, MostFrames);
            _startNs = ReadProfilerClock();
            _countedGameFrame = _startGameFrame;
            _frameRateCap = new FrameRateCap(MostFramesPerSecond, EditorApplication.timeSinceStartup);
            EditorApplication.update += LimitFrameRate;
        }

        /// <summary>
        /// Says why the Profiler cannot be used now, or null when it can.
        /// </summary>
        internal static string FindProblem()
        {
            int connection = ProfilerDriver.connectedProfiler;
            return connection == EditorConnection
                ? null
                : $"The Profiler is connected to {ProfilerDriver.GetConnectionIdentifier(connection)}, not to this Editor. "
                    + "Select the Editor as the target in the Profiler window, then measure again.";
        }

        public bool IsFull => _memory.IsFull;

        public void End()
        {
            EditorApplication.update -= LimitFrameRate;
            _endNs = ReadProfilerClock();
            _gameFrames = Time.frameCount - _startGameFrame;
            _profiler.StopRecording();
            _lastFrameIndex = ProfilerDriver.lastFrameIndex;
        }

        public bool IsSettled()
        {
            int lastFrameIndex = ProfilerDriver.lastFrameIndex;
            _quietUpdates = lastFrameIndex == _lastFrameIndex ? _quietUpdates + 1 : 0;
            _lastFrameIndex = lastFrameIndex;
            // A recording of the user goes on, and then new frames never stop coming.
            int quietUpdates = ProfilerDriver.enabled ? QuietUpdatesUntilSettledWhileRecording : QuietUpdatesUntilSettled;
            return _quietUpdates >= quietUpdates || IsPastEnd(lastFrameIndex);
        }

        public ProfileResponse WriteAnswer(double measuredSeconds, IReadOnlyList<string> notes, bool keepForComparison)
        {
            ProjectSources sources = ProjectSources.Read();
            ProjectCode code = new ProjectCode(sources);
            AllocationPlaces places = _options.RecordAllocations ? new AllocationPlaces(sources, code) : null;
            ProfileFrameAnalyzer analyzer = new ProfileFrameAnalyzer(_options.SlowFrameMs);
            ulong coveredNs = new ProfilerFrameReader(code, places).Read(_startNs, _endNs, analyzer);
            ProfileMeasurement measurement = new ProfileMeasurement
            {
                MeasuredAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                Conditions = new ProfileConditions
                {
                    SlowFrameMs = _options.SlowFrameMs,
                    IsDebugCode = CompilationPipeline.codeOptimization == CodeOptimization.Debug,
                    IsDeepProfile = _isDeepProfile,
                    RecordsAllocations = _options.RecordAllocations
                },
                Numbers = analyzer.Complete()
            };
            ProfileCoverage coverage = ProfileCoverage.Of(
                ToSeconds(_endNs - _startNs), ToSeconds(coveredNs), _gameFrames, measurement.Numbers.Frames);
            ProfileMeasurement earlier = _options.Compare ? _store.Read() : null;
            ProfileResponse answer = ProfileAnswer.Write(
                measurement,
                new ProfileRun(measuredSeconds, coverage, notes),
                site => places?.PlaceOf(site),
                _options.Compare,
                earlier);
            if (keepForComparison && measurement.Numbers.Frames > 0)
            {
                _store.Write(measurement);
            }

            return answer;
        }

        public void Dispose()
        {
            EditorApplication.update -= LimitFrameRate;
            _profiler.Dispose();
            _memory.Dispose();
        }

        private void LimitFrameRate()
        {
            // The Editor also updates without a game frame.
            if (Time.frameCount == _countedGameFrame)
            {
                return;
            }

            _countedGameFrame = Time.frameCount;
            int framesTaken = ProfilerDriver.lastFrameIndex - _startFrameIndex;
            int waitMilliseconds = _frameRateCap.CountFrame(
                EditorApplication.timeSinceStartup, _countedGameFrame - _startGameFrame - framesTaken);
            if (waitMilliseconds > 0)
            {
                Thread.Sleep(waitMilliseconds);
            }
        }

        private bool IsPastEnd(int frameIndex)
        {
            using (RawFrameDataView frame = ProfilerDriver.GetRawFrameDataView(frameIndex, 0))
            {
                return frame.valid && frame.frameStartTimeNs > _endNs;
            }
        }

        private static double ToSeconds(ulong nanoseconds)
        {
            return nanoseconds / 1e9;
        }

        // The clock the Profiler stamps its frames with.
        private static ulong ReadProfilerClock()
        {
            ProfilerUnsafeUtility.TimestampConversionRatio ratio = ProfilerUnsafeUtility.TimestampToNanosecondsConversionRatio;
            return (ulong)((decimal)ProfilerUnsafeUtility.Timestamp * ratio.Numerator / ratio.Denominator);
        }
    }
}
