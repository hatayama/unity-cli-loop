#if ULOOP_HAS_INPUT_SYSTEM
#nullable enable
using System.Collections.Generic;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies that a recording with events replay would silently skip or misread is reported
    /// before replay starts, each problem naming its frame.
    /// </summary>
    [TestFixture]
    public sealed class InputRecordingValidatorTests
    {
        /// <summary>
        /// A recording that uses every event type correctly has no problems.
        /// </summary>
        [Test]
        public void FindProblems_ValidRecording_ReturnsNone()
        {
            InputRecordingData data = Recording(
                Frame(0, Event(InputEventTypes.MOUSE_POSITION, "400,300"), Event(InputEventTypes.KEY_DOWN, "space")),
                Frame(2, Event(InputEventTypes.MOUSE_CLICK, "Left"), Event(InputEventTypes.MOUSE_DELTA, "-1.5,2")),
                Frame(2, Event(InputEventTypes.MOUSE_SCROLL, "120")),
                Frame(5, Event(InputEventTypes.MOUSE_RELEASE, "left"), Event(InputEventTypes.KEY_UP, "Space")));

            Assert.That(InputRecordingValidator.FindProblems(data), Is.Empty);
        }

        /// <summary>
        /// A misspelled event type is reported with its frame.
        /// </summary>
        [Test]
        public void FindProblems_UnknownType_IsReported()
        {
            List<string> problems = InputRecordingValidator.FindProblems(
                Recording(Frame(3, Event("mouse_down", "Left"))));

            Assert.That(problems, Has.Count.EqualTo(1));
            StringAssert.Contains("frame 3", problems[0]);
            StringAssert.Contains("mouse_down", problems[0]);
        }

        /// <summary>
        /// A key name the Input System does not have is reported.
        /// </summary>
        [Test]
        public void FindProblems_UnknownKey_IsReported()
        {
            List<string> problems = InputRecordingValidator.FindProblems(
                Recording(Frame(1, Event(InputEventTypes.KEY_DOWN, "Spacebar"))));

            Assert.That(problems, Has.Count.EqualTo(1));
            StringAssert.Contains("Spacebar", problems[0]);
        }

        /// <summary>
        /// A mouse button other than Left, Right or Middle is reported.
        /// </summary>
        [Test]
        public void FindProblems_UnknownButton_IsReported()
        {
            List<string> problems = InputRecordingValidator.FindProblems(
                Recording(Frame(1, Event(InputEventTypes.MOUSE_CLICK, "Primary"))));

            Assert.That(problems, Has.Count.EqualTo(1));
        }

        /// <summary>
        /// A position without "x,y" numbers is reported instead of being read as (0, 0).
        /// </summary>
        [Test]
        public void FindProblems_MalformedVector_IsReported()
        {
            List<string> problems = InputRecordingValidator.FindProblems(
                Recording(
                    Frame(1, Event(InputEventTypes.MOUSE_POSITION, "400 300")),
                    Frame(2, Event(InputEventTypes.MOUSE_DELTA, "1,y"))));

            Assert.That(problems, Has.Count.EqualTo(2));
        }

        /// <summary>
        /// A scroll amount that is not a number is reported.
        /// </summary>
        [Test]
        public void FindProblems_MalformedScroll_IsReported()
        {
            List<string> problems = InputRecordingValidator.FindProblems(
                Recording(Frame(1, Event(InputEventTypes.MOUSE_SCROLL, "up"))));

            Assert.That(problems, Has.Count.EqualTo(1));
        }

        /// <summary>
        /// A frame listed after a later one is reported, because replay would delay it.
        /// </summary>
        [Test]
        public void FindProblems_FramesOutOfOrder_IsReported()
        {
            List<string> problems = InputRecordingValidator.FindProblems(
                Recording(
                    Frame(5, Event(InputEventTypes.KEY_DOWN, "A")),
                    Frame(2, Event(InputEventTypes.KEY_UP, "A"))));

            Assert.That(problems, Has.Count.EqualTo(1));
            StringAssert.Contains("frame 2", problems[0]);
        }

        /// <summary>
        /// A negative frame number is reported.
        /// </summary>
        [Test]
        public void FindProblems_NegativeFrame_IsReported()
        {
            List<string> problems = InputRecordingValidator.FindProblems(
                Recording(Frame(-1, Event(InputEventTypes.KEY_DOWN, "A"))));

            Assert.That(problems, Has.Count.EqualTo(1));
        }

        private static InputRecordingData Recording(params InputFrameEvents[] frames)
        {
            InputRecordingData data = new InputRecordingData();
            data.Metadata.TotalFrames = 10;
            data.Frames.AddRange(frames);
            return data;
        }

        private static InputFrameEvents Frame(int frame, params RecordedInputEvent[] events)
        {
            InputFrameEvents frameEvents = new InputFrameEvents { Frame = frame };
            frameEvents.Events.AddRange(events);
            return frameEvents;
        }

        private static RecordedInputEvent Event(string type, string data)
        {
            return new RecordedInputEvent { Type = type, Data = data };
        }
    }
}
#endif
