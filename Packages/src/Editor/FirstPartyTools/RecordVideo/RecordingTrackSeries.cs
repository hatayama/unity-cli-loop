using System;
using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Accumulates every captured frame's slots and summarizes each track. Holds only scalars already read,
    /// so summarizing never touches a scene object and can run while the Editor reloads or quits.
    /// </summary>
    internal sealed class RecordingTrackSeries
    {
        private readonly IReadOnlyList<RecordingTrackSpec> _specs;
        private readonly IReadOnlyList<RecordingTrackValueKind> _kinds;
        private readonly IReadOnlyList<string> _labels;
        private readonly TrackAccumulator[] _accumulators;

        internal RecordingTrackSeries(
            IReadOnlyList<RecordingTrackSpec> specs,
            IReadOnlyList<RecordingTrackValueKind> kinds,
            IReadOnlyList<string> labels)
        {
            if (specs.Count != kinds.Count || specs.Count != labels.Count)
            {
                throw new ArgumentException("specs, kinds and labels must have one entry per track.");
            }

            _specs = specs;
            _kinds = kinds;
            _labels = labels;
            _accumulators = new TrackAccumulator[specs.Count];
            for (int i = 0; i < _accumulators.Length; i++)
            {
                _accumulators[i] = new TrackAccumulator();
            }
        }

        internal int Count => _specs.Count;

        internal void Add(IReadOnlyList<RecordingTrackSlot> slots, double seconds)
        {
            if (slots.Count != _accumulators.Length)
            {
                throw new ArgumentException("one slot per track is required.", nameof(slots));
            }

            for (int i = 0; i < _accumulators.Length; i++)
            {
                _accumulators[i].Add(slots[i], seconds);
            }
        }

        internal List<RecordingTrackSummary> Summarize()
        {
            List<RecordingTrackSummary> summaries = new List<RecordingTrackSummary>(_accumulators.Length);
            for (int i = 0; i < _accumulators.Length; i++)
            {
                RecordingTrackSummary summary = new RecordingTrackSummary
                {
                    Spec = _specs[i].Text,
                    Label = _labels[i],
                    ValueType = RecordingTrackWire.ValueTypeName(_kinds[i])
                };
                _accumulators[i].WriteTo(summary);
                summaries.Add(summary);
            }

            return summaries;
        }

        /// <summary>
        /// One track's running counts and extremes.
        /// </summary>
        private sealed class TrackAccumulator
        {
            private readonly int[] _issueCounts = new int[5];
            private int _valueFrames;
            private object _first;
            private double _firstSeconds;
            private object _last;
            private double _lastSeconds;
            private object _min;
            private double _minSeconds;
            private object _max;
            private double _maxSeconds;
            private string _firstError;

            internal void Add(RecordingTrackSlot slot, double seconds)
            {
                if (slot.State != RecordingTrackSlotState.Value)
                {
                    _issueCounts[(int)slot.State]++;
                    if (slot.State == RecordingTrackSlotState.Error && _firstError == null)
                    {
                        _firstError = slot.Error ?? string.Empty;
                    }

                    return;
                }

                _valueFrames++;
                if (_valueFrames == 1)
                {
                    _first = slot.Value;
                    _firstSeconds = seconds;
                }

                _last = slot.Value;
                _lastSeconds = seconds;
                TrackExtremes(slot.Value, seconds);
            }

            // Strictly smaller/greater only, so the earliest frame keeps a tie.
            private void TrackExtremes(object value, double seconds)
            {
                if (!RecordingTrackValueOrder.IsOrderable(value))
                {
                    return;
                }

                if (_min == null || RecordingTrackValueOrder.Compare(value, _min) < 0)
                {
                    _min = value;
                    _minSeconds = seconds;
                }

                if (_max == null || RecordingTrackValueOrder.Compare(value, _max) > 0)
                {
                    _max = value;
                    _maxSeconds = seconds;
                }
            }

            internal void WriteTo(RecordingTrackSummary summary)
            {
                summary.ValueFrames = _valueFrames;
                summary.MissingFrames = _issueCounts[(int)RecordingTrackSlotState.Missing];
                summary.NullFrames = _issueCounts[(int)RecordingTrackSlotState.Null];
                summary.AmbiguousFrames = _issueCounts[(int)RecordingTrackSlotState.Ambiguous];
                summary.ErrorFrames = _issueCounts[(int)RecordingTrackSlotState.Error];
                summary.FirstError = _firstError;
                if (_valueFrames > 0)
                {
                    summary.First = RecordingTrackWire.ToWire(_first);
                    summary.FirstSeconds = _firstSeconds;
                    summary.Last = RecordingTrackWire.ToWire(_last);
                    summary.LastSeconds = _lastSeconds;
                }

                if (_min != null)
                {
                    summary.Min = RecordingTrackWire.ToWire(_min);
                    summary.MinSeconds = _minSeconds;
                    summary.Max = RecordingTrackWire.ToWire(_max);
                    summary.MaxSeconds = _maxSeconds;
                }
            }
        }
    }

    /// <summary>
    /// Orders the numeric slot values: integers exactly as integers, floating values as doubles (finite only).
    /// </summary>
    internal static class RecordingTrackValueOrder
    {
        internal static bool IsOrderable(object value)
        {
            switch (value)
            {
                case long _:
                case ulong _:
                    return true;
                case float single:
                    return RecordingTrackWire.IsFinite(single);
                case double number:
                    return RecordingTrackWire.IsFinite(number);
                default:
                    return false;
            }
        }

        // A track has one kind, so integers are only compared with integers and floats with floats.
        internal static int Compare(object left, object right)
        {
            if (left is ulong || right is ulong)
            {
                return CompareIntegers(left, right);
            }

            if (left is long leftLong && right is long rightLong)
            {
                return leftLong.CompareTo(rightLong);
            }

            return Convert.ToDouble(left).CompareTo(Convert.ToDouble(right));
        }

        // A ulong slot only exists above long.MaxValue, so it is larger than any long.
        private static int CompareIntegers(object left, object right)
        {
            if (left is ulong leftUnsigned && right is ulong rightUnsigned)
            {
                return leftUnsigned.CompareTo(rightUnsigned);
            }

            return left is ulong ? 1 : -1;
        }
    }
}
