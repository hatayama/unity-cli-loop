namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Whether a track had a value on a captured frame, and if not, why.
    /// </summary>
    internal enum RecordingTrackSlotState
    {
        Value,
        Missing,
        Null,
        Ambiguous,
        Error
    }

    /// <summary>
    /// One track's reading on one captured frame. <see cref="Value"/> is a boxed long, ulong, float, double,
    /// bool or string (enums already as their name) and is set only when <see cref="State"/> is Value.
    /// </summary>
    internal readonly struct RecordingTrackSlot
    {
        private RecordingTrackSlot(RecordingTrackSlotState state, object value, string error)
        {
            State = state;
            Value = value;
            Error = error;
        }

        internal RecordingTrackSlotState State { get; }

        internal object Value { get; }

        internal string Error { get; }

        internal static RecordingTrackSlot WithValue(object value)
        {
            return new RecordingTrackSlot(RecordingTrackSlotState.Value, value, null);
        }

        internal static RecordingTrackSlot WithIssue(RecordingTrackSlotState state)
        {
            return new RecordingTrackSlot(state, null, null);
        }

        internal static RecordingTrackSlot WithError(string error)
        {
            return new RecordingTrackSlot(RecordingTrackSlotState.Error, null, error);
        }
    }
}
