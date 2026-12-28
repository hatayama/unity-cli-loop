using System;
using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The items of one frame with their game time: the recorded time without waits and without the Profiler's own work.
    /// Reused from frame to frame, because a measurement has thousands of frames with thousands of items each.
    /// </summary>
    internal sealed class ProfileFrameTree
    {
        private const int NoParent = -1;

        private readonly List<int> _subtreeEnds = new List<int>();
        private readonly List<int> _parents = new List<int>();
        private readonly List<double> _excludedMs = new List<double>();
        private IReadOnlyList<ProfileSample> _samples = Array.Empty<ProfileSample>();

        /// <summary>The items that hold the game's part of the frame; an Editor can run more than one in a frame.</summary>
        internal List<int> PlayerLoops { get; } = new List<int>();

        /// <summary>The time the game worked in this frame.</summary>
        internal double GameMs { get; private set; }

        internal bool HasGameUpdate { get; private set; }

        internal void Load(IReadOnlyList<ProfileSample> samples)
        {
            if (samples == null)
            {
                throw new ArgumentNullException(nameof(samples));
            }

            _samples = samples;
            Reset(_subtreeEnds, 0);
            Reset(_parents, NoParent);
            Reset(_excludedMs, 0.0);
            // From the last item to the first, so every child is done before its parent.
            for (int index = samples.Count - 1; index >= 0; index--)
            {
                LoadItem(index);
            }

            FindPlayerLoops();
        }

        internal ProfileMarker Marker(int index) => _samples[index].Marker;

        internal ProfileSample Sample(int index) => _samples[index];

        internal int Parent(int index) => _parents[index];

        /// <summary>The first item after everything below this one.</summary>
        internal int SubtreeEnd(int index) => _subtreeEnds[index];

        /// <summary>The time the game worked in this item and below it.</summary>
        internal double TotalMs(int index)
        {
            return Math.Max(0.0, _samples[index].Milliseconds - _excludedMs[index]);
        }

        /// <summary>The time the game worked in this item itself.</summary>
        internal double SelfMs(int index)
        {
            double self = TotalMs(index);
            for (int child = index + 1; child < _subtreeEnds[index]; child = _subtreeEnds[child])
            {
                self -= TotalMs(child);
            }

            return Math.Max(0.0, self);
        }

        private void LoadItem(int index)
        {
            ProfileSample sample = _samples[index];
            int next = index + 1;
            double excludedMs = 0.0;
            for (int child = 0; child < sample.ChildCount && next < _samples.Count; child++)
            {
                _parents[next] = index;
                excludedMs += _excludedMs[next];
                next = _subtreeEnds[next];
            }

            _subtreeEnds[index] = next;
            _excludedMs[index] = sample.Marker.IsExcluded ? sample.Milliseconds : excludedMs;
        }

        private void FindPlayerLoops()
        {
            PlayerLoops.Clear();
            GameMs = 0.0;
            HasGameUpdate = false;
            int index = 0;
            while (index < _samples.Count)
            {
                if (Marker(index).Kind != ProfileMarkerKind.PlayerLoop)
                {
                    index++;
                    continue;
                }

                PlayerLoops.Add(index);
                GameMs += TotalMs(index);
                for (int item = index; item < _subtreeEnds[index]; item++)
                {
                    HasGameUpdate |= Marker(item).IsGameUpdate;
                }

                index = _subtreeEnds[index];
            }
        }

        private void Reset<T>(List<T> values, T value)
        {
            values.Clear();
            for (int index = 0; index < _samples.Count; index++)
            {
                values.Add(value);
            }
        }
    }
}
