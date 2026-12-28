using System;
using System.Collections.Generic;
using UnityEditor.Profiling;
using UnityEditorInternal;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Reads the main thread of the frames in the Profiler's history that were recorded in a span of time.
    /// </summary>
    internal sealed class ProfilerFrameReader
    {
        private const int MainThread = 0;
        private const int AllocationSizeMetadata = 0;

        private readonly IProfiledCode _code;
        private readonly AllocationPlaces _places;
        private readonly Dictionary<int, ProfileMarker> _markers = new Dictionary<int, ProfileMarker>();
        private readonly List<ProfileSample> _samples = new List<ProfileSample>();

        /// <summary>
        /// <paramref name="places"/> is null when no call stacks were recorded.
        /// </summary>
        internal ProfilerFrameReader(IProfiledCode code, AllocationPlaces places)
        {
            _code = code ?? throw new ArgumentNullException(nameof(code));
            _places = places;
        }

        /// <summary>
        /// Gives every frame that started in the span to the analyzer and returns the nanoseconds from the start of the
        /// first one to the end of the last one. The first frame of all is left out: turning the Profiler on made it slower.
        /// </summary>
        internal ulong Read(ulong fromNs, ulong toNs, ProfileFrameAnalyzer analyzer)
        {
            if (analyzer == null)
            {
                throw new ArgumentNullException(nameof(analyzer));
            }

            ulong? firstStartNs = null;
            ulong lastEndNs = 0;
            bool skippedFirst = false;
            // An empty history has -1 for both.
            for (int index = Math.Max(0, ProfilerDriver.firstFrameIndex); index <= ProfilerDriver.lastFrameIndex; index++)
            {
                using (RawFrameDataView frame = ProfilerDriver.GetRawFrameDataView(index, MainThread))
                {
                    if (!frame.valid || frame.frameStartTimeNs < fromNs || frame.frameStartTimeNs > toNs)
                    {
                        continue;
                    }

                    if (!skippedFirst)
                    {
                        skippedFirst = true;
                        continue;
                    }

                    firstStartNs = firstStartNs ?? frame.frameStartTimeNs;
                    lastEndNs = frame.frameStartTimeNs + frame.frameTimeNs;
                    LoadSamples(frame);
                    analyzer.Add(_samples);
                }
            }

            return lastEndNs - (firstStartNs ?? 0);
        }

        private void LoadSamples(RawFrameDataView frame)
        {
            _samples.Clear();
            for (int index = 0; index < frame.sampleCount; index++)
            {
                ProfileMarker marker = ReadMarker(frame, frame.GetSampleMarkerId(index));
                // Asking for data that a sample does not carry ends with an exception.
                bool allocates = marker.Kind == ProfileMarkerKind.Allocation
                    && frame.GetSampleMetadataCount(index) > AllocationSizeMetadata;
                _samples.Add(new ProfileSample(
                    marker,
                    frame.GetSampleTimeNs(index) / 1e6,
                    frame.GetSampleChildrenCount(index),
                    allocates ? frame.GetSampleMetadataAsLong(index, AllocationSizeMetadata) : 0,
                    allocates && _places != null ? _places.FindSite(frame, index) : 0));
            }
        }

        private ProfileMarker ReadMarker(RawFrameDataView frame, int markerId)
        {
            if (_markers.TryGetValue(markerId, out ProfileMarker known))
            {
                return known;
            }

            ProfileMarker marker = ProfileMarker.Read(frame.GetMarkerName(markerId), _code);
            _markers.Add(markerId, marker);
            return marker;
        }
    }
}
