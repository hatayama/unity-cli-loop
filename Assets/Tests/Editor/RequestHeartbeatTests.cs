using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.Application;
using io.github.hatayama.UnityCliLoop.Infrastructure;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Tests when a request's heartbeat sends a frame before the regular interval, and what its frames carry.
    /// </summary>
    public sealed class RequestHeartbeatTests
    {
        /// <summary>
        /// Verifies a request whose tool code has not started never sends an early frame and never wakes
        /// the Editor loop, since Unity still answers such a request itself.
        /// </summary>
        [Test]
        public void IsEarlyFrameDue_WhenToolCodeHasNotStarted_NeverSendsEarly()
        {
            ScriptedStall stall = new ScriptedStall();
            RequestHeartbeat heartbeat = new RequestHeartbeat(7, new ToolCodeEntrySignal(), stall.Read, stall.ReadLastTick, stall.Wake);

            List<bool> due = Poll(heartbeat, stall, (0.5, 1), (1.2, 1), (2.5, 1), (10, 1));

            Assert.That(due, Has.None.True);
            Assert.That(stall.Wakes, Is.EqualTo(0));
        }

        /// <summary>
        /// Verifies a started request wakes the Editor loop once its stall reaches a second, and sends one
        /// early frame when the main thread still has not run a second later and has been still for two.
        /// </summary>
        [Test]
        public void IsEarlyFrameDue_WhenAStartedRequestStaysBlocked_SendsOneEarlyFrame()
        {
            ScriptedStall stall = new ScriptedStall();
            RequestHeartbeat heartbeat = new RequestHeartbeat(7, StartedSignal(), stall.Read, stall.ReadLastTick, stall.Wake);

            List<bool> due = Poll(heartbeat, stall, (0.5, 1), (1.2, 1), (1.7, 1), (2.2, 1), (2.7, 1), (6, 1));

            Assert.That(due, Is.EqualTo(new[] { false, false, false, true, false, false }));
            Assert.That(stall.Wakes, Is.EqualTo(1));
        }

        /// <summary>
        /// Verifies a loop that runs after it was woken (an idle Editor that was only sleeping) sends no
        /// early frame for that stall.
        /// </summary>
        [Test]
        public void IsEarlyFrameDue_WhenTheWokenLoopRuns_SendsNothing()
        {
            ScriptedStall stall = new ScriptedStall();
            RequestHeartbeat heartbeat = new RequestHeartbeat(7, StartedSignal(), stall.Read, stall.ReadLastTick, stall.Wake);

            List<bool> due = Poll(heartbeat, stall, (1.2, 1), (0.3, 2), (0.8, 2));

            Assert.That(due, Has.None.True);
            Assert.That(stall.Wakes, Is.EqualTo(1));
        }

        /// <summary>
        /// Verifies a stall that starts after the main thread ran again gets its own early frame.
        /// </summary>
        [Test]
        public void IsEarlyFrameDue_WhenANewStallFollowsARun_SendsAnotherEarlyFrame()
        {
            ScriptedStall stall = new ScriptedStall();
            RequestHeartbeat heartbeat = new RequestHeartbeat(7, StartedSignal(), stall.Read, stall.ReadLastTick, stall.Wake);

            List<bool> due = Poll(heartbeat, stall, (1.1, 1), (2.2, 1), (0.4, 2), (1.0, 2), (2.1, 2));

            Assert.That(due, Is.EqualTo(new[] { false, true, false, false, true }));
            Assert.That(stall.Wakes, Is.EqualTo(2));
        }

        /// <summary>
        /// Verifies the early frame waits a full second after the wake even when the stall was first seen
        /// close to two seconds, so a sleeping loop has the time it needs to run.
        /// </summary>
        [Test]
        public void IsEarlyFrameDue_WhenFirstSeenNearTwoSeconds_WaitsASecondAfterTheWake()
        {
            ScriptedStall stall = new ScriptedStall();
            RequestHeartbeat heartbeat = new RequestHeartbeat(7, StartedSignal(), stall.Read, stall.ReadLastTick, stall.Wake);

            List<bool> due = Poll(heartbeat, stall, (1.9, 1), (2.4, 1), (3.0, 1));

            Assert.That(due, Is.EqualTo(new[] { false, false, true }));
        }

        /// <summary>
        /// Verifies a stall seen shorter than the one at the wake counts as new even when no poll saw it
        /// below a second, as when a poll comes late, so the new stall is woken in turn before a frame.
        /// </summary>
        [Test]
        public void IsEarlyFrameDue_WhenALatePollMissesTheRun_WakesTheNewStall()
        {
            ScriptedStall stall = new ScriptedStall();
            RequestHeartbeat heartbeat = new RequestHeartbeat(7, StartedSignal(), stall.Read, stall.ReadLastTick, stall.Wake);

            List<bool> due = Poll(heartbeat, stall, (1.2, 1), (1.1, 2), (2.2, 2));

            Assert.That(due, Is.EqualTo(new[] { false, false, true }));
            Assert.That(stall.Wakes, Is.EqualTo(2));
        }

        /// <summary>
        /// Verifies a main-thread run that only the last tick shows, because a late poll already reads a
        /// longer stall than the one before it, still re-arms the heartbeat, so the new stall gets its own
        /// early frame after its own wake.
        /// </summary>
        [Test]
        public void IsEarlyFrameDue_WhenOnlyTheLastTickShowsARun_SendsAnotherEarlyFrame()
        {
            ScriptedStall stall = new ScriptedStall();
            RequestHeartbeat heartbeat = new RequestHeartbeat(7, StartedSignal(), stall.Read, stall.ReadLastTick, stall.Wake);

            List<bool> due = Poll(heartbeat, stall, (1.1, 1), (2.2, 1), (2.5, 2), (3.6, 2));

            Assert.That(due, Is.EqualTo(new[] { false, true, false, true }));
            Assert.That(stall.Wakes, Is.EqualTo(2));
        }

        /// <summary>
        /// Verifies a woken loop that ran and slept again before a late poll is not taken for a blocked
        /// one: the new last tick shows the run, so the stall is woken again instead of sending a frame.
        /// </summary>
        [Test]
        public void IsEarlyFrameDue_WhenALatePollFollowsARunOfTheWokenLoop_SendsNothing()
        {
            ScriptedStall stall = new ScriptedStall();
            RequestHeartbeat heartbeat = new RequestHeartbeat(7, StartedSignal(), stall.Read, stall.ReadLastTick, stall.Wake);

            List<bool> due = Poll(heartbeat, stall, (1.2, 1), (2.4, 2), (2.9, 2));

            Assert.That(due, Has.None.True);
            Assert.That(stall.Wakes, Is.EqualTo(2));
        }

        /// <summary>
        /// Verifies a frame carries the request id, the stall, and whether the tool code has started.
        /// </summary>
        [Test]
        public void CreateFrame_WhenToolCodeStarted_CarriesTheStallAndTheStart()
        {
            ScriptedStall stall = new ScriptedStall();
            RequestHeartbeat heartbeat = new RequestHeartbeat(7, StartedSignal(), stall.Read, stall.ReadLastTick, stall.Wake);
            stall.Seconds = 3.5;

            JObject frame = JObject.Parse(heartbeat.CreateFrame());

            Assert.That(frame.Value<int>("id"), Is.EqualTo(7));
            Assert.That(frame["uloop"].Value<double>("mainThreadStallSeconds"), Is.EqualTo(3.5));
            Assert.That(frame["uloop"].Value<bool>("toolCodeStarted"), Is.True);
        }

        private static ToolCodeEntrySignal StartedSignal()
        {
            ToolCodeEntrySignal signal = new ToolCodeEntrySignal();
            signal.MarkEntered();
            return signal;
        }

        // Each reading is the stall and the last main-thread tick one poll sees; a new tick value means
        // the main thread ran since the reading before.
        private static List<bool> Poll(RequestHeartbeat heartbeat, ScriptedStall stall, params (double Seconds, long LastTick)[] readings)
        {
            List<bool> due = new List<bool>();
            foreach ((double Seconds, long LastTick) reading in readings)
            {
                stall.Seconds = reading.Seconds;
                stall.LastTick = reading.LastTick;
                due.Add(heartbeat.IsEarlyFrameDue());
            }

            return due;
        }

        // Stands in for the Editor's main-thread stall counter, its last tick, and the loop wake.
        private sealed class ScriptedStall
        {
            public double Seconds { get; set; }

            public long LastTick { get; set; }

            public int Wakes { get; private set; }

            public double Read()
            {
                return Seconds;
            }

            public long ReadLastTick()
            {
                return LastTick;
            }

            public void Wake()
            {
                Wakes++;
            }
        }
    }
}
