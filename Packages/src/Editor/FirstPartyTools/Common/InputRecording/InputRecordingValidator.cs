#if ULOOP_HAS_INPUT_SYSTEM
#nullable enable
using System.Collections.Generic;
using System.Globalization;
using UnityEngine.InputSystem;

using RuntimeMouseButton = io.github.hatayama.UnityCliLoop.Runtime.MouseButton;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Lists the events of a recording that replay would skip, misread, or play late, so a
    /// hand-written recording fails before it runs instead of replaying without effect.
    /// </summary>
    internal static class InputRecordingValidator
    {
        private static readonly Dictionary<string, Key> KeyLookup = InputReplayEventProcessor.BuildKeyLookup();
        private static readonly Dictionary<string, RuntimeMouseButton> ButtonLookup =
            InputReplayEventProcessor.BuildButtonLookup();

        internal static List<string> FindProblems(InputRecordingData data)
        {
            List<string> problems = new List<string>();
            int previousFrame = int.MinValue;
            foreach (InputFrameEvents frameEvents in data.Frames)
            {
                int frame = frameEvents.Frame;
                if (frame < 0)
                {
                    problems.Add($"frame {frame}: frame numbers start at 0");
                }

                // Why: replay reads the frames in list order and stops at the first one still ahead,
                // so a frame listed after a later one runs late, when that later frame is reached.
                if (frame < previousFrame)
                {
                    problems.Add($"frame {frame}: listed after frame {previousFrame}; list frames in increasing order");
                }

                previousFrame = frame > previousFrame ? frame : previousFrame;
                foreach (RecordedInputEvent recordedEvent in frameEvents.Events)
                {
                    string? problem = DescribeEventProblem(recordedEvent.Type, recordedEvent.Data ?? "");
                    if (problem != null)
                    {
                        problems.Add($"frame {frame}: {problem}");
                    }
                }
            }

            return problems;
        }

        private static string? DescribeEventProblem(string type, string data)
        {
            switch (type)
            {
                case InputEventTypes.KEY_DOWN:
                case InputEventTypes.KEY_UP:
                    return KeyLookup.ContainsKey(data)
                        ? null
                        : $"'{data}' is not an Input System key name (for example Space, A, Digit1, LeftArrow)";
                case InputEventTypes.MOUSE_CLICK:
                case InputEventTypes.MOUSE_RELEASE:
                    return ButtonLookup.ContainsKey(data) ? null : $"'{data}' is not a mouse button (Left, Right, Middle)";
                case InputEventTypes.MOUSE_POSITION:
                case InputEventTypes.MOUSE_DELTA:
                    return InputRecordingVectorFormat.IsVector2(data) ? null : $"{type} needs \"x,y\" numbers, not '{data}'";
                case InputEventTypes.MOUSE_SCROLL:
                    return float.TryParse(data, NumberStyles.Float, CultureInfo.InvariantCulture, out float _)
                        ? null
                        : $"mouse_scroll needs one number, not '{data}'";
                default:
                    return $"unknown event type '{type}' (key_down, key_up, mouse_click, mouse_release, "
                        + "mouse_position, mouse_delta, mouse_scroll)";
            }
        }
    }
}
#endif
