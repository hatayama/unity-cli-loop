using System.Globalization;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// How values and the time line are written in the band. Invariant culture, so a video recorded on a
    /// machine with a comma decimal separator reads the same as anywhere else.
    /// </summary>
    internal static class TrackBandText
    {
        internal static string FormatHeader(double seconds, int capturedIndex)
        {
            return "t=" + seconds.ToString("0.00", CultureInfo.InvariantCulture)
                + "s  capture=" + capturedIndex.ToString(CultureInfo.InvariantCulture);
        }

        internal static string FormatValue(RecordingTrackSlot slot)
        {
            switch (slot.State)
            {
                case RecordingTrackSlotState.Value:
                    return FormatScalar(slot.Value);
                case RecordingTrackSlotState.Missing:
                    return "-";
                default:
                    return RecordingTrackWire.IssueName(slot.State);
            }
        }

        private static string FormatScalar(object value)
        {
            switch (value)
            {
                case float single:
                    return FormatFloating(single);
                case double number:
                    return FormatFloating(number);
                case bool flag:
                    return flag ? "true" : "false";
                case long integer:
                    return integer.ToString(CultureInfo.InvariantCulture);
                case ulong unsigned:
                    return unsigned.ToString(CultureInfo.InvariantCulture);
                case string text:
                    return text;
                default:
                    return "?";
            }
        }

        private static string FormatFloating(double value)
        {
            if (double.IsNaN(value))
            {
                return "NaN";
            }

            if (double.IsInfinity(value))
            {
                return value > 0 ? "Infinity" : "-Infinity";
            }

            return value.ToString("F3", CultureInfo.InvariantCulture);
        }
    }
}
