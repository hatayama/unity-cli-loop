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

        // An empty scene runs thousands of frames per second. The Profiler cannot take that many: they pile up in memory
        // and block the Editor when the recording ends. This many also fit into the history for a measurement of five
        // seconds. The wait is outside the game's part of the frame, so it does not change the numbers.
        private const double MostFramesPerSecond = 800.0;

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
        private readonly FrameRateCap _frameRateCap;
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
            _profiler = ProfilerSettingsScope.StartRecording(options.RecordAllocations);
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
            ProjectCode code = new ProjectCode();
            AllocationPlaces places = _options.RecordAllocations
                ? new AllocationPlaces(UnityCliLoopPathResolver.GetProjectRoot(), code)
                : null;
            ProfileFrameAnalyzer analyzer = new ProfileFrameAnalyzer(_options.SlowFrameMs);
            (ulong start, ulong end) read = new ProfilerFrameReader(code, places).Read(_startNs, _endNs, analyzer);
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
                (0.0, ToSeconds(_endNs)),
                (ToSeconds(read.start), ToSeconds(read.end)),
                _gameFrames,
                measurement.Numbers.Frames);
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
        }

        private void LimitFrameRate()
        {
            // The Editor also updates without a game frame.
            if (Time.frameCount == _countedGameFrame)
            {
                return;
            }

            _countedGameFrame = Time.frameCount;
            int waitMilliseconds = _frameRateCap.CountFrame(EditorApplication.timeSinceStartup);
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

        private double ToSeconds(ulong profilerNs)
        {
            return profilerNs > _startNs ? (profilerNs - _startNs) / 1e9 : 0.0;
        }

        // The clock the Profiler stamps its frames with.
        private static ulong ReadProfilerClock()
        {
            ProfilerUnsafeUtility.TimestampConversionRatio ratio = ProfilerUnsafeUtility.TimestampToNanosecondsConversionRatio;
            return (ulong)((decimal)ProfilerUnsafeUtility.Timestamp * ratio.Numerator / ratio.Denominator);
        }
    }
}
