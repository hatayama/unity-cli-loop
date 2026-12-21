using System.Collections.Generic;
using System.Globalization;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Turns slots into the JSON form agents read. JSON has no NaN or infinity and JavaScript-based readers
    /// lose integers beyond 2^53-1, so those are written as strings; every other value keeps its JSON type.
    /// </summary>
    internal static class RecordingTrackWire
    {
        private const long MaxSafeInteger = 9007199254740991L;

        /// <summary>One entry per track; null where the slot has no value.</summary>
        internal static List<object> ToValues(IReadOnlyList<RecordingTrackSlot> slots)
        {
            List<object> values = new List<object>(slots.Count);
            foreach (RecordingTrackSlot slot in slots)
            {
                values.Add(slot.State == RecordingTrackSlotState.Value ? ToWire(slot.Value) : null);
            }

            return values;
        }

        /// <summary>
        /// Null when every slot has a value; otherwise one entry per track: null for a value, else the issue name.
        /// </summary>
        internal static List<string> ToIssues(IReadOnlyList<RecordingTrackSlot> slots)
        {
            bool any = false;
            foreach (RecordingTrackSlot slot in slots)
            {
                any |= slot.State != RecordingTrackSlotState.Value;
            }

            if (!any)
            {
                return null;
            }

            List<string> issues = new List<string>(slots.Count);
            foreach (RecordingTrackSlot slot in slots)
            {
                issues.Add(slot.State == RecordingTrackSlotState.Value ? null : IssueName(slot.State));
            }

            return issues;
        }

        internal static string IssueName(RecordingTrackSlotState state)
        {
            switch (state)
            {
                case RecordingTrackSlotState.Missing:
                    return "missing";
                case RecordingTrackSlotState.Null:
                    return "null";
                case RecordingTrackSlotState.Ambiguous:
                    return "ambiguous";
                default:
                    return "error";
            }
        }

        internal static string ValueTypeName(RecordingTrackValueKind kind)
        {
            switch (kind)
            {
                case RecordingTrackValueKind.Integer:
                    return "integer";
                case RecordingTrackValueKind.Number:
                    return "number";
                case RecordingTrackValueKind.Bool:
                    return "bool";
                case RecordingTrackValueKind.Enum:
                    return "enum";
                default:
                    return "string";
            }
        }

        internal static object ToWire(object value)
        {
            switch (value)
            {
                case float single:
                    return IsFinite(single) ? (object)single : NonFiniteName(single);
                case double number:
                    return IsFinite(number) ? (object)number : NonFiniteName(number);
                case long integer:
                    return integer >= -MaxSafeInteger && integer <= MaxSafeInteger
                        ? (object)integer
                        : integer.ToString(CultureInfo.InvariantCulture);
                case ulong unsigned:
                    return unsigned.ToString(CultureInfo.InvariantCulture);
                default:
                    return value;
            }
        }

        internal static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static string NonFiniteName(double value)
        {
            if (double.IsNaN(value))
            {
                return "NaN";
            }

            return value > 0 ? "Infinity" : "-Infinity";
        }
    }
}
