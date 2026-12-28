using System;
using System.Collections.Generic;
using System.Linq;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Turns recorded frames into the numbers of a measurement.
    /// </summary>
    internal sealed class ProfileFrameAnalyzer
    {
        private const double P95 = 0.95;

        private readonly double _slowFrameMs;
        private readonly ProfileFrameTree _tree = new ProfileFrameTree();
        private readonly List<double> _frameMs = new List<double>();
        private readonly List<SlowFrame> _slowFrames = new List<SlowFrame>();
        private readonly Dictionary<ProfileMarker, double> _selfMs = new Dictionary<ProfileMarker, double>();
        private readonly Dictionary<(string name, ulong site), long> _bytes =
            new Dictionary<(string name, ulong site), long>();

        internal ProfileFrameAnalyzer(double slowFrameMs)
        {
            if (!(slowFrameMs > 0.0))
            {
                throw new ArgumentOutOfRangeException(nameof(slowFrameMs), slowFrameMs, "The limit must be positive.");
            }

            _slowFrameMs = slowFrameMs;
        }

        /// <summary>
        /// Adds one frame of the main thread. A frame in which the game did not advance, such as a repaint, is left out.
        /// </summary>
        internal void Add(IReadOnlyList<ProfileSample> samples)
        {
            _tree.Load(samples);
            if (!_tree.HasGameUpdate)
            {
                return;
            }

            _frameMs.Add(_tree.GameMs);
            foreach (int playerLoop in _tree.PlayerLoops)
            {
                AddItems(playerLoop);
            }

            if (_tree.GameMs <= _slowFrameMs)
            {
                return;
            }

            (string cause, string linesTarget) = SlowFrameCauseFinder.Find(_tree);
            _slowFrames.Add(new SlowFrame(cause, linesTarget, _tree.GameMs));
        }

        internal ProfileNumbers Complete()
        {
            if (_frameMs.Count == 0)
            {
                return new ProfileNumbers();
            }

            List<double> sorted = _frameMs.OrderBy(milliseconds => milliseconds).ToList();
            return new ProfileNumbers
            {
                Frames = sorted.Count,
                SlowFrameCount = _slowFrames.Count,
                MedianMs = sorted[sorted.Count / 2],
                P95Ms = sorted[(int)(sorted.Count * P95)],
                WorstMs = sorted[sorted.Count - 1],
                GarbageBytes = (double)_bytes.Values.Sum() / sorted.Count,
                SlowFrames = GroupSlowFrames(),
                Times = _selfMs
                    .GroupBy(entry => entry.Key.Name)
                    .Select(group => new TimePerFrame
                    {
                        Name = group.Key,
                        Milliseconds = group.Sum(entry => entry.Value) / sorted.Count
                    })
                    .OrderByDescending(time => time.Milliseconds)
                    .ToList(),
                Garbage = _bytes
                    .Select(entry => new GarbagePerFrame
                    {
                        Name = entry.Key.name,
                        Site = entry.Key.site,
                        Bytes = (double)entry.Value / sorted.Count
                    })
                    .OrderByDescending(garbage => garbage.Bytes)
                    .ToList()
            };
        }

        private List<SlowFrameCause> GroupSlowFrames()
        {
            return _slowFrames
                .GroupBy(frame => frame.Cause)
                .Select(group =>
                {
                    List<double> sorted = group.Select(frame => frame.Milliseconds).OrderBy(value => value).ToList();
                    return new SlowFrameCause
                    {
                        Cause = group.Key,
                        LinesTarget = group.First().LinesTarget,
                        Frames = sorted.Count,
                        MedianMs = sorted[sorted.Count / 2],
                        WorstMs = sorted[sorted.Count - 1],
                        TotalMs = sorted.Sum()
                    };
                })
                .OrderByDescending(cause => cause.TotalMs)
                .ToList();
        }

        private void AddItems(int playerLoop)
        {
            int index = playerLoop;
            while (index < _tree.SubtreeEnd(playerLoop))
            {
                ProfileMarker marker = _tree.Marker(index);
                if (marker.IsExcluded)
                {
                    index = _tree.SubtreeEnd(index);
                    continue;
                }

                AddItem(index, marker);
                index++;
            }
        }

        private void AddItem(int index, ProfileMarker marker)
        {
            ProfileSample sample = _tree.Sample(index);
            ProfileMarker owner = marker.Kind == ProfileMarkerKind.Allocation ? FindOwner(index) : marker;
            _selfMs.TryGetValue(owner, out double selfMs);
            _selfMs[owner] = selfMs + _tree.SelfMs(index);
            if (sample.AllocatedBytes == 0)
            {
                return;
            }

            (string name, ulong site) key = (FindAllocatingMethod(index).Name, sample.AllocationSite);
            _bytes.TryGetValue(key, out long bytes);
            _bytes[key] = bytes + sample.AllocatedBytes;
        }

        private ProfileMarker FindOwner(int index)
        {
            int parent = _tree.Parent(index);
            while (parent >= 0 && _tree.Marker(parent).Kind == ProfileMarkerKind.Allocation)
            {
                parent = _tree.Parent(parent);
            }

            return _tree.Marker(Math.Max(parent, 0));
        }

        // The engine allocates on behalf of the script that called it, so a method further up is named before it.
        private ProfileMarker FindAllocatingMethod(int index)
        {
            for (int parent = _tree.Parent(index); parent >= 0; parent = _tree.Parent(parent))
            {
                if (_tree.Marker(parent).Kind == ProfileMarkerKind.Method)
                {
                    return _tree.Marker(parent);
                }
            }

            return FindOwner(index);
        }

        private readonly struct SlowFrame
        {
            internal SlowFrame(string cause, string linesTarget, double milliseconds)
            {
                Cause = cause;
                LinesTarget = linesTarget;
                Milliseconds = milliseconds;
            }

            internal string Cause { get; }

            internal string LinesTarget { get; }

            internal double Milliseconds { get; }
        }
    }
}
