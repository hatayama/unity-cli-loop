using System;
using System.Collections.Generic;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Tracks how loud each 50 ms of a recording was and turns that into the stretches where sound played.
    /// </summary>
    internal sealed class RecordingAudioLoudness
    {
        private const int Channels = 2;
        private const int WindowsPerSecond = 20;
        private const double WindowSeconds = 1.0 / WindowsPerSecond;

        // -60 dBFS: quieter than this is treated as silence.
        private const float SoundThreshold = 0.001f;

        // Gaps shorter than four windows (0.2 s) join their neighbours, so one sound does not split on a brief dip.
        private const int MergeGapWindows = 4;
        private const int MaxRanges = 20;

        private readonly int _sampleRate;
        private readonly int _windowFrames;
        private readonly List<float> _windowPeaks = new List<float>();

        internal RecordingAudioLoudness(int sampleRate)
        {
            Debug.Assert(sampleRate >= WindowsPerSecond, "Sample rate must fill at least one frame per window.");
            _sampleRate = sampleRate;
            _windowFrames = sampleRate / WindowsPerSecond;
        }

        /// <summary>
        /// Adds frames of interleaved stereo audio that start at startFrame on the recording's timeline.
        /// </summary>
        internal void Add(float[] interleaved, int frames, long startFrame)
        {
            for (int i = 0; i < frames; i++)
            {
                int window = (int)((startFrame + i) / _windowFrames);
                while (_windowPeaks.Count <= window)
                {
                    _windowPeaks.Add(0f);
                }

                float peak = Math.Max(Math.Abs(interleaved[i * Channels]), Math.Abs(interleaved[i * Channels + 1]));
                if (peak > _windowPeaks[window])
                {
                    _windowPeaks[window] = peak;
                }
            }
        }

        internal RecordedAudioSummary Summarize(
            double silenceInsertedSeconds,
            double rejectedSeconds,
            double discardedSeconds)
        {
            List<WindowRange> ranges = MergeCloseRanges(FindSoundRanges());
            List<AudioSoundRange> soundRanges = new List<AudioSoundRange>();
            float overallPeak = 0f;
            for (int i = 0; i < ranges.Count; i++)
            {
                overallPeak = Math.Max(overallPeak, ranges[i].Peak);
                if (i < MaxRanges)
                {
                    soundRanges.Add(ToSoundRange(ranges[i]));
                }
            }

            bool silent = ranges.Count == 0;
            return new RecordedAudioSummary
            {
                SampleRate = _sampleRate,
                Channels = Channels,
                Silent = silent,
                PeakDbfs = silent ? (double?)null : ToDbfs(overallPeak),
                SoundRanges = soundRanges,
                SoundRangesTruncated = ranges.Count > MaxRanges,
                SilenceInsertedSeconds = Math.Round(silenceInsertedSeconds, 2),
                RejectedSeconds = Math.Round(rejectedSeconds, 2),
                DiscardedSeconds = Math.Round(discardedSeconds, 2)
            };
        }

        private List<WindowRange> FindSoundRanges()
        {
            List<WindowRange> ranges = new List<WindowRange>();
            int start = -1;
            float peak = 0f;
            for (int window = 0; window < _windowPeaks.Count; window++)
            {
                float windowPeak = _windowPeaks[window];
                if (windowPeak >= SoundThreshold)
                {
                    if (start < 0)
                    {
                        start = window;
                        peak = 0f;
                    }

                    peak = Math.Max(peak, windowPeak);
                    continue;
                }

                if (start >= 0)
                {
                    ranges.Add(new WindowRange(start, window, peak));
                    start = -1;
                }
            }

            if (start >= 0)
            {
                ranges.Add(new WindowRange(start, _windowPeaks.Count, peak));
            }

            return ranges;
        }

        // Compares window indices, not seconds: 0.05 multiples subtract to just under 0.2 in floating point.
        private static List<WindowRange> MergeCloseRanges(List<WindowRange> ranges)
        {
            List<WindowRange> merged = new List<WindowRange>();
            foreach (WindowRange range in ranges)
            {
                int lastIndex = merged.Count - 1;
                if (lastIndex >= 0 && range.StartWindow - merged[lastIndex].EndWindow < MergeGapWindows)
                {
                    WindowRange last = merged[lastIndex];
                    merged[lastIndex] = new WindowRange(last.StartWindow, range.EndWindow, Math.Max(last.Peak, range.Peak));
                    continue;
                }

                merged.Add(range);
            }

            return merged;
        }

        private static AudioSoundRange ToSoundRange(WindowRange range)
        {
            return new AudioSoundRange
            {
                StartSeconds = Math.Round(range.StartWindow * WindowSeconds, 2),
                EndSeconds = Math.Round(range.EndWindow * WindowSeconds, 2),
                PeakDbfs = ToDbfs(range.Peak)
            };
        }

        private static double ToDbfs(float peak)
        {
            return Math.Round(20.0 * Math.Log10(peak), 1);
        }

        /// <summary>
        /// A run of windows with sound: [StartWindow, EndWindow) and the loudest sample in it.
        /// </summary>
        private readonly struct WindowRange
        {
            internal readonly int StartWindow;
            internal readonly int EndWindow;
            internal readonly float Peak;

            internal WindowRange(int startWindow, int endWindow, float peak)
            {
                StartWindow = startWindow;
                EndWindow = endWindow;
                Peak = peak;
            }
        }
    }
}
